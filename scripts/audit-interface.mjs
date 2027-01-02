// SPDX-License-Identifier: GPL-2.0-or-later
// Takes a picture of every device profile's interface, and of opening a ROM and choosing a profile,
// in every layout from a running GeneralPlus.InterfacePreview, checks that the controls fit, and writes a page to look
// through them. Started by audit-interface.ps1.
// Usage: node audit-interface.mjs BROWSER URL OUTPUT WORKERS [PROFILE,...]
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { opening, openingStates } from './audit-opening.mjs';
import { openPage, sleep } from './browser-page.mjs';

const [browserPath, url, output, workers, only = ''] = process.argv.slice(2);
if (!browserPath || !url || !output || !workers) {
    console.error('Usage: node audit-interface.mjs BROWSER URL OUTPUT WORKERS [PROFILE,...]');
    process.exit(2);
}

// A phone's browser keeps part of the height for its bars; the app has the whole screen.
// "panels" also opens the menus and dialogs.
const views = [
    { id: 'app-portrait', label: 'Android app, upright', app: 'android', width: 390, height: 844, panels: true },
    { id: 'app-portrait-small', label: 'Android app, upright, small phone', app: 'android', width: 360, height: 600 },
    { id: 'app-landscape', label: 'Android app, sideways', app: 'android', width: 844, height: 390, panels: true },
    { id: 'app-landscape-short', label: 'Android app, sideways, short phone', app: 'android', width: 780, height: 360, panels: true },
    { id: 'web-portrait', label: 'Phone browser, upright', app: 'browser', width: 390, height: 700, panels: true },
    { id: 'web-portrait-small', label: 'Phone browser, upright, small phone', app: 'browser', width: 360, height: 560 },
    { id: 'web-landscape', label: 'Phone browser, sideways', app: 'browser', width: 844, height: 330 },
    { id: 'web-full-portrait', label: 'Phone browser, fullscreen, upright', app: 'browser', width: 390, height: 844, fullscreen: true },
    { id: 'web-full-landscape', label: 'Phone browser, fullscreen, sideways', app: 'browser', width: 844, height: 390, fullscreen: true },
    { id: 'desktop', label: 'Computer browser', app: 'browser', width: 1280, height: 800, mouse: true }
];
const menus = [
    { id: 'panel', label: 'accessories', open: '.accessory-slot, .barcode-menu > summary', shown: '.accessory-panel' },
    { id: 'cards', label: 'cards', open: '.card-trigger', shown: '#card-dialog' },
    { id: 'menu', label: 'memory card', open: 'details.card-menu:not(.sound-menu, .barcode-menu, :has(.accessory-slot)) > summary', shown: 'details.card-menu[open] .options-panel' },
    ...[
        { id: 'link', label: 'link', steps: [] },
        { id: 'link-who', label: 'link: invite or join', steps: ['?Somewhere else'] },
        { id: 'link-join', label: 'link: join', steps: ['?Somewhere else', 'Join a player'] },
        { id: 'link-invite', label: 'link: invite', steps: ['?Somewhere else', 'Invite a player'] },
        { id: 'link-reply', label: 'link: reply', steps: ['?Somewhere else', 'Join a player', { code: '#link-invite' }, 'Continue'] },
        { id: 'link-nearby', label: 'link: nearby', steps: ['Nearby', 'Invite a player'], app: 'android' },
        { id: 'link-linked', label: 'link: linked', steps: ['?Somewhere else', 'Invite a player', { code: '#link-reply' }, 'Connect'] }
    ].map(step => ({ ...step, open: '.link-trigger', shown: '#link-dialog' })),
    { id: 'help', label: 'help', open: '.help-trigger', shown: '#help-dialog' },
    { id: 'options', label: 'options', open: '.options-menu:not(.card-menu) > summary', shown: '.options-menu:not(.card-menu) > .options-panel', toolbar: true },
    { id: 'help-controller', label: 'help with a controller', open: '.help-trigger', shown: '#help-dialog', controller: true }
];

// Runs in the page: what is wrong with the controls as they are now.
const findProblems = `(() => {
    const name = element => element.getAttribute('aria-label') || element.textContent.trim() || element.className;
    const outside = element => {
        const r = element.getBoundingClientRect();
        return r.left < -0.5 || r.top < -0.5 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5;
    };
    // What a scrolling list holds is reached by scrolling, so the list itself counts.
    const reached = element => {
        for (let parent = element.parentElement; parent; parent = parent.parentElement) {
            if (/auto|scroll/.test(getComputedStyle(parent).overflowY) && parent.scrollHeight > parent.clientHeight) {
                return parent;
            }
        }
        return element;
    };
    const controls = [...document.querySelectorAll('.touch-controls :is(button, summary, [role=slider], [data-joystick], [data-finger-pad], [data-rotary])')]
        .filter(element => element.checkVisibility({ visibilityProperty: true, opacityProperty: true }));
    const problems = controls.length === 0 ? ['no touch controls are visible'] : [];
    for (const element of new Set(controls.map(reached))) {
        if (outside(element)) {
            problems.push('"' + name(element) + '" is off screen');
        }
    }
    controls.forEach((first, index) => controls.slice(index + 1).forEach(second => {
        const a = first.getBoundingClientRect(), b = second.getBoundingClientRect();
        if (!first.contains(second) && !second.contains(first) && !first.closest('.options-panel') && !second.closest('.options-panel')
            && Math.min(a.right, b.right) - Math.max(a.left, b.left) > 2 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 2) {
            problems.push('"' + name(first) + '" and "' + name(second) + '" overlap');
        }
    }));
    // Upright there is room below the game, so nothing may lie on it.
    const game = document.querySelector('#screen').getBoundingClientRect();
    if (innerHeight > innerWidth && controls.some(element => !element.closest('.options-panel') && element.getBoundingClientRect().top < game.bottom - 0.5)) {
        problems.push('the controls cover the game');
    }
    for (const caption of document.querySelectorAll('.touch-controls .button-caption')) {
        // A word on two lines: one that is wider than its button has room for.
        const text = caption.firstChild, range = document.createRange();
        for (const word of text?.data?.matchAll(/\\S+/g) ?? []) {
            range.setStart(text, word.index);
            range.setEnd(text, word.index + word[0].length);
            if (new Set([...range.getClientRects()].map(r => Math.round(r.top))).size > 1) {
                problems.push('"' + word[0] + '" is broken over two lines');
            }
        }
    }
    if (document.documentElement.scrollWidth > innerWidth) {
        problems.push('the page scrolls sideways');
    }
    return problems;
})()`;
const panelProblems = selector => `(() => {
    const panel = document.querySelector(${JSON.stringify(selector)});
    const r = panel.getBoundingClientRect();
    const problems = r.left < -0.5 || r.top < -0.5 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5 ? ['it does not fit the screen'] : [];
    if (panel.scrollWidth > panel.clientWidth + 1) {
        problems.push('it scrolls sideways');
    }
    const footer = panel.querySelector('.link-footer, .profile-dialog-footer')?.getBoundingClientRect();
    if (footer && footer.bottom > r.bottom + 1) {
        problems.push('its buttons are cut off');
    }
    if (['card-dialog', 'profile-dialog'].includes(panel.id) && panel.scrollHeight > panel.clientHeight + 1) {
        problems.push('the whole dialog scrolls');
    }
    const list = panel.querySelector('.profile-list')?.getBoundingClientRect();
    const devices = [...panel.querySelectorAll('.profile-option')].map(option => option.getBoundingClientRect());
    if (devices.length > 1 && devices.filter(device => device.top > list.top - 1 && device.bottom < list.bottom + 1).length < 2) {
        problems.push('its list has no room for two devices');
    }
    return problems;
})()`;
// Without touch controls: the buttons of the page itself.
const pageProblems = `(() => {
    const problems = [...document.querySelectorAll('.emulator :is(button, label.action)')]
        .filter(element => element.checkVisibility({ visibilityProperty: true, opacityProperty: true }))
        .filter(element => {
            const r = element.getBoundingClientRect();
            return r.left < -0.5 || r.top < -0.5 || r.right > innerWidth + 0.5 || r.bottom > innerHeight + 0.5;
        })
        .map(element => '"' + (element.getAttribute('aria-label') || element.textContent.trim()) + '" is off screen');
    if (document.documentElement.scrollWidth > innerWidth) {
        problems.push('the page scrolls sideways');
    }
    return problems;
})()`;

const all = [opening, ...await (await fetch(new URL('/profiles', url))).json()];
const wanted = only.split(',').filter(Boolean);
const unknown = wanted.filter(id => !all.some(profile => profile.id === id));
if (unknown.length > 0) {
    console.error(`Unknown profiles: ${unknown.join(', ')}`);
    process.exit(2);
}
const queue = all.filter(profile => wanted.length === 0 || wanted.includes(profile.id));
const manifestPath = join(output, 'audit.json');
const before = existsSync(manifestPath) ? JSON.parse(readFileSync(manifestPath, 'utf8')).shots : [];
const shots = before.filter(shot => !queue.some(profile => profile.id === shot.profile) && all.some(profile => profile.id === shot.profile));

// A picture that differs from the last audit's keeps that one beside it.
const keep = (path, bytes) => {
    const file = join(output, 'shots', path);
    const previous = join(output, 'previous', path);
    let changed = false;
    if (existsSync(file) && !readFileSync(file).equals(bytes)) {
        mkdirSync(dirname(previous), { recursive: true });
        copyFileSync(file, previous);
        changed = true;
    }
    mkdirSync(dirname(file), { recursive: true });
    writeFileSync(file, bytes);
    return changed;
};

// What looking at a page in a layout takes.
function viewer(page, profile) {
    const settle = async () => {
        await page.evaluate('new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))');
        await sleep(90);
        // A dialog gives the focus back to its button, now and then with a ring around it.
        await page.evaluate(`(document.querySelector('dialog[open]') || document.activeElement?.blur(),
            new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))))`);
    };
    const take = async (view, menu, problems) => {
        const { data } = await page.send('Page.captureScreenshot', { format: 'png' });
        const path = `${profile.id}/${view.id}${menu ? '-' + menu.id : ''}.png`;
        const changed = keep(path, Buffer.from(data, 'base64'));
        shots.push({ profile: profile.id, view: view.id, menu: menu?.id ?? null, path, problems, changed });
    };
    const resize = async view => {
        await page.send('Emulation.setDeviceMetricsOverride',
            { width: view.width, height: view.height, deviceScaleFactor: view.mouse ? 1 : 2, mobile: !view.mouse });
        await page.send('Emulation.setTouchEmulationEnabled', { enabled: !view.mouse });
    };
    const load = async (address, app, ready) => {
        const target = new URL(address, url);
        target.searchParams.set('app', app);
        await page.send('Page.navigate', { url: target.href });
        await page.waitFor(`(${ready}) && document.readyState === "complete"`, `${profile.id} to open`);
        // Nothing moves and no build is named, so that the same interface gives the same picture.
        await page.evaluate(`(() => {
            const style = document.createElement('style');
            style.textContent = '*,*::before,*::after{animation:none!important;transition:none!important;caret-color:transparent!important}.build-version{visibility:hidden!important}';
            document.head.append(style);
        })()`);
    };
    const setFullscreen = async view => {
        const full = await page.evaluate('!!document.fullscreenElement');
        if (full !== !!view.fullscreen) {
            if (full) {
                await page.evaluate('document.exitFullscreen()');
            } else {
                await page.send('Page.bringToFront');
                await page.send('Runtime.evaluate', { expression: 'document.querySelector(".fullscreen-action").click()', userGesture: true });
            }
            await page.waitFor(`document.querySelector('.emulator').classList.contains('fullscreen-layout') === ${!!view.fullscreen}`, 'fullscreen');
        }
    };
    return { settle, take, resize, load, setFullscreen };
}

const isPlaying = 'document.querySelector(".emulator")?.classList.contains("is-playing")';

async function auditOpening(page) {
    const { settle, take, resize, load, setFullscreen } = viewer(page, opening);
    for (const view of views) {
        await resize(view);
        for (const state of openingStates) {
            if (state.page) {
                await load(state.page, view.app, state.page === '/' ? '!!document.querySelector(".toolbar input[type=file]:enabled")' : isPlaying);
                await setFullscreen(view);
            }
            for (const step of state.steps) {
                await page.waitFor(step, `"${state.label}" in ${view.id}`);
            }
            await settle();
            await take(view, state, await page.evaluate(state.dialog ? panelProblems('#profile-dialog') : pageProblems));
        }
    }
}

async function audit(page, profile) {
    const { settle, take, resize, load, setFullscreen } = viewer(page, profile);
    // Presses a button of the open dialog, or enters a code. A question mark is for a button only the app has,
    // which also links phones that are near each other.
    const follow = async (step, { id }, app) => {
        const appOnly = step[0] === '?';
        if (appOnly && app !== 'android') {
            return;
        }
        const name = appOnly ? step.slice(1) : step;
        const done = step.code
            ? `(() => {
                const field = document.querySelector('dialog[open] ${step.code}');
                if (field) { field.value = 'code'; field.dispatchEvent(new Event('input', { bubbles: true })); }
                return !!field;
            })()`
            : `(() => {
                const button = [...document.querySelectorAll('dialog[open] button:enabled')].find(button =>
                    (button.querySelector('strong') ?? button).textContent.trim() === ${JSON.stringify(name)});
                button?.click();
                return !!button;
            })()`;
        await page.waitFor(done, `${id}'s "${step.code ?? name}"`);
        await sleep(120);
    };
    let app = null;
    for (const view of views) {
        await resize(view);
        if (view.app !== app) {
            app = view.app;
            await load(`/?profile=${profile.id}`, app, isPlaying);
        }
        await setFullscreen(view);
        await settle();
        await take(view, null, await page.evaluate(findProblems));
        if (!view.panels) {
            continue;
        }
        for (const menu of menus.filter(menu => !menu.app || menu.app === view.app)) {
            if (menu.controller) {
                await page.evaluate(`(() => {
                    const buttons = Array.from({ length: 17 }, () => ({ pressed: false }));
                    navigator.getGamepads = () => [{ connected: true, mapping: 'standard', axes: [0, 0, 0, 0], buttons }];
                    dispatchEvent(new Event('gamepadconnected'));
                })()`);
                await sleep(120);
                // The next view starts without it.
                app = null;
            }
            const folded = menu.toolbar && view.app === 'android';
            const open = await page.evaluate(`(() => {
                const trigger = [...document.querySelectorAll(${JSON.stringify(menu.open)})].at(0);
                if (${!!folded}) {
                    document.querySelector('[aria-controls=emulator-toolbar]').click();
                }
                trigger?.click();
                return !!trigger;
            })()`);
            if (!open) {
                continue;
            }
            // The interface ignores a dialog's button until it has noticed that the last one closed.
            await page.waitFor(`(() => {
                const shown = document.querySelector(${JSON.stringify(menu.shown)})?.checkVisibility();
                if (!shown && ${menu.shown.startsWith('#')}) {
                    document.querySelector(${JSON.stringify(menu.open)}).click();
                }
                return shown;
            })()`, `${profile.id}'s ${menu.label}`);
            for (const step of menu.steps ?? []) {
                await follow(step, profile, view.app);
            }
            await settle();
            await take(view, menu, await page.evaluate(panelProblems(menu.shown)));
            await page.evaluate(`(() => {
                document.querySelector('dialog[open] [data-end-link]')?.click();
                document.querySelectorAll('dialog[open]').forEach(dialog => dialog.close('cancel'));
                document.querySelectorAll('details[open]').forEach(details => details.open = false);
                document.querySelector('.fullscreen-toolbar-visible [aria-controls=emulator-toolbar]')?.click();
            })()`);
            await page.waitFor('!document.querySelector("dialog[open], details[open], .fullscreen-toolbar-visible")', 'the menu to close');
        }
    }
}

const failures = [];
const started = Date.now();
await Promise.all(Array.from({ length: Math.min(Number(workers), queue.length) }, async () => {
    const page = await openPage(browserPath);
    try {
        for (let profile = queue.shift(); profile; profile = queue.shift()) {
            try {
                await (profile === opening ? auditOpening(page) : audit(page, profile));
            } catch (error) {
                failures.push(`${profile.id}: ${error.message}`);
                // A page left halfway would spoil the next device's pictures.
                await page.send('Page.navigate', { url: 'about:blank' });
            }
        }
    } finally {
        page.close();
    }
}));

shots.sort((a, b) => a.path.localeCompare(b.path));
const result = { taken: new Date().toISOString(), url, profiles: all, views, shots,
    menus: [...openingStates.map(({ id, label }) => ({ id, label, group: opening.id })), ...menus.map(({ id, label }) => ({ id, label }))] };
writeFileSync(manifestPath, JSON.stringify(result, null, 1));
const template = readFileSync(join(dirname(fileURLToPath(import.meta.url)), 'audit-interface.html'), 'utf8');
writeFileSync(join(output, 'index.html'), template.replace('/*AUDIT*/null', () => JSON.stringify(result).replaceAll('<', '\\u003c')));

const bad = shots.filter(shot => shot.problems.length > 0);
for (const shot of bad) {
    console.log(`${shot.path}: ${shot.problems.join('; ')}`);
}
for (const failure of failures) {
    console.error(`FAILED ${failure}`);
}
console.log(`${shots.length} pictures, ${bad.length} with problems, ${shots.filter(shot => shot.changed).length} changed, ${Math.round((Date.now() - started) / 1000)} s`);
process.exit(failures.length > 0 ? 1 : 0);
