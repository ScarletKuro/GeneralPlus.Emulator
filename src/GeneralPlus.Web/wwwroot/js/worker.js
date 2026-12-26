// SPDX-License-Identifier: GPL-2.0-or-later
// The emulation worker. It boots a .NET runtime of its own from the app's
// _framework files, without running Main, and drives WorkerCallbacks from
// the worker's animation frames. The functions below are the "worker"
// module that WorkerBridge imports: drawing to the canvas the page
// transferred, sending audio to the page's worklet, IndexedDB saves and
// status messages for the page.

let callbacks = null;
let context = null;
let image = null;
let imageBytes = null;
let audioPort = null;
let database = null;
// The phone's newest sensor reading, which the next frame takes: on a slow phone, readings
// must not queue up behind the game.
let phoneReading = null;
// The last link packet the emulator has, and where to wait for the next (link-waiter.js) if the page prepared it.
let lastLinkPacket = 0;
let linkWaitAddress = null;

self.addEventListener('message', event => {
    const message = event.data;
    switch (message.type) {
        case 'start':
            start(message);
            break;
        case 'audio':
            audioPort = message.port;
            break;
        case 'request':
            answer(message);
            break;
        case 'input':
            // Page and worker clocks start at different times.
            callbacks.SetInput(message.input, message.down, performance.timeOrigin + performance.now() - message.at);
            break;
        case 'touch':
            callbacks.SetTouchRegion(message.region);
            break;
        case 'accessory':
            callbacks.SelectAccessory(message.index);
            break;
        case 'command':
            if (message.action === 'motion.phone') {
                phoneReading = null;
            }
            callbacks.SendInput(message.action, message.value);
            break;
        case 'motionActivity':
            callbacks.SetMotionActivity(message.activity);
            break;
        case 'phoneMotion':
            // The last value is the time since the reading before, also when that one was never taken.
            message.reading[6] += phoneReading?.[6] ?? 0;
            phoneReading = message.reading;
            break;
        case 'linked':
            lastLinkPacket = 0;
            linkWaitAddress = message.waitAddress;
            callbacks.SetLinked(message.linked, linkWaitAddress !== null);
            break;
        case 'linkPacket':
            // Waiting may already have brought it.
            if (message.number > lastLinkPacket) {
                lastLinkPacket = message.number;
                callbacks.ReceiveLinkPacket(message.bytes);
            }
            break;
        case 'handle':
            callbacks.TurnHandle(message.detents);
            break;
        case 'pause':
            callbacks.SetPaused(message.paused);
            break;
        case 'mute':
            callbacks.SetMuted(message.muted);
            break;
        case 'compiledCode':
            callbacks.SetCompiledCode(message.enabled);
            break;
        case 'save':
            callbacks.Save();
            break;
    }
});

async function start({ dotnetUrl, canvas, profileNames, profileTexts, compiledCode }) {
    try {
        context = canvas.getContext('2d');
        // Before the runtime starts, so generated code can use its memory and table.
        const compiled = await import('./compiled-code.js');
        compiled.captureRuntime();
        const { dotnet } = await import(dotnetUrl);
        const runtime = await dotnet.create();
        runtime.setModuleImports('worker', {
            drawFrame, queueAudio, loadSave, bytesOf, storeSave, storeImportedSave, listSaveKeys, postSaveFile, postStatus, postStopped, postStats, postTurnedOver, postCardReader, sendLinkPacket, waitForLinkPackets
        });
        runtime.setModuleImports('compiled-code', compiled.compiledCode);
        const exports = await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
        callbacks = exports.GeneralPlus.Web.Interop.WorkerCallbacks;
        const compiledCodeAvailable = callbacks.Initialize(profileNames, profileTexts, compiledCode);
        self.requestAnimationFrame(onAnimationFrame);
        self.postMessage({ type: 'ready', compiledCodeAvailable });
    } catch (error) {
        self.postMessage({ type: 'failed', message: error?.message ?? String(error) });
    }
}

// Dedicated workers with an OffscreenCanvas get animation frames, timed to
// the display as on the page. A timer-driven loop, which does not wait for
// refreshes, measured the same frame gaps in Edge.
function onAnimationFrame(now) {
    if (phoneReading !== null) {
        callbacks.FollowPhone(...phoneReading);
        phoneReading = null;
    }
    callbacks.Frame(now);
    self.requestAnimationFrame(onAnimationFrame);
}

// A page request that expects an answer: opening a ROM, importing or exporting a save.
async function answer({ id, method, data, sha1, sha256, profile, discardUnsaved, address }) {
    try {
        let result;
        switch (method) {
            case 'open':
                result = await callbacks.Open(data, sha1, sha256, profile, discardUnsaved);
                break;
            case 'selectProfile':
                result = await callbacks.SelectProfile(profile);
                break;
            case 'importSave':
                result = await callbacks.ImportSave(data);
                break;
            case 'hasPreviousSave':
                result = await callbacks.HasPreviousSave();
                break;
            case 'restorePreviousSave':
                result = await callbacks.RestorePreviousSave();
                break;
            case 'coldBoot':
                result = await callbacks.ColdBoot();
                break;
            case 'exportSave':
                result = await callbacks.ExportSave();
                break;
            case 'card':
                result = await callbacks.Card(data);
                break;
            case 'linkWaits':
                result = callbacks.LinkWaits();
                break;
            case 'probeLinkWait':
                result = requestLinkPackets(address, -1, 1000) !== null;
                break;
            default:
                throw new Error(`Unknown request ${method}.`);
        }
        self.postMessage({ type: 'reply', id, result });
    } catch (error) {
        self.postMessage({ type: 'reply', id, failed: true, error: error?.message || String(error) });
    }
}

function postSaveFile(view, fileName) {
    const bytes = view.slice();
    self.postMessage({ type: 'download', bytes, fileName }, [bytes.buffer]);
}

function drawFrame(view, width, height) {
    const canvas = context.canvas;
    if (canvas.width !== width || canvas.height !== height) {
        canvas.width = width;
        canvas.height = height;
        image = null;
        self.postMessage({ type: 'screen', width, height });
    }
    if (image === null) {
        image = context.createImageData(width, height);
        // copyTo accepts a Uint8Array, not the image's Uint8ClampedArray.
        imageBytes = new Uint8Array(image.data.buffer);
    }
    view.copyTo(imageBytes);
    context.putImageData(image, 0, 0);
}

// 16-bit mono samples of one emulated frame, sent to the worklet as floats.
function queueAudio(view) {
    if (audioPort === null) {
        return;
    }
    const bytes = view.slice();
    const samples = new Int16Array(bytes.buffer, 0, bytes.byteLength >> 1);
    const output = new Float32Array(samples.length);
    for (let index = 0; index < samples.length; index++) {
        output[index] = samples[index] / 32768;
    }
    audioPort.postMessage(output, [output.buffer]);
}

function sendLinkPacket(view) {
    const bytes = view.slice();
    self.postMessage({ type: 'linkPacket', bytes, received: lastLinkPacket }, [bytes.buffer]);
}

// Messages from the page only arrive between frames, but a blocking request is answered within one.
function waitForLinkPackets(milliseconds) {
    const answer = linkWaitAddress === null ? null : requestLinkPackets(linkWaitAddress, lastLinkPacket, milliseconds);
    if (answer === null || answer.byteLength === 0) {
        return answer;
    }
    lastLinkPacket = new DataView(answer.buffer).getUint32(0, true);
    return answer.subarray(4);
}

// The packets after a number, behind the last one's number; empty when none came in time, or
// null when no service worker answered.
function requestLinkPackets(address, after, milliseconds) {
    try {
        const request = new XMLHttpRequest();
        request.open('POST', `${address}?after=${after}&limit=${milliseconds}`, false);
        request.responseType = 'arraybuffer';
        request.timeout = milliseconds + 1000;
        request.send();
        if (request.status === 204) {
            return new Uint8Array(0);
        }
        const answered = request.status === 200 && request.getResponseHeader('Content-Type') === 'application/octet-stream';
        return answered ? new Uint8Array(request.response) : null;
    } catch {
        return null;
    }
}

function postStatus(text) {
    self.postMessage({ type: 'status', text });
}

function postStopped(reason) {
    self.postMessage({ type: 'stopped', reason });
}

function postTurnedOver(turnedOver) {
    self.postMessage({ type: 'turnedOver', turnedOver });
}

function postCardReader(on) {
    self.postMessage({ type: 'cardReader', on });
}

function postStats(framesPerSecond, averageFrameTime, worstFrameTime, worstGap, collections, allocatedKilobytes) {
    self.postMessage({ type: 'stats', framesPerSecond, averageFrameTime, worstFrameTime, worstGap, collections, allocatedKilobytes });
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

// A save container as a Uint8Array, or null when there is none.
async function loadSave(key) {
    const db = await openDatabase();
    return await new Promise((resolve, reject) => {
        const request = db.transaction('saves', 'readonly').objectStore('saves').get(key);
        request.onsuccess = () => resolve(request.result ?? null);
        request.onerror = () => reject(request.error);
    });
}

// .NET cannot take an array from a promise, so it receives the save as an
// object and reads its bytes through this.
function bytesOf(bytes) {
    return bytes;
}

// Keys of stored entries starting with a prefix, one per line (a promise of
// an array cannot be marshalled).
async function listSaveKeys(prefix) {
    const db = await openDatabase();
    return await new Promise((resolve, reject) => {
        const range = IDBKeyRange.bound(prefix, prefix + '\uffff');
        const request = db.transaction('saves', 'readonly').objectStore('saves').getAllKeys(range);
        request.onsuccess = () => resolve(request.result.join('\n'));
        request.onerror = () => reject(request.error);
    });
}

// The views are only valid until the first await, so they are copied before it.
function storeSave(key, view) {
    return storeEntries([[key, view.slice()]]);
}

function storeImportedSave(key, view, previousKey, previousView) {
    return storeEntries([[key, view.slice()], [previousKey, previousView.slice()]]);
}

// One transaction: every entry is stored, or none.
async function storeEntries(entries) {
    const db = await openDatabase();
    await new Promise((resolve, reject) => {
        const transaction = db.transaction('saves', 'readwrite');
        const saves = transaction.objectStore('saves');
        for (const [key, bytes] of entries) {
            saves.put(bytes, key);
        }
        transaction.oncomplete = () => resolve();
        // A write that fails aborts too; only then is the reason known, if there is one.
        transaction.onabort = () => reject(transaction.error ?? new Error('The browser did not store the save.'));
    });
}
