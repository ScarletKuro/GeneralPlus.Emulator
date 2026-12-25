// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { moveChoice } from '../../src/GeneralPlus.Interface/wwwroot/js/choices.js';

// Seven choices in rows of three: the last row holds one.
function panel({ focusOnly = false } = {}) {
    const calls = [];
    const group = { querySelectorAll: () => choices, hasAttribute: name => focusOnly && name === 'data-focus-only' };
    const choices = Array.from({ length: 7 }, (_, index) => ({
        getBoundingClientRect: () => ({ left: index % 3 * 100, width: 90, top: Math.floor(index / 3) * 50, bottom: Math.floor(index / 3) * 50 + 40 }),
        focus: () => calls.push(`focus ${index}`),
        click: () => calls.push(`click ${index}`),
        closest: selector => selector === '[role=radio]' ? choices[index] : selector === '[role=radiogroup]' ? group : {}
    }));
    const press = (index, code, down = true) => moveChoice({ code, target: choices[index], preventDefault() {} }, down);
    return { calls, press };
}

test('the arrows, Home and End move as the choices are laid out', () => {
    for (const [from, code, to] of [[0, 'ArrowRight', 1], [4, 'ArrowLeft', 3], [1, 'ArrowDown', 4], [4, 'ArrowUp', 1],
        [5, 'ArrowDown', 6], [2, 'Home', 0], [2, 'End', 6]]) {
        const { calls, press } = panel();
        assert.equal(press(from, code), true);
        assert.deepEqual(calls, [`focus ${to}`, `click ${to}`], `${code} from ${from}`);
    }
});

test('at the edge nothing moves but the key stays with the panel', () => {
    const { calls, press } = panel();
    for (const [from, code] of [[0, 'ArrowLeft'], [6, 'ArrowRight'], [0, 'ArrowUp'], [6, 'ArrowDown']]) {
        assert.equal(press(from, code), true);
    }
    assert.deepEqual(calls, []);
});

test('choices that act at once are only focused', () => {
    const { calls, press } = panel({ focusOnly: true });
    press(0, 'ArrowRight');
    assert.deepEqual(calls, ['focus 1']);
});

test('other keys, released keys, and movement keys outside a panel, are for the game', () => {
    const { press } = panel();
    assert.equal(press(0, 'KeyZ'), false);
    assert.equal(press(0, 'ArrowRight', false), false);
    assert.equal(moveChoice({ code: 'ArrowRight', target: { closest: () => null } }, true), false);
});
