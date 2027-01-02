// SPDX-License-Identifier: GPL-2.0-or-later
// The page's browser host: it starts the emulation worker (worker.js), hands
// it the canvas and a port to the audio worklet (audio-processor.js),
// forwards commands to it and passes its status back to .NET. .NET calls the
// exported functions through JSImport (PageBridge) and receives worker status
// through PageCallbacks. The interface's own page behaviour, input included,
// is GeneralPlus.Interface's interface.js.

const SampleRate = 48000;
import { DeviceMotionSource } from './device-motion.js';
import { setOutputGain } from './output-volume.js';
import { LinkMailbox } from './link-mailbox.js';
import { canWait, prepareWaiting, useMailbox, waitAddress } from './link-waiting.js';
import { InternetLink } from '../_content/GeneralPlus.Interface/js/internet-link.js';
let motionPaused = false;
const deviceMotion = new DeviceMotionSource(activity => {
    worker?.postMessage({ type: 'motionActivity', activity: motionPaused ? 0 : activity });
}, reading => {
    if (reading === null) {
        sendInput('motion.phone', 0);
    } else if (!motionPaused) {
        worker?.postMessage({ type: 'phoneMotion', reading });
    }
});
let callbacks = null;
let worker = null;
let link = null;
let linkMailbox = null;
let audio = null;
let volume = null;
let audioMuted = false;
// Requests awaiting the worker's reply, by id.
const pendingRequests = new Map();
let lastRequest = 0;

export async function start(canvasId, profileNames, profileTexts, compiledCode) {
    const runtime = await globalThis.getDotnetRuntime(0);
    const exports = await runtime.getAssemblyExports('GeneralPlus.Web.dll');
    callbacks = exports.GeneralPlus.Web.Interop.PageCallbacks;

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

    // Browsers only allow audio to start after a user gesture, which the interface reports.
    document.addEventListener('generalplus-gesture', resumeAudio);
    // Saving on hide is the last reliable moment before a tab is closed.
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden') {
            worker.postMessage({ type: 'save' });
        }
    });
    // The other player then need not wait for the connection to time out.
    window.addEventListener('pagehide', () => link?.close());
    return compiledCodeAvailable;
}

// The worklet plays what the worker sends it over a port of its own, so audio
// does not pass through this thread.
async function startAudio() {
    audio = new AudioContext({ sampleRate: SampleRate });
    await audio.audioWorklet.addModule(new URL('audio-processor.js', import.meta.url));
    const node = new AudioWorkletNode(audio, 'emulator-audio', { numberOfInputs: 0, outputChannelCount: [1] });
    volume = new GainNode(audio);
    node.connect(volume).connect(audio.destination);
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
            if (message.failed) {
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
            callbacks.Stopped(message.reason);
            break;
        case 'screen':
            callbacks.ScreenSize(message.width, message.height);
            break;
        case 'linkPacket':
            linkMailbox?.received(message.received);
            link?.send(message.bytes);
            break;
        case 'cardReader':
            callbacks.CardReader(message.on);
            break;
        case 'turnedOver':
            callbacks.TurnedOver(message.turnedOver);
            break;
        case 'stats':
            callbacks.Stats(message.framesPerSecond, message.averageFrameTime, message.worstFrameTime, message.worstGap,
                message.collections, message.allocatedKilobytes);
            break;
    }
}

function resumeAudio() {
    if (audio !== null && !audioMuted && audio.state === 'suspended') {
        audio.resume();
    }
}

// Ask the worker for something it answers, with the bytes moved to it.
function request(method, bytes, options) {
    return new Promise((resolve, reject) => {
        const id = ++lastRequest;
        pendingRequests.set(id, { resolve, reject });
        const data = bytes === undefined ? undefined : new Uint8Array(bytes);
        worker.postMessage({ type: 'request', id, method, data, ...options }, data === undefined ? [] : [data.buffer]);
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

// The ROM bytes; resolves with the status line once the worker has opened them, or with null
// when the running game could not be saved and stays open.
export function openGame(rom, sha1, sha256, profile, discardUnsaved) {
    return request('open', rom, { sha1, sha256, profile, discardUnsaved });
}

// A ROM's SHA1 and SHA-256, or nothing where the browser keeps its hashing from the page.
export async function fingerprint(rom) {
    if (!globalThis.crypto?.subtle) {
        return '';
    }
    const hashes = [];
    for (const algorithm of ['SHA-1', 'SHA-256']) {
        const digest = new Uint8Array(await crypto.subtle.digest(algorithm, rom));
        hashes.push(Array.from(digest, value => value.toString(16).padStart(2, '0')).join('').toUpperCase());
    }
    return hashes.join(' ');
}

export function selectProfile(profile) {
    return request('selectProfile', undefined, { profile });
}

const ImportedProfile = 'GeneralPlus.importedProfile:';

// Names and files in turn.
export function loadImportedProfiles() {
    try {
        return JSON.stringify(Object.keys(localStorage)
            .filter(key => key.startsWith(ImportedProfile))
            .sort()
            .flatMap(key => [key.slice(ImportedProfile.length), localStorage.getItem(key)]));
    } catch {
        // Storage is blocked.
        return '[]';
    }
}

export function storeImportedProfile(name, text) {
    if (text === null) {
        localStorage.removeItem(ImportedProfile + name);
    } else {
        localStorage.setItem(ImportedProfile + name, text);
    }
}

export function useImportedProfiles(names, texts) {
    return request('useImportedProfiles', undefined, { names, texts });
}

export function exportProfile(fileName, text) {
    download(new TextEncoder().encode(text), fileName);
}

// A save container for the open game; resolves with the status line.
export function importSave(container) {
    return request('importSave', container);
}

// Whether an import replaced a save of the open game, which is kept.
export function hasPreviousSave() {
    return request('hasPreviousSave');
}

export function restorePreviousSave() {
    return request('restorePreviousSave');
}

export function coldBoot() {
    return request('coldBoot');
}

// The worker saves and sends the container back as a download.
export function exportSave() {
    return request('exportSave');
}

export function card(command) {
    return request('card', command);
}

export function setInput(input, down) {
    worker.postMessage({ type: 'input', input, down, at: performance.timeOrigin + performance.now() });
}

export function setTouchRegion(region) {
    worker.postMessage({ type: 'touch', region });
}

export function selectAccessory(index) {
    worker.postMessage({ type: 'accessory', index });
}

export function sendInput(action, value) {
    worker?.postMessage({ type: 'command', action, value });
}

export function turnHandle(detents) {
    worker.postMessage({ type: 'handle', detents });
}

export function setPaused(paused) {
    motionPaused = paused;
    deviceMotion.reset();
    if (paused) worker.postMessage({ type: 'motionActivity', activity: 0 });
    worker.postMessage({ type: 'pause', paused });
}

// use: 0 rests, 1 reports how strongly the phone moves, 2 reports every reading (DeviceMotionUse).
export async function setDeviceMotion(use, requestPermission) {
    if (use === 0) {
        deviceMotion.stop();
        return 0;
    }
    return await deviceMotion.enable(requestPermission, use === 2);
}

export function setMuted(muted) {
    audioMuted = muted;
    worker.postMessage({ type: 'mute', muted });
    if (audio !== null) {
        if (muted) {
            audio.suspend();
        } else {
            audio.resume();
        }
    }
}

export function setVolume(gain) {
    if (volume !== null) {
        setOutputGain(audio, volume.gain, gain);
    }
}

export function setCompiledCode(enabled) {
    worker.postMessage({ type: 'compiledCode', enabled });
}

export function canWaitForLink() {
    return canWait();
}

// The connection lives on the page, as workers have none; the worker sends and gets its packets.
async function openLink() {
    closeLink();
    const mailbox = new LinkMailbox();
    linkMailbox = mailbox;
    let address = null;
    if (await request('linkWaits')) {
        address = waitAddress(mailbox.id);
        useMailbox(mailbox);
        await prepareWaiting(() => request('probeLinkWait', undefined, { address }));
    }
    if (linkMailbox !== mailbox) {
        throw new Error('The link was cancelled.');
    }
    link = new InternetLink((state, message) => {
        worker.postMessage({ type: 'linked', linked: state === 'Connected', waitAddress: address });
        callbacks.LinkStatus(state, message);
    }, bytes => {
        const number = mailbox.add(bytes);
        worker.postMessage({ type: 'linkPacket', number, bytes }, [bytes.buffer]);
    });
    return link;
}

export async function inviteLink() {
    return (await openLink()).invite();
}

export async function answerLink(invite) {
    return (await openLink()).answer(invite);
}

export async function acceptLink(reply) {
    await link?.accept(reply);
}

export function closeLink() {
    link?.close();
    link = null;
    linkMailbox = null;
    useMailbox(null);
    worker.postMessage({ type: 'linked', linked: false, waitAddress: null });
}

export function save() {
    worker.postMessage({ type: 'save' });
}
