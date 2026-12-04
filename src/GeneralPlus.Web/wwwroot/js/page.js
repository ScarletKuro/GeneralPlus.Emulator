// SPDX-License-Identifier: GPL-2.0-or-later
// The page's browser services: it starts the emulation worker (worker.js),
// hands it the canvas and a port to the audio worklet (audio-processor.js),
// forwards keys and commands to it and passes its status back to .NET.
// .NET calls the exported functions through JSImport (PageBridge) and
// receives keys and worker status through PageCallbacks.

const SampleRate = 48000;
let callbacks = null;
let worker = null;
let audio = null;
let pendingOpen = null;

export async function start(canvasId, profileNames, profileTexts) {
    const runtime = await globalThis.getDotnetRuntime(0);
    const exports = await runtime.getAssemblyExports('GeneralPlus.Web.dll');
    callbacks = exports.GeneralPlus.Web.Interop.PageCallbacks;

    worker = new Worker(new URL('worker.js', import.meta.url), { type: 'module' });
    const ready = new Promise((resolve, reject) => {
        worker.onmessage = event => {
            if (event.data.type === 'ready') {
                resolve();
            } else if (event.data.type === 'failed') {
                reject(new Error(event.data.message));
            }
        };
        worker.onerror = event => reject(new Error(event.message || 'The worker failed to load.'));
    });
    // Workers do not inherit the page's import map, which maps dotnet.js to
    // its fingerprinted file name; resolve it here.
    const dotnetUrl = import.meta.resolve(new URL('_framework/dotnet.js', document.baseURI).href);
    const canvas = document.getElementById(canvasId).transferControlToOffscreen();
    worker.postMessage({ type: 'start', dotnetUrl, canvas, profileNames, profileTexts }, [canvas]);
    await ready;
    worker.onmessage = onWorkerMessage;
    try {
        await startAudio();
    } catch (error) {
        // The emulator still runs, silently.
        console.error("Audio could not start:", error);
    }

    window.addEventListener('keydown', event => onKey(event, true));
    window.addEventListener('keyup', event => onKey(event, false));
    // Saving on hide is the last reliable moment before a tab is closed.
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden') {
            worker.postMessage({ type: 'save' });
        }
    });
}

// The worklet plays what the worker sends it over a port of its own, so audio
// does not pass through this thread.
async function startAudio() {
    audio = new AudioContext({ sampleRate: SampleRate });
    await audio.audioWorklet.addModule(new URL('audio-processor.js', import.meta.url));
    const node = new AudioWorkletNode(audio, 'emulator-audio', { numberOfInputs: 0, outputChannelCount: [1] });
    node.connect(audio.destination);
    const channel = new MessageChannel();
    node.port.postMessage({ port: channel.port1 }, [channel.port1]);
    worker.postMessage({ type: 'audio', port: channel.port2 }, [channel.port2]);
}

function onWorkerMessage(event) {
    const message = event.data;
    switch (message.type) {
        case 'opened':
            if (pendingOpen !== null) {
                const { resolve, reject } = pendingOpen;
                pendingOpen = null;
                if (message.error) {
                    reject(new Error(message.error));
                } else {
                    resolve(message.status);
                }
            }
            break;
        case 'status':
            callbacks.Status(message.text);
            break;
        case 'stopped':
            callbacks.Stopped(message.reason);
            break;
        case 'stats':
            callbacks.Stats(message.framesPerSecond, message.averageFrameTime, message.worstFrameTime,
                message.collections, message.allocatedKilobytes);
            break;
    }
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

// The ROM bytes as a status line once the worker has opened them.
export function openGame(rom) {
    return new Promise((resolve, reject) => {
        pendingOpen = { resolve, reject };
        const bytes = new Uint8Array(rom);
        worker.postMessage({ type: 'open', rom: bytes }, [bytes.buffer]);
    });
}

export function setInput(input, down) {
    worker.postMessage({ type: 'input', input, down });
}

export function setPaused(paused) {
    worker.postMessage({ type: 'pause', paused });
}

export function setMuted(muted) {
    worker.postMessage({ type: 'mute', muted });
    if (audio !== null) {
        if (muted) {
            audio.suspend();
        } else {
            audio.resume();
        }
    }
}

export function save() {
    worker.postMessage({ type: 'save' });
}

export function resumeAudio() {
    if (audio !== null && audio.state === 'suspended') {
        audio.resume();
    }
}

// Display preferences, kept between visits.
export function loadSetting(name) {
    return localStorage.getItem('GeneralPlus.' + name);
}

export function storeSetting(name, value) {
    localStorage.setItem('GeneralPlus.' + name, value);
}
