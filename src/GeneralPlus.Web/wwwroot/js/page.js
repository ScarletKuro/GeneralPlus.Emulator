// SPDX-License-Identifier: GPL-2.0-or-later
// The page's browser services: it starts the emulation worker (worker.js),
// hands it the canvas and a port to the audio worklet (audio-processor.js),
// forwards keys and commands to it and passes its status back to .NET.
// .NET calls the exported functions through JSImport (PageBridge) and
// receives keys and worker status through PageCallbacks.
import { TouchJoystick } from './joystick.js';

const SampleRate = 48000;
let callbacks = null;
let worker = null;
let audio = null;
let joystick = null;
const heldKeys = new Set();
const heldPointers = new Map();
const heldButtonKeys = new Map();
// Requests awaiting the worker's reply, by id.
const pendingRequests = new Map();
let lastRequest = 0;

export async function start(canvasId, profileNames, profileTexts, compiledCode) {
    const runtime = await globalThis.getDotnetRuntime(0);
    const exports = await runtime.getAssemblyExports('GeneralPlus.Web.dll');
    callbacks = exports.GeneralPlus.Web.Interop.PageCallbacks;
    joystick = new TouchJoystick((input, down) => callbacks.Input(input, down), resumeAudio);

    worker = new Worker(new URL('worker.js', import.meta.url), { type: 'module' });
    const ready = new Promise((resolve, reject) => {
        worker.onmessage = event => {
            if (event.data.type === 'ready') {
                resolve(event.data.compiledCodeAvailable === true);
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
    worker.postMessage({ type: 'start', dotnetUrl, canvas, profileNames, profileTexts, compiledCode }, [canvas]);
    const compiledCodeAvailable = await ready;
    worker.onmessage = onWorkerMessage;
    try {
        await startAudio();
    } catch (error) {
        // The emulator still runs, silently.
        console.error("Audio could not start:", error);
    }

    window.addEventListener('keydown', event => onKey(event, true));
    window.addEventListener('keyup', event => onKey(event, false));
    document.addEventListener('pointerdown', onPointerDown);
    document.addEventListener('pointermove', event => joystick.move(event));
    document.addEventListener('pointerup', releasePointer);
    document.addEventListener('pointercancel', releasePointer);
    document.addEventListener('lostpointercapture', releasePointer);
    window.addEventListener('blur', releaseHeldInputs);
    window.addEventListener('resize', releaseHeldInputs);
    // Keep an opened options panel within the viewport when the fullscreen
    // toolbar wraps into another row or sits below the corner buttons.
    const toolbar = document.querySelector('.toolbar');
    const updateToolbarBottom = () => {
        toolbar.style.setProperty('--toolbar-bottom', `${toolbar.getBoundingClientRect().bottom}px`);
    };
    new ResizeObserver(updateToolbarBottom).observe(toolbar);
    window.addEventListener('resize', updateToolbarBottom);
    document.addEventListener('fullscreenchange', () => {
        releaseHeldInputs();
        callbacks.FullscreenChanged(!!document.fullscreenElement);
    });
    document.addEventListener('change', event => {
        if (event.target.id === 'control-layout' || event.target.matches('input[type=file]')) {
            releaseHeldInputs();
        }
    }, { capture: true });
    document.addEventListener('click', event => {
        for (const menu of document.querySelectorAll('.options-menu[open]')) {
            if (!menu.contains(event.target) || event.target.closest('button, .file-action')) {
                menu.open = false;
            }
        }
    });
    // Saving on hide is the last reliable moment before a tab is closed.
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden') {
            releaseHeldInputs();
            worker.postMessage({ type: 'save' });
        }
    });
    return compiledCodeAvailable;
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
        case 'reply': {
            const { resolve, reject } = pendingRequests.get(message.id);
            pendingRequests.delete(message.id);
            if (message.error) {
                reject(new Error(message.error));
            } else {
                resolve(message.result);
            }
            break;
        }
        case 'download':
            download(message.bytes, message.fileName);
            break;
        case 'status':
            callbacks.Status(message.text);
            break;
        case 'stopped':
            releaseHeldInputs();
            callbacks.Stopped(message.reason);
            break;
        case 'stats':
            callbacks.Stats(message.framesPerSecond, message.averageFrameTime, message.worstFrameTime, message.worstGap,
                message.collections, message.allocatedKilobytes);
            break;
    }
}

function onKey(event, down) {
    if (event.code === 'Escape') {
        document.querySelectorAll('.options-menu[open]').forEach(menu => menu.open = false);
        if (down && !event.repeat && document.fullscreenElement) {
            // Some embedded browsers leave Escape handling to the app.
            document.exitFullscreen().catch(() => {});
        }
        return;
    }
    // Let focused game buttons work with Space and Enter as well as touch.
    const buttonKey = event.code === 'Space' || event.code === 'Enter';
    if (!down && heldButtonKeys.has(event.code)) {
        const button = heldButtonKeys.get(event.code);
        heldButtonKeys.delete(event.code);
        callbacks.Input(Number(button.dataset.input), false);
        updatePressed(button);
        event.preventDefault();
        return;
    }
    const gameButton = event.target.closest('button[data-input]');
    if (gameButton && buttonKey) {
        if (down && !event.repeat) {
            heldButtonKeys.set(event.code, gameButton);
            callbacks.Input(Number(gameButton.dataset.input), true);
            updatePressed(gameButton);
            resumeAudio();
        }
        event.preventDefault();
        return;
    }
    // A held game key must still release after focus moves into a form field.
    if (!down && heldKeys.delete(event.code)) {
        callbacks.Key(event.code, false, false);
        updateKeyPressed(event.code);
        event.preventDefault();
        return;
    }
    // The file picker keeps focus after a ROM is chosen; only text fields take keys.
    const typing = event.target.closest('select, textarea, input:not([type=file]), [contenteditable=true]');
    const activating = buttonKey && event.target.closest('button, summary, input[type=file]');
    if (typing || activating || event.ctrlKey || event.metaKey || event.altKey) {
        return;
    }
    // Browsers only allow audio to start after a user gesture.
    resumeAudio();
    if (event.code === 'Space' && down && !event.repeat) {
        joystick.release();
    }
    if (callbacks.Key(event.code, down, event.repeat)) {
        if (down) {
            heldKeys.add(event.code);
        }
        updateKeyPressed(event.code);
        event.preventDefault();
    }
}

function onPointerDown(event) {
    if (event.target.closest('.toolbar, .fullscreen-actions')) {
        releaseHeldInputs();
    }
    if (joystick.press(event)) {
        return;
    }
    const button = event.target.closest('button[data-input]');
    if (!button || event.button !== 0 || heldPointers.has(event.pointerId)) {
        return;
    }
    event.preventDefault();
    button.setPointerCapture(event.pointerId);
    heldPointers.set(event.pointerId, button);
    callbacks.Input(Number(button.dataset.input), true);
    updatePressed(button);
    resumeAudio();
}

function releasePointer(event) {
    joystick.releasePointer(event);
    joystick.updateKeys(heldKeys);
    const button = heldPointers.get(event.pointerId);
    if (!button) {
        return;
    }
    heldPointers.delete(event.pointerId);
    callbacks.Input(Number(button.dataset.input), false);
    updatePressed(button);
}

function updateKeyPressed(code) {
    joystick.updateKeys(heldKeys);
    for (const button of document.querySelectorAll('button[data-key]')) {
        if (button.dataset.key === code) {
            updatePressed(button);
        }
    }
}

function updatePressed(button) {
    const pressed = heldKeys.has(button.dataset.key)
        || [...heldPointers.values()].includes(button) || [...heldButtonKeys.values()].includes(button);
    button.toggleAttribute('data-pressed', pressed);
}

function releaseHeldInputs() {
    joystick.release();
    for (const code of heldKeys) {
        callbacks.Key(code, false, false);
    }
    heldKeys.clear();
    joystick.updateKeys(heldKeys);
    const pointers = [...heldPointers];
    heldPointers.clear();
    for (const [pointerId, button] of pointers) {
        callbacks.Input(Number(button.dataset.input), false);
        if (button.hasPointerCapture(pointerId)) {
            button.releasePointerCapture(pointerId);
        }
    }
    for (const button of heldButtonKeys.values()) {
        callbacks.Input(Number(button.dataset.input), false);
    }
    heldButtonKeys.clear();
    document.querySelectorAll('button[data-pressed]').forEach(button => button.removeAttribute('data-pressed'));
}

// Ask the worker for something it answers, with the bytes moved to it.
function request(method, bytes) {
    return new Promise((resolve, reject) => {
        const id = ++lastRequest;
        pendingRequests.set(id, { resolve, reject });
        const data = bytes === undefined ? undefined : new Uint8Array(bytes);
        worker.postMessage({ type: 'request', id, method, data }, data === undefined ? [] : [data.buffer]);
    });
}

function download(bytes, fileName) {
    const url = URL.createObjectURL(new Blob([bytes], { type: 'application/octet-stream' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    link.click();
    URL.revokeObjectURL(url);
}

// The ROM bytes; resolves with the status line once the worker has opened them.
export function openGame(rom) {
    return request('open', rom);
}

// A save container for the open game; resolves with the status line.
export function importSave(container) {
    return request('importSave', container);
}

// The worker saves and sends the container back as a download.
export function exportSave() {
    return request('exportSave');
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

export function setCompiledCode(enabled) {
    worker.postMessage({ type: 'compiledCode', enabled });
}

export function save() {
    worker.postMessage({ type: 'save' });
}

export function resumeAudio() {
    if (audio !== null && audio.state === 'suspended') {
        audio.resume();
    }
}

export function setJoystickRepeat(enabled) {
    joystick?.setRepeatEnabled(enabled);
}

export function fullscreenAvailable() {
    return !!document.fullscreenEnabled;
}

export async function toggleFullscreen() {
    if (document.fullscreenElement) {
        await document.exitFullscreen();
    } else {
        document.querySelectorAll('.options-menu[open]').forEach(menu => menu.open = false);
        await document.querySelector('.emulator').requestFullscreen({ navigationUI: 'hide' });
    }
}

// Display preferences, kept between visits.
export function loadSetting(name) {
    try {
        return localStorage.getItem('GeneralPlus.' + name);
    } catch {
        return null;
    }
}

export function storeSetting(name, value) {
    try {
        localStorage.setItem('GeneralPlus.' + name, value);
    } catch {
        // Preferences still apply for this visit when browser storage is blocked.
    }
}
