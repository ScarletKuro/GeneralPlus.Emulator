// SPDX-License-Identifier: GPL-2.0-or-later
// The interface's page behaviour, shared by every host: keyboard and touch
// input for the game, the touch joystick, menus, fullscreen and settings.
// Input goes to .NET (EmulatorApp's InterfaceCallbacks) through a
// DotNetObjectReference, which works in the browser and in hybrid apps alike.
// A user gesture dispatches 'generalplus-gesture' on the document, for hosts
// that may only start audio then.
import { TouchJoystick } from './joystick.js';
import { PressButtons } from './press-button.js';
import { ButtonSlide } from './button-slide.js';
import { RotaryWheel } from './rotary.js';
import { AccessorySlider } from './slider.js';
import { SpringLever } from './lever.js';
import { Straw } from './straw.js';
import { FingerPad } from './fingerpad.js';
import { TiltBar } from './tilt.js';
import { SwingPad } from './swing.js';
import { TouchScreen } from './touchscreen.js';
import { ControllerReader } from './controller.js';
import { moveChoice } from './choices.js';

let callbacks = null;
let joystick = null;
let rotary = null;
let slider = null;
let lever = null;
let straw = null;
let fingerPad = null;
let tiltBar = null;
let swingPad = null;
let touchScreen = null;
// Key codes the open game uses; Space and M always pause and mute.
let gameKeys = new Set();
// Reports where the game screen is, for hosts with their own surface.
let reportScreen = () => {};
const heldKeys = new Set();
const heldPointers = new Map();
const heldButtonKeys = new Map();
const pressButtons = new PressButtons();
const buttonSlide = new ButtonSlide((button, down) => {
    sendInput(Number(button.dataset.input), down);
    updatePressed(button);
});

export function start(dotnet) {
    callbacks = dotnet;
    touchScreen = new TouchScreen(region => invoke('Touch', region));
    joystick = new TouchJoystick((input, down) => sendInput(input, down), gesture);
    rotary = new RotaryWheel(detents => invoke('Handle', detents));
    slider = new AccessorySlider((depth, settled) => invoke('Slide', depth, settled));
    lever = new SpringLever((input, down) => sendInput(input, down));
    straw = new Straw((input, down) => sendInput(input, down));
    fingerPad = new FingerPad((input, down) => sendInput(input, down));
    tiltBar = new TiltBar(percent => invoke('Tilt', percent), () => invoke('Shake'));
    swingPad = new SwingPad(side => invoke('Swing', side), () => invoke('Shake'));
    const controllers = new ControllerReader((...held) => invoke('Controller', ...held),
        connected => invoke('ControllerConnected', connected));
    window.addEventListener('gamepadconnected', () => controllers.connect());
    controllers.connect();
    window.addEventListener('keydown', event => onKey(event, true));
    window.addEventListener('keyup', event => onKey(event, false));
    document.addEventListener('pointerdown', onPointerDown);
    window.addEventListener('click', event => pressButtons.click(event), true);
    document.addEventListener('pointermove', event => {
        touchScreen.move(event);
        joystick.move(event);
        rotary.move(event);
        slider.move(event);
        lever.move(event);
        straw.move(event);
        fingerPad.move(event);
        tiltBar.move(event);
        swingPad.move(event);
        buttonSlide.move(event);
    });
    document.addEventListener('pointerup', releasePointer);
    document.addEventListener('pointercancel', releasePointer);
    document.addEventListener('lostpointercapture', releasePointer);
    window.addEventListener('blur', releaseHeldInputs);
    window.addEventListener('resize', releaseHeldInputs);
    // Keep an opened options panel within the viewport when the fullscreen
    // toolbar wraps into another row or sits below the corner buttons.
    const toolbar = document.querySelector('.toolbar');
    const updateToolbarBottom = () => {
        fitToolbar();
        toolbar.style.setProperty('--toolbar-bottom', `${toolbar.getBoundingClientRect().bottom}px`);
    };
    new ResizeObserver(updateToolbarBottom).observe(toolbar);
    window.addEventListener('resize', updateToolbarBottom);
    document.addEventListener('fullscreenchange', () => {
        releaseHeldInputs();
        invoke('FullscreenChanged', !!document.fullscreenElement);
    });
    document.addEventListener('click', event => {
        if (event.target.matches('input[type=file]')) {
            // A browser does not report the choice of the file an input already holds.
            event.target.value = '';
        }
    });
    document.addEventListener('change', event => {
        if (event.target.id === 'show-controls' || event.target.matches('input[type=file]')) {
            releaseHeldInputs();
        }
    }, { capture: true });
    document.addEventListener('click', event => {
        // The path as it was when clicked: the button may have replaced itself since.
        const path = event.composedPath();
        for (const menu of document.querySelectorAll('.options-menu[open]')) {
            const closeButton = event.target.closest('[data-close-menu]');
            if (!path.includes(menu) || closeButton
                || (!menu.hasAttribute('data-keep-open') && event.target.closest('button:not([data-keep-menu]), .file-action'))) {
                menu.open = false;
                if (closeButton && menu.contains(closeButton)) menu.querySelector('summary')?.focus();
            }
        }
    });
    // Hosts with their own game surface put it where the screen element is.
    const screen = document.getElementById('screen');
    reportScreen = () => {
        const r = screen.getBoundingClientRect();
        invoke('ScreenMoved', r.x, r.y, r.width, r.height, window.devicePixelRatio || 1);
    };
    // The screen moves without resizing when the rest of the layout changes.
    const observer = new ResizeObserver(() => reportScreen());
    observer.observe(screen);
    observer.observe(document.body);
    window.addEventListener('resize', reportScreen);
    window.addEventListener('scroll', reportScreen, { passive: true });
    reportScreen();
    document.addEventListener('visibilitychange', () => {
        if (document.visibilityState === 'hidden') {
            releaseHeldInputs();
        }
    });
}

// The open game's key codes, which the page then keeps from scrolling or activating buttons.
export function setGameKeys(codes) {
    releaseHeldInputs();
    gameKeys = new Set(codes);
    // A game opening shows its controls, which moves the screen.
    // Its name may need the room of the ROM button's label.
    requestAnimationFrame(() => {
        fitToolbar();
        reportScreen();
    });
}

// Shows the ROM button as an icon where that gives a cut-off device name more room.
function fitToolbar() {
    const toolbar = document.querySelector('.toolbar');
    toolbar.classList.remove('compact');
    const name = toolbar.querySelector('.profile-trigger > span');
    if (!name || name.scrollWidth <= name.clientWidth) return;
    const width = name.clientWidth;
    toolbar.classList.add('compact');
    if (name.clientWidth <= width) toolbar.classList.remove('compact');
}

export function setJoystickRepeat(enabled) {
    joystick?.setRepeatEnabled(enabled);
}

// Native modal semantics provide focus containment, an inert game and Escape
// cancellation in the browser and Android WebView, including fullscreen.
export function confirmColdBoot() {
    return showDialog('cold-boot-dialog', '.options-menu:not(.card-menu) > summary')
        .then(result => result === 'restart');
}

export function scrollToStart(selector) {
    document.querySelector(selector)?.scrollTo({ top: 0 });
}

export function closeDialog(id) {
    document.getElementById(id)?.close('apply');
}

export function showDialog(id, returnFocus, selection) {
    releaseHeldInputs();
    document.querySelectorAll('.options-menu[open]').forEach(menu => menu.open = false);
    const dialog = document.getElementById(id);
    dialog.returnValue = 'cancel';
    // The opening event's render batch may follow this interop call. Use its
    // selection now so focus starts on the current profile on every opening.
    if (selection !== undefined) {
        dialog.querySelectorAll('input[type=radio]').forEach(input => input.checked = input.value === selection);
    }
    const preventBusyCancel = event => {
        if (dialog.getAttribute('aria-busy') === 'true') event.preventDefault();
    };
    const containFocus = event => {
        if (event.key !== 'Tab') return;
        const focusable = [...dialog.querySelectorAll('button, input')]
            .filter(element => !element.matches(':disabled')
                && (element.type !== 'radio' || element.checked));
        if (focusable.length === 0) {
            event.preventDefault();
            return;
        }
        const first = focusable[0];
        const last = focusable[focusable.length - 1];
        if (event.shiftKey && document.activeElement === first) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    };
    return new Promise(resolve => {
        dialog.addEventListener('keydown', containFocus);
        dialog.addEventListener('cancel', preventBusyCancel);
        dialog.addEventListener('close', () => {
            dialog.removeEventListener('keydown', containFocus);
            dialog.removeEventListener('cancel', preventBusyCancel);
            document.querySelector(returnFocus)?.focus();
            resolve(dialog.returnValue);
        }, { once: true });
        dialog.showModal();
        // The current selection can be well down a long profile list.
        const selected = dialog.querySelector('input:checked');
        selected?.focus({ preventScroll: true });
        selected?.scrollIntoView({ block: 'nearest' });
        dialog.querySelector('[autofocus]')?.focus();
    });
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
        // Preferences still apply for this visit when storage is blocked.
    }
}

function invoke(method, ...args) {
    callbacks?.invokeMethodAsync(method, ...args).catch(error => console.error(`${method} failed:`, error));
}

function sendInput(input, down) {
    invoke('Input', input, down);
}

export async function copyText(text) {
    try {
        await navigator.clipboard.writeText(text);
        return true;
    } catch {
        // Not allowed here, or not a secure page: the way that needs a selection.
        const area = document.createElement('textarea');
        area.value = text;
        document.body.append(area);
        area.select();
        const copied = document.execCommand('copy');
        area.remove();
        return copied;
    }
}

export function canShareText() {
    return typeof navigator.share === 'function';
}

export async function shareText(text) {
    try {
        await navigator.share({ text });
        return true;
    } catch (error) {
        // The player closed the list of apps.
        return error.name === 'AbortError';
    }
}

export function canPasteText() {
    return typeof navigator.clipboard?.readText === 'function';
}

export async function pasteText() {
    try {
        return await navigator.clipboard.readText();
    } catch {
        return null;
    }
}

function gesture() {
    document.dispatchEvent(new Event('generalplus-gesture'));
}

function handlesKey(code) {
    return code === 'Space' || code === 'KeyM' || gameKeys.has(code);
}

function onKey(event, down) {
    if (event.code === 'F1') {
        // Instead of the browser's own help; the same key closes the dialog.
        event.preventDefault();
        const help = document.getElementById('help-dialog');
        if (down && !event.repeat && help.open) {
            help.close();
        } else if (down && !event.repeat && !document.querySelector('dialog[open]')) {
            invoke('Help');
        }
        return;
    }
    // Typing a name is not playing.
    if (down && event.code !== 'Escape' && event.target.matches?.('input[type=search]')) {
        if (event.key === 'Enter') {
            // The results are already shown: put the phone's keyboard away, and press no button of the dialog.
            event.preventDefault();
            event.target.blur();
        }
        return;
    }
    // The arrows move a slider in use. Train handles keep the game keys after a drag.
    if (down && event.target.matches?.('input[type=range]:not(.lever-track input)') && /^(Arrow|Page|Home$|End$)/.test(event.code)) {
        return;
    }
    if (moveChoice(event, down)) {
        return;
    }
    // Let modal buttons, Tab and Escape use their native keyboard behaviour.
    if (document.querySelector('dialog[open]')) {
        return;
    }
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
        sendInput(Number(button.dataset.input), false);
        updatePressed(button);
        event.preventDefault();
        return;
    }
    const gameButton = event.target.closest('button[data-input]');
    if (gameButton && buttonKey) {
        if (down && !event.repeat) {
            heldButtonKeys.set(event.code, gameButton);
            sendInput(Number(gameButton.dataset.input), true);
            updatePressed(gameButton);
            gesture();
        }
        event.preventDefault();
        return;
    }
    // A held game key must still release after focus moves into a form field.
    if (!down && heldKeys.delete(event.code)) {
        invoke('Key', event.code, false, false);
        updateKeyPressed(event.code);
        event.preventDefault();
        return;
    }
    // The file picker keeps focus after a ROM is chosen; only text fields take keys.
    const typing = event.target.closest('select, textarea, input:not([type=file], .lever-track input), [contenteditable=true]');
    const activating = buttonKey && event.target.closest('button, summary, input[type=file]');
    if (typing || activating || event.ctrlKey || event.metaKey || event.altKey) {
        return;
    }
    // Hosts may only start audio after a user gesture.
    gesture();
    if (event.code === 'Space' && down && !event.repeat) {
        joystick.release();
        rotary.release();
        slider.release();
        lever.release();
        straw.release();
        fingerPad.release();
        tiltBar.release();
        swingPad.release();
    }
    if (handlesKey(event.code)) {
        // Turning the device over takes the finger out of it, as the on-screen button does.
        if (event.code === 'KeyF' && down && !event.repeat && document.querySelector('.flip-toggle')) {
            releaseHeldInputs();
        }
        invoke('Key', event.code, down, event.repeat);
        if (down) {
            heldKeys.add(event.code);
        }
        updateKeyPressed(event.code);
        event.preventDefault();
    }
}

function onPointerDown(event) {
    // Opening a game, pausing and the game buttons all start from a press.
    gesture();
    // Turning the device over takes the finger out of it, too.
    if (event.target.closest('.toolbar, .fullscreen-actions, .flip-toggle')) {
        releaseHeldInputs();
    }
    if (touchScreen.press(event) || lever.press(event) || straw.press(event) || rotary.press(event) || slider.press(event) || fingerPad.press(event)
        || tiltBar.press(event)
        || swingPad.press(event)
        || joystick.press(event)) {
        return;
    }
    const button = event.target.closest('button:is([data-input], [data-press])');
    if (!button || event.button !== 0 || heldPointers.has(event.pointerId)) {
        return;
    }
    event.preventDefault();
    button.setPointerCapture(event.pointerId);
    heldPointers.set(event.pointerId, button);
    if (button.dataset.input === undefined) {
        pressButtons.press(button);
    } else {
        sendInput(Number(button.dataset.input), true);
        buttonSlide.press(button, event);
    }
    updatePressed(button);
    gesture();
}

function releasePointer(event) {
    touchScreen.releasePointer(event);
    rotary.releasePointer(event);
    slider.releasePointer(event);
    lever.releasePointer(event);
    straw.releasePointer(event);
    lever.updateKeys(heldKeys);
    straw.updateKeys(heldKeys);
    fingerPad.releasePointer(event);
    fingerPad.updateKeys(heldKeys);
    tiltBar.releasePointer(event);
    swingPad.releasePointer(event);
    tiltBar.updateKeys(heldKeys);
    swingPad.updateKeys(heldKeys);
    joystick.releasePointer(event);
    joystick.updateKeys(heldKeys);
    const button = heldPointers.get(event.pointerId);
    if (!button) {
        return;
    }
    heldPointers.delete(event.pointerId);
    buttonSlide.releasePointer(event);
    releaseInput(button);
    updatePressed(button);
}

function releaseInput(button) {
    if (button.dataset.input !== undefined) {
        sendInput(Number(button.dataset.input), false);
    }
}

function updateKeyPressed(code) {
    lever.updateKeys(heldKeys);
    straw.updateKeys(heldKeys);
    fingerPad.updateKeys(heldKeys);
    tiltBar.updateKeys(heldKeys);
    swingPad.updateKeys(heldKeys);
    joystick.updateKeys(heldKeys);
    for (const button of document.querySelectorAll('button[data-key]')) {
        if (button.dataset.key === code) {
            updatePressed(button);
        }
    }
}

function updatePressed(button) {
    const pressed = heldKeys.has(button.dataset.key)
        || [...heldPointers.values()].includes(button) || buttonSlide.holds(button) || [...heldButtonKeys.values()].includes(button);
    button.toggleAttribute('data-pressed', pressed);
    if (button.classList.contains('rotary-button')) {
        const [left, right] = [...document.querySelectorAll('.rotary-button')].map(turn => Number(turn.hasAttribute('data-pressed')));
        rotary.hold(right - left);
    }
}

function releaseHeldInputs() {
    touchScreen?.release();
    lever?.release();
    straw?.release();
    fingerPad?.release();
    tiltBar?.release();
    swingPad?.release();
    rotary?.release();
    slider?.release();
    joystick?.release();
    for (const code of heldKeys) {
        invoke('Key', code, false, false);
    }
    heldKeys.clear();
    lever?.updateKeys(heldKeys);
    straw?.updateKeys(heldKeys);
    fingerPad?.updateKeys(heldKeys);
    tiltBar?.updateKeys(heldKeys);
    swingPad?.updateKeys(heldKeys);
    joystick?.updateKeys(heldKeys);
    buttonSlide.release();
    const pointers = [...heldPointers];
    heldPointers.clear();
    for (const [pointerId, button] of pointers) {
        releaseInput(button);
        if (button.hasPointerCapture(pointerId)) {
            button.releasePointerCapture(pointerId);
        }
    }
    for (const button of heldButtonKeys.values()) {
        sendInput(Number(button.dataset.input), false);
    }
    heldButtonKeys.clear();
    document.querySelectorAll('button[data-pressed]').forEach(button => button.removeAttribute('data-pressed'));
}
