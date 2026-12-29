// SPDX-License-Identifier: GPL-2.0-or-later
// A page in a headless Chromium browser, driven through its debugging protocol, for the scripts
// that look at the interface.
import { spawn } from 'node:child_process';
import { mkdtempSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

export const sleep = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));

/** Start a browser with one page. `close` stops it. */
export async function openPage(browserPath) {
    // Only the local page loads: ad blockers and the like on this computer add their own buttons to pages otherwise.
    const browser = spawn(browserPath, ['--headless=new', '--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE localhost, EXCLUDE 127.0.0.1', '--disable-gpu', '--hide-scrollbars', '--remote-debugging-port=0',
        `--user-data-dir=${mkdtempSync(join(tmpdir(), 'interface-page-'))}`, 'about:blank'], { stdio: ['ignore', 'ignore', 'pipe'] });
    const address = await new Promise((resolve, reject) => {
        let text = '';
        browser.stderr.on('data', data => {
            text += data;
            const found = /DevTools listening on ws:\/\/([^/]+)\//.exec(text);
            if (found) {
                resolve(found[1]);
            }
        });
        browser.on('exit', () => reject(new Error(`The browser stopped: ${text}`)));
    });
    let target;
    for (let attempt = 0; !target && attempt < 100; attempt++) {
        target = (await (await fetch(`http://${address}/json/list`)).json()).find(entry => entry.type === 'page');
        await sleep(target ? 0 : 50);
    }
    if (!target) {
        browser.kill();
        throw new Error('The browser did not open a page.');
    }
    const socket = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise(resolve => socket.addEventListener('open', resolve));
    let nextId = 0;
    const pending = new Map();
    socket.addEventListener('message', event => {
        const message = JSON.parse(event.data);
        pending.get(message.id)?.(message);
        pending.delete(message.id);
    });
    const send = (method, params = {}) => new Promise((resolve, reject) => {
        const id = ++nextId;
        pending.set(id, message => message.error ? reject(new Error(`${method}: ${message.error.message}`)) : resolve(message.result));
        socket.send(JSON.stringify({ id, method, params }));
    });
    const evaluate = async expression => {
        const { result, exceptionDetails } = await send('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true });
        if (exceptionDetails) {
            throw new Error(exceptionDetails.exception?.description ?? exceptionDetails.text);
        }
        return result.value;
    };
    const waitFor = async (expression, what, milliseconds = 15000) => {
        for (const end = Date.now() + milliseconds; Date.now() < end; await sleep(30)) {
            if (await evaluate(expression)) {
                return;
            }
        }
        throw new Error(`Waited too long for ${what}.`);
    };
    const click = async selector => {
        const point = await evaluate(`(() => {
            const r = document.querySelector(${JSON.stringify(selector)})?.getBoundingClientRect();
            return r && r.width > 0 ? [r.x + r.width / 2, r.y + r.height / 2] : null;
        })()`);
        if (!point) {
            return false;
        }
        for (const type of ['mousePressed', 'mouseReleased']) {
            await send('Input.dispatchMouseEvent', { type, x: point[0], y: point[1], button: 'left', clickCount: 1 });
        }
        return true;
    };
    return {
        send, evaluate, waitFor, click,
        close() {
            socket.close();
            browser.kill();
        }
    };
}
