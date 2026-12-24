// SPDX-License-Identifier: GPL-2.0-or-later
// Checks the touch interface for one game on a phone-sized viewport in the four states the
// browser and Android reach: portrait and landscape, each with and without fullscreen. It loads
// the ROM through the running web app, saves a screenshot of each state (and of an accessory
// panel when the profile has one), and reports visible controls that leave the screen.
// Usage: node check-touch-layout.mjs BROWSER URL ROM OUTPUT_PREFIX [WIDTH] [HEIGHT]
// Exit code 1 when a control or panel does not fit.
import { spawn } from 'node:child_process';
import { mkdtempSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const [browserPath, url, rom, prefix, width = '390', height = '844'] = process.argv.slice(2);
if (!browserPath || !url || !rom || !prefix) {
    console.error('Usage: node check-touch-layout.mjs BROWSER URL ROM OUTPUT_PREFIX [WIDTH] [HEIGHT]');
    process.exit(2);
}

const sleep = milliseconds => new Promise(resolve => setTimeout(resolve, milliseconds));
const port = 9300 + Math.floor(Math.random() * 600);
const profile = mkdtempSync(join(tmpdir(), 'touch-layout-'));
const browser = spawn(browserPath, ['--headless=new', '--disable-gpu', `--remote-debugging-port=${port}`,
    `--user-data-dir=${profile}`, 'about:blank'], { stdio: 'ignore' });

let target;
for (let attempt = 0; attempt < 50 && !target; attempt++) {
    await sleep(200);
    try {
        const list = await (await fetch(`http://127.0.0.1:${port}/json/list`)).json();
        target = list.find(entry => entry.type === 'page');
    } catch {
        // The browser is still starting.
    }
}
if (!target) {
    browser.kill();
    throw new Error('The browser did not open a debugging page.');
}

const socket = new WebSocket(target.webSocketDebuggerUrl);
await new Promise(resolve => socket.addEventListener('open', resolve));
let nextId = 0;
const pending = new Map();
socket.addEventListener('message', event => {
    const message = JSON.parse(event.data);
    if (message.id && pending.has(message.id)) {
        pending.get(message.id)(message);
        pending.delete(message.id);
    }
});
const send = (method, params = {}) => new Promise(resolve => {
    const id = ++nextId;
    pending.set(id, resolve);
    socket.send(JSON.stringify({ id, method, params }));
});
const evaluate = async expression =>
    (await send('Runtime.evaluate', { expression, returnByValue: true })).result?.result?.value;
const click = async selector => {
    const point = await evaluate(`(() => {
        const r = document.querySelector(${JSON.stringify(selector)})?.getBoundingClientRect();
        return r ? [r.x + r.width / 2, r.y + r.height / 2] : null;
    })()`);
    if (!point) {
        return false;
    }
    for (const type of ['mousePressed', 'mouseReleased']) {
        await send('Input.dispatchMouseEvent', { type, x: point[0], y: point[1], button: 'left', clickCount: 1 });
    }
    return true;
};

const problems = [];
const check = async name => {
    await sleep(1500);
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    writeFileSync(`${prefix}-${name}.png`, Buffer.from(shot.result.data, 'base64'));
    // Controls inside a scrolling area (a panel's tile list) are reachable by scrolling, so
    // the area itself is checked instead of what is scrolled out of view.
    const outside = await evaluate(`[...document.querySelectorAll('.touch-controls :is(button, summary, [role=group], [role=slider])')]
        .filter(element => element.checkVisibility())
        .map(element => {
            for (let parent = element.parentElement; parent; parent = parent.parentElement) {
                const overflow = getComputedStyle(parent).overflowY;
                if ((overflow === 'auto' || overflow === 'scroll') && parent.scrollHeight > parent.clientHeight) {
                    return parent;
                }
            }
            return element;
        })
        .filter((element, index, all) => all.indexOf(element) === index)
        .filter(element => {
            const r = element.getBoundingClientRect();
            return r.left < 0 || r.top < 0 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5;
        })
        .map(element => element.getAttribute('aria-label') || element.className || element.textContent.trim())`);
    const visible = await evaluate(`[...document.querySelectorAll('.touch-controls button')].filter(element => element.checkVisibility()).length`);
    if (visible === 0) {
        problems.push(`${name}: no touch controls are visible`);
    }
    for (const control of outside) {
        problems.push(`${name}: "${control}" is off screen`);
    }
    console.log(`${name}: ${outside.length === 0 ? 'all controls on screen' : outside.length + ' off screen'}`);
};
const panel = async name => {
    if (!(await click('.accessory-slot, .barcode-menu > summary'))) {
        return;
    }
    await check(`${name}-panel`);
    const fits = await evaluate(`(() => {
        const r = document.querySelector('.accessory-panel').getBoundingClientRect();
        return r.top >= 0 && r.left >= 0 && r.bottom <= innerHeight + 0.5 && r.right <= innerWidth + 0.5;
    })()`);
    if (!fits) {
        problems.push(`${name}: the accessory panel does not fit`);
    }
    await click('.accessory-panel .icon-action[data-close-menu]');
    await sleep(500);
};

// The help dialog opens beside the device's name, which fullscreen keeps in its toolbar.
const help = async name => {
    const folded = !(await evaluate('document.querySelector(".help-trigger").checkVisibility()'));
    if (folded) {
        await click('[aria-controls=emulator-toolbar]');
        await sleep(500);
    }
    await check(`${name}-toolbar`);
    await click('.help-trigger');
    await check(`${name}-help`);
    const fits = await evaluate(`(() => {
        const dialog = document.querySelector('#help-dialog');
        const body = dialog.querySelector('.help-body');
        const r = dialog.getBoundingClientRect();
        const button = dialog.querySelector('.help-footer button').getBoundingClientRect();
        return dialog.open && r.top >= 0 && r.left >= 0 && r.bottom <= innerHeight + 0.5 && r.right <= innerWidth + 0.5
            && button.bottom <= r.bottom && body.clientHeight >= 100 && body.scrollWidth <= body.clientWidth;
    })()`);
    if (!fits) {
        problems.push(`${name}: the help dialog did not open or does not fit`);
    }
    await click('.help-footer button');
    await sleep(500);
    if (folded) {
        await click('[aria-controls=emulator-toolbar]');
        await sleep(500);
    }
};

const portrait = { width: +width, height: +height, deviceScaleFactor: 2, mobile: true,
    screenOrientation: { type: 'portraitPrimary', angle: 0 } };
const landscape = { width: +height, height: +width, deviceScaleFactor: 2, mobile: true,
    screenOrientation: { type: 'landscapePrimary', angle: 90 } };

try {
    await send('Page.enable');
    await send('DOM.enable');
    await send('Runtime.enable');
    await send('Emulation.setDeviceMetricsOverride', portrait);
    await send('Emulation.setTouchEmulationEnabled', { enabled: true });
    await send('Page.navigate', { url });
    let pageReady = false;
    for (let attempt = 0; attempt < 120 && !pageReady; attempt++) {
        await sleep(1000);
        pageReady = await evaluate('!!document.querySelector("input[type=file]")');
    }
    if (!pageReady) {
        throw new Error('The web app never showed its ROM picker.');
    }
    await sleep(2000);
    const { result: { root } } = await send('DOM.getDocument', { depth: -1, pierce: true });
    const { result: { nodeId } } = await send('DOM.querySelector', { nodeId: root.nodeId, selector: 'input[type=file]' });
    await send('DOM.setFileInputFiles', { nodeId, files: [rom] });
    // Without controls every bounds check would pass: a ROM that never loads fails.
    let loaded = false;
    // The development server runs ROM identification without WebAssembly AOT.
    for (let attempt = 0; attempt < 180 && !loaded; attempt++) {
        await sleep(1000);
        loaded = await evaluate('!!document.querySelector(".touch-controls button")');
    }
    if (!loaded) {
        throw new Error('The ROM did not load: no touch controls appeared.');
    }
    await sleep(3000);

    await check('portrait');
    await panel('portrait');
    await help('portrait');
    await send('Emulation.setDeviceMetricsOverride', landscape);
    await check('landscape');
    await panel('landscape');
    await help('landscape');
    // Browsers grant fullscreen only to the page in front.
    await send('Page.bringToFront');
    if (await click('.fullscreen-action')) {
        await sleep(1000);
        if (!(await evaluate('!!document.fullscreenElement'))) {
            problems.push('the browser refused fullscreen, so those layouts were not checked');
        }
        await check('landscape-full');
        await panel('landscape-full');
        await help('landscape-full');
        await send('Emulation.setDeviceMetricsOverride', portrait);
        await check('portrait-full');
        await panel('portrait-full');
        await help('portrait-full');
    } else {
        problems.push('no fullscreen button to press');
    }
} finally {
    socket.close();
    browser.kill();
}

for (const problem of problems) {
    console.log(`PROBLEM ${problem}`);
}
process.exit(problems.length === 0 ? 0 : 1);
