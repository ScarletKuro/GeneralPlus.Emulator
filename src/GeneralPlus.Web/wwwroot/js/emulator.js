// SPDX-License-Identifier: GPL-2.0-or-later
// Browser services for the emulator: canvas presentation, Web Audio output,
// IndexedDB save storage, keyboard input and the animation-frame loop.
// .NET calls the exported functions through JSImport and receives frames,
// keys and page visibility through the JSExport methods of BrowserCallbacks.

const SampleRate = 48000;
let callbacks = null;
let canvas = null;
let context = null;
let image = null;
let imageBytes = null;
let audio = null;
let nextAudioTime = 0;
let database = null;

export async function start(canvasId) {
    canvas = document.getElementById(canvasId);
    context = canvas.getContext('2d');
    const runtime = await globalThis.getDotnetRuntime(0);
    const exports = await runtime.getAssemblyExports('GeneralPlus.Web.dll');
    callbacks = exports.GeneralPlus.Web.Interop.BrowserCallbacks;
    window.addEventListener('keydown', event => onKey(event, true));
    window.addEventListener('keyup', event => onKey(event, false));
    // Saving on hide is the last reliable moment before a tab is closed.
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden') {
            callbacks.PageHidden();
        }
    });
    requestAnimationFrame(onAnimationFrame);
}

function onAnimationFrame(now) {
    callbacks.Frame(now);
    requestAnimationFrame(onAnimationFrame);
}

function onKey(event, down) {
    // The file picker keeps focus after a ROM is chosen; only text fields take keys.
    const typing = event.target instanceof HTMLInputElement && event.target.type !== 'file';
    if (typing || event.ctrlKey || event.metaKey || event.altKey) {
        return;
    }
    // Browsers only allow audio to start after a user gesture.
    resumeAudio();
    if (callbacks.Key(event.code, down, event.repeat)) {
        event.preventDefault();
    }
}

export function drawFrame(view, width, height) {
    if (canvas.width !== width || canvas.height !== height) {
        canvas.width = width;
        canvas.height = height;
        image = null;
    }
    if (image === null) {
        image = context.createImageData(width, height);
        // copyTo accepts a Uint8Array, not the image's Uint8ClampedArray.
        imageBytes = new Uint8Array(image.data.buffer);
    }
    view.copyTo(imageBytes);
    context.putImageData(image, 0, 0);
}

export function resumeAudio() {
    if (audio === null) {
        audio = new AudioContext({ sampleRate: SampleRate });
    }
    if (audio.state === 'suspended') {
        audio.resume();
    }
}

export function setMuted(muted) {
    if (audio !== null) {
        if (muted) {
            audio.suspend();
        } else {
            audio.resume();
        }
    }
}

// Interleaved 16-bit stereo samples of one emulated frame.
export function queueAudio(view) {
    if (audio === null || audio.state !== 'running') {
        return;
    }
    const bytes = view.slice();
    const samples = new Int16Array(bytes.buffer, 0, bytes.byteLength >> 1);
    const frames = samples.length >> 1;
    if (frames === 0) {
        return;
    }
    const buffer = audio.createBuffer(2, frames, SampleRate);
    const left = buffer.getChannelData(0);
    const right = buffer.getChannelData(1);
    for (let index = 0; index < frames; index++) {
        left[index] = samples[2 * index] / 32768;
        right[index] = samples[2 * index + 1] / 32768;
    }
    const source = audio.createBufferSource();
    source.buffer = buffer;
    source.connect(audio.destination);
    // Keep about 60 ms queued; after an underrun or a long stall, start over.
    const now = audio.currentTime;
    if (nextAudioTime < now + 0.01 || nextAudioTime > now + 0.25) {
        nextAudioTime = now + 0.06;
    }
    source.start(nextAudioTime);
    nextAudioTime += buffer.duration;
}

function openDatabase() {
    if (database === null) {
        database = new Promise((resolve, reject) => {
            const request = indexedDB.open('GeneralPlus.Emulator', 1);
            request.onupgradeneeded = () => request.result.createObjectStore('saves');
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    }
    return database;
}

// A save container as base64, or null when there is none.
export async function loadSave(key) {
    const db = await openDatabase();
    const bytes = await new Promise((resolve, reject) => {
        const request = db.transaction('saves', 'readonly').objectStore('saves').get(key);
        request.onsuccess = () => resolve(request.result ?? null);
        request.onerror = () => reject(request.error);
    });
    if (bytes === null) {
        return null;
    }
    let text = '';
    for (let offset = 0; offset < bytes.length; offset += 32768) {
        text += String.fromCharCode(...bytes.subarray(offset, offset + 32768));
    }
    return btoa(text);
}

export async function storeSave(key, view) {
    // The view is only valid until the first await.
    const bytes = view.slice();
    const db = await openDatabase();
    await new Promise((resolve, reject) => {
        const transaction = db.transaction('saves', 'readwrite');
        transaction.objectStore('saves').put(bytes, key);
        transaction.oncomplete = () => resolve();
        transaction.onerror = () => reject(transaction.error);
    });
}

// Display preferences, kept between visits.
export function loadSetting(name) {
    return localStorage.getItem('GeneralPlus.' + name);
}

export function storeSetting(name, value) {
    localStorage.setItem('GeneralPlus.' + name, value);
}
