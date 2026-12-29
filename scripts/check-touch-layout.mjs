// SPDX-License-Identifier: GPL-2.0-or-later
// Checks the touch interface for one game on a phone-sized viewport in the four states the
// browser and Android reach: portrait and landscape, each with and without fullscreen. It loads
// the ROM through the running web app, saves a screenshot of each state (and of an accessory
// panel when the profile has one), and reports visible controls that leave the screen. The
// dialog of a card reader is also opened at the height a phone's keyboard leaves, and used by keyboard.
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
// Only the local page loads: ad blockers and the like on this computer add their own buttons to pages otherwise.
const browser = spawn(browserPath, ['--headless=new', '--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE localhost, EXCLUDE 127.0.0.1', '--disable-gpu', `--remote-debugging-port=${port}`,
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
// A one-shot button such as Shake acts once when tapped, also while another finger holds a game button.
const twoFingers = async name => {
    const points = await evaluate(`(() => {
        const centre = element => { const r = element.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 }; };
        const held = document.querySelector('.touch-controls .action-button[data-input]');
        const tapped = document.querySelector('.touch-controls [data-press]');
        if (!held || !tapped) return null;
        window.tapsCounted = 0;
        document.addEventListener('click', event => { if (event.target.closest('[data-press]')) window.tapsCounted++; });
        return { held: { ...centre(held), id: 1 }, tapped: { ...centre(tapped), id: 2 } };
    })()`);
    if (!points) {
        return;
    }
    const touch = async (type, ...touchPoints) => {
        await send('Input.dispatchTouchEvent', { type, touchPoints });
        await sleep(100);
    };
    await touch('touchStart', points.held);
    await touch('touchStart', points.held, points.tapped);
    // The end of a touch names the finger that leaves.
    await touch('touchEnd', points.tapped);
    if (!await evaluate('document.querySelector(".touch-controls .action-button[data-input]").hasAttribute("data-pressed")')) {
        problems.push(`${name}: a second finger lets go of the held button`);
    }
    await touch('touchEnd', points.held);
    const both = await evaluate('window.tapsCounted');
    await touch('touchStart', points.tapped);
    await touch('touchEnd');
    await sleep(500);
    const alone = await evaluate('window.tapsCounted') - both;
    if (both !== 1 || alone !== 1) {
        problems.push(`${name}: a tapped button acted ${both} times while another was held and ${alone} times alone, not once`);
    }
};
// Pull each handle independently, then leave both at a notch after lifting the thumb.
const checkLevers = async name => {
    const tracks = await evaluate(`Array.from(document.querySelectorAll('.lever-track input'), input => {
        const r = input.getBoundingClientRect();
        return { x: r.x + r.width / 3, y: r.top, height: r.height };
    })`);
    if (!tracks.length) {
        return;
    }
    const move = async (track, from, to) => {
        const point = notch => ({ x: track.x, y: track.y + (notch + 0.5) * track.height / 3, id: 1 });
        await send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [point(from)] });
        await send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [point(to)] });
        await send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
        await sleep(200);
    };
    const [brake, power] = tracks;
    await move(brake, 0, 1);
    await move(power, 0, 2);
    const stops = await evaluate("Array.from(document.querySelectorAll('.lever-track .selected'), s => s.textContent).join(',')");
    if (stops !== 'Light,Fast') {
        problems.push(`${name}: expected light braking and fast power, saw ${stops}`);
    }
    // Touch leaves the last slider focused. Both pairs of keys must still drive the game.
    await evaluate("document.querySelector('.power input').focus()");
    for (const [code, key] of [['KeyW', 'w'], ['ArrowUp', 'ArrowUp']]) {
        for (const type of ['keyDown', 'keyUp']) {
            await send('Input.dispatchKeyEvent', { type, code, key });
        }
    }
    await sleep(250);
    const eased = await evaluate("Array.from(document.querySelectorAll('.lever-track .selected'), s => s.textContent).join(',')");
    if (eased !== 'Off,Slow') {
        problems.push(`${name}: game keys after dragging left the handles at ${eased}`);
    }
    await move(power, 1, 0);
};

// Steering with one thumb, the other slides from the accelerator onto the button beside it and back.
const slide = async name => {
    const points = await evaluate(`(() => {
        const centre = element => { const r = element.getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2, width: r.width }; };
        const first = document.querySelector('.touch-controls [data-slide-to]');
        if (!first) return null;
        const second = document.querySelector('.touch-controls .action-button[data-input="' + first.dataset.slideTo + '"]');
        return { wheel: centre(document.querySelector('.touch-controls [data-tilt]')), first: centre(first), second: centre(second) };
    })()`);
    if (!points) {
        return;
    }
    const touch = async (type, ...touchPoints) => {
        await send('Input.dispatchTouchEvent', { type, touchPoints });
        await sleep(100);
    };
    const held = () => evaluate(`(() => {
        const first = document.querySelector('.touch-controls [data-slide-to]');
        const second = document.querySelector('.touch-controls .action-button[data-input="' + first.dataset.slideTo + '"]');
        const steered = Number(document.querySelector('.touch-controls [data-tilt]').style.getPropertyValue('--tilt')) > 0.3;
        return [steered, first.hasAttribute('data-pressed'), second.hasAttribute('data-pressed')].map(Number).join('');
    })()`);
    const { wheel, first, second } = points;
    const steering = { x: wheel.x + wheel.width * 0.15, y: wheel.y, id: 1 };
    const thumb = part => ({ x: first.x + (second.x - first.x) * part, y: first.y + (second.y - first.y) * part, id: 2 });
    const states = [];
    await touch('touchStart', { ...wheel, id: 1 });
    await touch('touchMove', steering);
    await touch('touchStart', steering, thumb(0));
    states.push(await held());
    for (const part of [0.55, 0, 1, 0]) {
        await touch('touchMove', steering, thumb(part));
        states.push(await held());
    }
    await touch('touchMove', steering, thumb(1));
    await touch('touchEnd', thumb(1));
    states.push(await held());
    await touch('touchEnd', steering);
    if (states.join(' ') !== '110 111 110 111 110 100') {
        problems.push(`${name}: sliding between two buttons while steering went ${states.join(' ')}`);
    }
};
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

// The volume is behind the toolbar's speaker, or in the options where there is no room for that.
const sound = async name => {
    const folded = !(await evaluate('document.querySelector(".toolbar").checkVisibility({ visibilityProperty: true, opacityProperty: true })'));
    if (folded) {
        await click('[aria-controls=emulator-toolbar]');
        await sleep(500);
    }
    const speaker = await evaluate('document.querySelector(".sound-menu").checkVisibility()');
    const menu = speaker ? '.sound-menu' : '.options-menu:not(.card-menu)';
    await click(`${menu} > summary`);
    await check(`${name}-sound`);
    const works = await evaluate(`(() => {
        const control = document.querySelector('${menu} .volume-control');
        const inside = [control, ...control.children].every(element => {
            const r = element.getBoundingClientRect();
            return r.width > 0 && r.top >= 0 && r.left >= 0 && r.bottom <= innerHeight + 0.5 && r.right <= innerWidth + 0.5;
        });
        const slider = control.querySelector('input');
        const r = slider.getBoundingClientRect();
        return inside && r.width >= 100 && document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2) === slider;
    })()`);
    if (!works) {
        problems.push(`${name}: the volume slider does not fit or is covered`);
    }
    await click(`${menu} > summary`);
    if (folded) {
        await click('[aria-controls=emulator-toolbar]');
    }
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

// The dialog that finds a card: its list and its button must both be in reach.
const cards = async (name, listHeight, inspect = null) => {
    if (!(await click('.card-trigger'))) {
        return;
    }
    await check(`${name}-cards`);
    const fits = await evaluate(`(() => {
        const dialog = document.querySelector('#card-dialog');
        const r = dialog.getBoundingClientRect();
        const swipe = dialog.querySelector('.barcode-swipe').getBoundingClientRect();
        const list = dialog.querySelector('.nfc-cards').getBoundingClientRect();
        return dialog.open && r.top >= 0 && r.left >= 0 && r.bottom <= innerHeight + 0.5 && r.right <= innerWidth + 0.5
            && swipe.top >= r.top && swipe.bottom <= r.bottom && dialog.scrollWidth <= dialog.clientWidth
            && Math.min(list.bottom, r.bottom) - list.top >= ${listHeight}
            // Only the list scrolls, unless the screen is too short for the rest.
            && (innerHeight < 500 && innerWidth < 640 || dialog.scrollHeight <= dialog.clientHeight + 1);
    })()`);
    if (!fits) {
        problems.push(`${name}: the card dialog did not open, or its list or button is cut off, or more than its list scrolls`);
    }
    await inspect?.();
    await click('#card-dialog button[value=cancel]');
    await sleep(500);
};

// Finds a card by name and moves on from it with the arrow keys.
const cardKeys = async () => {
    const press = async key => {
        for (const type of ['keyDown', 'keyUp']) {
            await send('Input.dispatchKeyEvent', { type, code: key, key });
        }
        await sleep(300);
    };
    const chosen = '[...document.querySelectorAll(".nfc-cards [role=radio]")].findIndex(card => card.ariaChecked === "true")';
    const before = await evaluate(chosen);
    await press('ArrowRight');
    if (await evaluate(chosen) !== before + 1 || await evaluate('document.querySelectorAll(".nfc-cards [tabindex=\\"0\\"]").length') !== 1) {
        problems.push('the arrow keys do not move through the cards');
    }
    const name = await evaluate('document.querySelectorAll(".barcode-piece")[5].title.split(": ")[1]');
    await evaluate('document.querySelector("#card-dialog input").focus()');
    await send('Input.insertText', { text: name });
    await sleep(500);
    await press('Enter');
    if (await evaluate('document.querySelector(".barcode-info strong")?.textContent') !== name || !(await evaluate('document.querySelector("#card-dialog").open'))) {
        problems.push(`searching for "${name}" does not choose it`);
    }
    // The other states need the whole list.
    await evaluate('(() => { const search = document.querySelector("#card-dialog input"); search.value = ""; search.dispatchEvent(new Event("input", { bubbles: true })); })()');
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
        // A picker that is still disabled ignores the file.
        pageReady = await evaluate('!!document.querySelector("input[type=file]:not([disabled])")');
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
    await checkLevers('portrait');
    await slide('portrait');
    await panel('portrait');
    await sound('portrait');
    await help('portrait');
    await cards('portrait', 280, cardKeys);
    // Searching brings up the phone's keyboard, which leaves about half the height.
    await send('Emulation.setDeviceMetricsOverride', { ...portrait, height: 450 });
    await cards('portrait-short', 80);
    await send('Emulation.setDeviceMetricsOverride', portrait);
    await sleep(500);
    await send('Emulation.setDeviceMetricsOverride', landscape);
    await check('landscape');
    await checkLevers('landscape');
    await slide('landscape');
    await panel('landscape');
    await sound('landscape');
    await help('landscape');
    await cards('landscape', 200);
    // Many phones are this short on their side.
    await send('Emulation.setDeviceMetricsOverride', { ...landscape, width: 780, height: 360 });
    await sleep(500);
    await cards('landscape-short', 200);
    await send('Emulation.setDeviceMetricsOverride', landscape);
    await sleep(500);
    await twoFingers('landscape');
    // A computer's window, large and as small as browsers allow, used with a mouse.
    if (await evaluate('!!document.querySelector(".card-trigger")')) {
        await send('Emulation.setTouchEmulationEnabled', { enabled: false });
        for (const [name, width, height, listHeight] of [['desktop', 1280, 800, 400], ['desktop-narrow', 500, 800, 200], ['desktop-small', 600, 520, 150]]) {
            await send('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 1, mobile: false });
            await sleep(500);
            await cards(name, listHeight, async () => {
                if (await evaluate('(() => { const kinds = document.querySelector("#card-dialog .nfc-kinds"); return kinds.scrollWidth > kinds.clientWidth || kinds.lastElementChild.getBoundingClientRect().right > kinds.closest("dialog").getBoundingClientRect().right; })()')) {
                    problems.push(`${name}: some kinds are out of a mouse's reach`);
                }
            });
        }
        await send('Emulation.setTouchEmulationEnabled', { enabled: true });
        await send('Emulation.setDeviceMetricsOverride', landscape);
        await sleep(500);
    }
    // Browsers grant fullscreen only to the page in front.
    await send('Page.bringToFront');
    if (await click('.fullscreen-action')) {
        await sleep(1000);
        if (!(await evaluate('!!document.fullscreenElement'))) {
            problems.push('the browser refused fullscreen, so those layouts were not checked');
        }
        await check('landscape-full');
        await checkLevers('landscape-full');
        await slide('landscape-full');
        await panel('landscape-full');
        await sound('landscape-full');
        await help('landscape-full');
        await cards('landscape-full', 200);
        await send('Emulation.setDeviceMetricsOverride', portrait);
        await check('portrait-full');
        await checkLevers('portrait-full');
        await slide('portrait-full');
        await panel('portrait-full');
        await sound('portrait-full');
        await help('portrait-full');
        await cards('portrait-full', 280);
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
