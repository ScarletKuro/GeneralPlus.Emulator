// SPDX-License-Identifier: GPL-2.0-or-later
// Checks saving in the real web app, in a headless Chromium browser: a game made here is opened,
// saved and resumed after a reload; a file that is no game leaves it running; an import keeps the
// save it replaces, which can be restored, and the game stands still until that is stored, as what
// it wrote meanwhile would be lost; a refused import changes nothing; a game the browser does not
// store can still be exported to a file; an import that cannot be
// stored says so and leaves the inserted card to its other users, such as another tab; and an import
// whose expansion card cannot be read from the browser's storage goes on without the card. An imported
// device profile can be used at once and after a reload, until it is removed. The game is one no profile
// lists: it starts once its device is chosen, and the choice is remembered.
// Usage: node check-web-saves.mjs BROWSER PUBLISHED_WWWROOT
// Exit code 1 when a check fails.
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { createReadStream, existsSync, mkdtempSync, statSync, writeFileSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { extname, join, normalize } from 'node:path';

const [browserPath, root] = process.argv.slice(2);
if (!browserPath || !root) {
    console.error('Usage: node check-web-saves.mjs BROWSER PUBLISHED_WWWROOT');
    process.exit(2);
}

const sleep = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));
const types = { '.html': 'text/html', '.js': 'text/javascript', '.mjs': 'text/javascript', '.css': 'text/css',
    '.json': 'application/json', '.wasm': 'application/wasm', '.svg': 'image/svg+xml' };
const server = createServer((request, response) => {
    const path = decodeURIComponent(new URL(request.url, 'http://localhost').pathname);
    const file = join(root, normalize(path === '/' ? '/index.html' : path));
    if (!existsSync(file) || !statSync(file).isFile()) {
        response.writeHead(404).end();
        return;
    }
    response.writeHead(200, { 'Content-Type': types[extname(file)] ?? 'application/octet-stream' });
    createReadStream(file).pipe(response);
});
await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
const url = `http://127.0.0.1:${server.address().port}/`;

// A program that loops in place; the last byte tells two games apart.
const work = mkdtempSync(join(tmpdir(), 'web-saves-'));
const game = join(work, 'game.bin');
const image = Buffer.alloc(0x100000, 0xff);
image.write('GP-SPIF-HEADER--0123456789abcdef', 0, 'latin1');
image.writeUInt32LE(0x9040, 0x7c);
image.writeUInt16LE(0xee41, 0x80);
writeFileSync(game, image);
const noGame = join(work, 'no-game.bin');
// The size of one, so that only its contents give it away.
writeFileSync(noGame, Buffer.alloc(0x100000, 0xff));
const profile = join(work, 'mine.json');
writeFileSync(profile, '{"id":"mine","name":"My board","buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}');
// One that lists the game, so that it is the automatic one.
const ownProfile = join(work, 'own.json');
const ownSha1 = createHash('sha1').update(image).digest('hex');
writeFileSync(ownProfile, `{"id":"own","name":"Own board","romSha1":["${ownSha1}"],"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}`);
const noSave = join(work, 'no-save.sav');
writeFileSync(noSave, Buffer.alloc(1000));

// The smallest card the slot takes, with one empty package.
const cardFile = join(work, 'card.bin');
const card = Buffer.alloc(0x20000);
card.writeUInt16LE(card.length / 4096 - 1, 0);
card.write('BANDAINTPD_0_0_0TAMASUMA_TIM0000', 16, 'latin1');
card.writeUInt16LE(0x3232, 4096);
card.writeUInt16LE(1, 4098);
card.writeUInt16LE(0x3233, 2);
createHash('md5').update(card.subarray(0, 64)).digest().copy(card, 64);
writeFileSync(cardFile, card);
// Another card: the header's unchecked rest tells them apart.
const markerAt = 2048;
const otherCardFile = join(work, 'other-card.bin');
card[markerAt] = 23;
writeFileSync(otherCardFile, card);
const otherCardKey = `card:${createHash('sha256').update(card).digest('hex').toUpperCase()}`;

const browser = spawn(browserPath, ['--headless=new', '--disable-gpu', '--no-sandbox', '--remote-debugging-port=0',
    `--user-data-dir=${join(work, 'profile')}`, 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] });
const debugging = await new Promise((resolve, reject) => {
    let text = '';
    browser.stderr.on('data', data => {
        text += data;
        const address = /DevTools listening on ws:\/\/([^/]+)\//.exec(text);
        if (address) {
            resolve(address[1]);
        }
    });
    browser.on('exit', () => reject(new Error(`The browser stopped: ${text}`)));
});
// The browser may list its page a moment after it starts to listen.
let target;
for (let attempt = 0; attempt < 50 && !target; attempt++) {
    target = (await (await fetch(`http://${debugging}/json/list`)).json()).find(entry => entry.type === 'page');
    await sleep(target ? 0 : 100);
}
const socket = new WebSocket(target.webSocketDebuggerUrl);
await new Promise(resolve => socket.addEventListener('open', resolve));
let nextId = 0;
const pending = new Map();
const workers = [];
socket.addEventListener('message', event => {
    const message = JSON.parse(event.data);
    if (message.method === 'Target.attachedToTarget' && message.params.targetInfo.type === 'worker') {
        workers.push(message.params.sessionId);
    }
    pending.get(message.id)?.(message);
    pending.delete(message.id);
});
const send = (method, params = {}, sessionId = undefined) => new Promise(resolve => {
    const id = ++nextId;
    pending.set(id, resolve);
    socket.send(JSON.stringify({ id, method, params, sessionId }));
});
const evaluate = async expression =>
    (await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true })).result?.result?.value;
// In the emulator's worker: the newest, as every reload starts another.
const evaluateInWorker = async expression => {
    for (const sessionId of workers.toReversed()) {
        const reply = await send('Runtime.evaluate', { expression: expression, returnByValue: true }, sessionId);
        if (reply.result?.result?.value != null) {
            return reply.result.result.value;
        }
    }
    throw new Error('The emulator worker did not answer.');
};
// Stores take a second longer from here on; counts the frames shown meanwhile.
const slowStores = `(() => {
    self.framesWhileStoring = 0;
    self.stores = 0;
    let storing = false;
    Object.defineProperty(IDBTransaction.prototype, 'oncomplete', { configurable: true, set(done) {
        storing = true;
        this.addEventListener('complete', () => setTimeout(() => { storing = false; self.stores++; done(); }, 1000));
    } });
    const draw = OffscreenCanvasRenderingContext2D.prototype.putImageData;
    OffscreenCanvasRenderingContext2D.prototype.putImageData = function (...image) {
        self.framesWhileStoring += storing;
        return draw.apply(this, image);
    };
    return true;
})()`;
// Stores are aborted, without an error to report, while self.abortStores is set.
const abortedStores = `(() => {
    const begin = IDBDatabase.prototype.transaction;
    IDBDatabase.prototype.transaction = function (stores, mode) {
        const transaction = begin.call(this, stores, mode);
        if (self.abortStores && mode === 'readwrite') {
            queueMicrotask(() => transaction.abort());
        }
        return transaction;
    };
    return self.abortStores = true;
})()`;
// Reading a card's contents fails from here on.
const unreadableCards = `(() => {
    const get = IDBObjectStore.prototype.get;
    IDBObjectStore.prototype.get = function (key) {
        return String(key).startsWith('card:')
            ? { error: new DOMException('No access', 'UnknownError'), set onerror(failed) { setTimeout(failed); } }
            : get.call(this, key);
    };
    return true;
})()`;
const until = async (what, expression, seconds = 60) => {
    for (let attempt = 0; attempt < seconds * 5; attempt++) {
        if (await evaluate(expression)) {
            return;
        }
        await sleep(200);
    }
    throw new Error(`${what} did not happen; the page says: ${await evaluate('document.body.innerText')}`);
};
const says = text => `document.body.textContent.includes(${JSON.stringify(text)})`;
// Clicked first, as by a player; the browser's own dialog stays closed.
const choose = async (selector, file) => {
    await send('Runtime.evaluate', { expression: `document.querySelector(${JSON.stringify(selector)}).click()`, userGesture: true });
    const { result: { root: page } } = await send('DOM.getDocument', { depth: -1 });
    const { result: { nodeId } } = await send('DOM.querySelector', { nodeId: page.nodeId, selector });
    await send('DOM.setFileInputFiles', { nodeId, files: [file] });
};
const press = text => evaluate(`[...document.querySelectorAll('button.menu-action')]
    .find(button => button.textContent.includes(${JSON.stringify(text)})).click()`);
// The stored entry whose key starts with a prefix, as base64, or null.
const stored = prefix => evaluate(`new Promise((resolve, reject) => {
    const open = indexedDB.open('GeneralPlus.Emulator', 1);
    open.onerror = () => reject(open.error);
    open.onsuccess = () => {
        const request = open.result.transaction('saves').objectStore('saves')
            .getAll(IDBKeyRange.bound(${JSON.stringify(prefix)}, ${JSON.stringify(prefix)} + '\\uffff'));
        request.onsuccess = () => {
            open.result.close();
            const bytes = request.result[0];
            resolve(bytes ? btoa(Array.from(bytes, value => String.fromCharCode(value)).join('')) : null);
        };
    };
})`);
// Writes a stored card as another tab would.
const writeCard = (key, marker) => evaluate(`new Promise((resolve, reject) => {
    const open = indexedDB.open('GeneralPlus.Emulator', 1);
    open.onerror = () => reject(open.error);
    open.onsuccess = () => {
        const transaction = open.result.transaction('saves', 'readwrite');
        const saves = transaction.objectStore('saves');
        const request = saves.get('${key}');
        request.onsuccess = () => {
            request.result[${markerAt}] = ${marker};
            saves.put(request.result, '${key}');
        };
        transaction.oncomplete = () => {
            open.result.close();
            resolve(true);
        };
    };
})`);
const markerOf = async key => Buffer.from(await stored(key), 'base64')[markerAt];
const saveAgain = async () => {
    const before = await stored('save:');
    await press('Save now');
    for (let attempt = 0; attempt < 50; attempt++) {
        await sleep(200);
        if (await stored('save:') !== before) {
            return true;
        }
    }
    return false;
};
const expect = (condition, what) => {
    if (!condition) {
        throw new Error(what);
    }
    console.log(`ok  ${what}`);
};
const openRom = 'input[type=file]:not([aria-label="Import save file"])';
const importSave = 'input[aria-label="Import save file"]';
const importProfile = '#profile-dialog input[type=file]';
const importedProfile = '#profile-dialog input[value^="imported:"]';
const showProfiles = async () => {
    // The interface ignores the button until it has noticed that the last dialog closed.
    await until('The device list', `document.querySelector('#profile-dialog').open || void document.querySelector('.profile-trigger').click()`, 10);
};
const applyProfile = async () => {
    await until('Choosing the device', `!document.querySelector('#profile-dialog .primary').disabled`, 10);
    await evaluate(`document.querySelector('#profile-dialog .primary').click()`);
    await until('The list closing', `!document.querySelector('#profile-dialog').open`, 10);
};
const open = async () => {
    await send('Page.navigate', { url });
    await until('The emulator starting', `document.querySelector(${JSON.stringify(openRom)})?.disabled === false`);
    await choose(openRom, game);
};
const opened = () => until('The game opening', `!!document.querySelector(${JSON.stringify(importSave)})`);
const start = async () => {
    await open();
    await opened();
};

let failure = null;
try {
    await send('Page.enable');
    await send('DOM.enable');
    await send('Page.setInterceptFileChooserDialog', { enabled: true });
    await send('Target.setAutoAttach', { autoAttach: true, waitForDebuggerOnStart: false, flatten: true });
    await open();
    await until('The question', `document.querySelector('#profile-dialog').open`, 10);
    expect(await evaluate(`document.querySelector('#profile-dialog .primary').disabled && !document.querySelector('#profile-dialog input:checked')
        && !document.querySelector(${JSON.stringify(importSave)})`), 'an unknown game waits for its device');
    await evaluate(`document.querySelector('#profile-dialog button[value=cancel]').click()`);
    await until('Going back', says('Ready when you are'), 10);
    await choose(openRom, game);
    await until('The question', `document.querySelector('#profile-dialog').open`, 10);
    await evaluate(`document.querySelector('input[name=device-profile][value=chiikawa]').click()`);
    await applyProfile();
    await opened();
    await press('Save now');
    await until('Saving', says('Saved at'));
    const first = await stored('save:');
    expect(first !== null, 'a game is saved');
    expect(await stored('previous:') === null, 'there is no previous save yet');

    await start();
    await until('Resuming', says('Resumed'));
    expect(true, 'the game resumes after a reload');

    await choose(openRom, noGame);
    await until('The refusal', says('no-game.bin could not be opened'));
    // Only a game still running can be saved again.
    expect(await saveAgain(), 'a file that is no game leaves the old one running');

    await choose(importSave, noSave);
    await until('The refusal', says('no-save.sav could not be imported'));
    expect(await stored('previous:') === null, 'a refused import replaces nothing');

    const save = join(work, 'first.sav');
    writeFileSync(save, Buffer.from(first, 'base64'));
    await evaluateInWorker(slowStores);
    await choose(importSave, save);
    await until('Importing', says('Imported the save. Resumed'));
    const during = await evaluateInWorker('[self.stores, self.framesWhileStoring]');
    expect(during[0] > 0 && during[1] === 0, `the game stands still while an import is stored (${during[1]} frames)`);
    const previous = await stored('previous:');
    expect(previous !== null && previous !== first, 'an import keeps the save it replaces');

    await until('The offer', says('Restore previous save'));
    await press('Restore previous save');
    await until('Restoring', says('Restored the previous save. Resumed'));
    expect(await stored('previous:') !== previous, 'the previous save is restored, and the imported one kept');

    await evaluateInWorker(abortedStores);
    const beforeExport = await stored('save:');
    await evaluate(`(() => {
        const create = URL.createObjectURL;
        URL.createObjectURL = file => (self.exported = file, create.call(URL, file));
        return true;
    })()`);
    await press('Export save');
    await until('The warning', says('only an exported file has your current progress'), 10);
    await until('The file', '!!self.exported', 10);
    const exported = Buffer.from(await evaluate(`self.exported.arrayBuffer().then(bytes =>
        btoa(Array.from(new Uint8Array(bytes), value => String.fromCharCode(value)).join('')))`), 'base64');
    expect(await stored('save:') === beforeExport && !exported.equals(Buffer.from(beforeExport, 'base64')),
        'a game that cannot be stored is exported as it is now');
    await evaluateInWorker('(self.abortStores = false, true)');
    const exportedFile = join(work, 'exported.sav');
    writeFileSync(exportedFile, exported);
    await choose(importSave, exportedFile);
    await until('Importing the export', says('Imported the save. Resumed'), 10);
    expect(true, 'that file continues the game');

    await showProfiles();
    await evaluate(`document.querySelector('input[name=device-profile][value=tamagotchi-smart]').click()`);
    await applyProfile();
    await until('The card slot', `!!document.querySelector('input[aria-label="Insert card file"]')`, 10);
    await choose('input[aria-label="Insert card file"]', cardFile);
    await until('Inserting the card', `!!document.querySelector('.card-menu .has-card')`, 10);
    const cardSave = Buffer.from(await stored('save:'), 'base64');
    const unstored = join(work, 'unstored.sav');
    writeFileSync(unstored, cardSave);
    await choose('input[aria-label="Insert card file"]', otherCardFile);
    await until('Inserting the other card', says('other-card.bin'), 10);

    await writeCard(otherCardKey, 41);
    expect(await saveAgain() && await markerOf(otherCardKey) === 41, 'a save leaves alone what another tab wrote to the card');
    const beforeAbort = await stored('save:');
    await evaluateInWorker('self.abortStores = true');
    await choose(importSave, unstored);
    await until('The failure', says('unstored.sav could not be imported: The browser did not store the save.'), 10);
    expect(await stored('save:') === beforeAbort, 'an import that cannot be stored says so and replaces nothing');
    await evaluateInWorker('(self.abortStores = false, true)');
    await writeCard(otherCardKey, 42);
    expect(await saveAgain() && await markerOf(otherCardKey) === 42, 'the same holds after an import that could not be stored');

    await evaluateInWorker(unreadableCards);
    await choose(importSave, unstored);
    await until('Importing without the card', says('Imported the save. Resumed'), 10);
    expect(await evaluate(says('could not be read from the card library')), 'an import whose card cannot be read goes on without it');

    await showProfiles();
    await choose(importProfile, noSave);
    await until('The refusal', says('no-save.sav was not imported'), 10);
    await choose(importProfile, profile);
    await until('Importing the profile', `!!document.querySelector('${importedProfile}:checked')`, 10);
    await applyProfile();
    await until('The restart', says('Device restarted with My board'), 10);
    await start();
    await until('Opening with the profile', `document.querySelector('.profile-trigger').textContent.includes('My board')`, 10);
    expect(true, 'an imported device profile is used, also after a reload');
    await showProfiles();
    await evaluate(`document.querySelector('input[name=device-profile][value=chiikawa]').click()`);
    await applyProfile();
    await showProfiles();
    await evaluate(`document.querySelector('.profile-remove').click()`);
    await until('The question', `document.querySelector('.profile-remove').textContent.includes('Remove?')`, 10);
    await evaluate(`document.querySelector('.profile-remove').click()`);
    await until('Removing it', `!document.querySelector('${importedProfile}')`, 10);
    expect(await evaluate(`Object.keys(localStorage).every(key => !key.includes('importedProfile'))`), 'a removed profile is forgotten');

    await choose(importProfile, ownProfile);
    await until('Importing the profile', `!!document.querySelector('${importedProfile}:checked')`, 10);
    await applyProfile();
    await until('The restart', says('Device restarted with Own board'), 10);
    await showProfiles();
    await choose(importProfile, profile);
    await until('Importing another profile', `document.querySelector('${importedProfile}:checked')?.value.endsWith('/mine')`, 10);
    await evaluate(`document.querySelector('input[name=device-profile][value=auto]').click()`);
    await sleep(300);
    expect(!await evaluate(`!!document.querySelector('#profile-dialog .profile-change-hint')`), 'the profile in use is offered without a restart');
    await applyProfile();
    await until('The answer', says('Device profile: Automatic · Own board'), 10);
    expect(true, 'another import does not restart the game');
} catch (error) {
    failure = error;
} finally {
    socket.close();
    browser.removeAllListeners('exit');
    browser.kill();
    server.close();
    server.closeAllConnections();
}
if (failure !== null) {
    console.error(`FAILED ${failure.message}`);
    process.exit(1);
}
process.exit(0);
