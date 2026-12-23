// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { StickSlider } from '../../src/GeneralPlus.Interface/wwwroot/js/stick.js';

function gesture(depth, empty = false) {
    const calls = [];
    const captured = new Set();
    const style = new Map([['--depth', String(depth)]]);
    const element = {
        dataset: { stick: '20' },
        style: { setProperty: (name, value) => style.set(name, value), getPropertyValue: name => style.get(name) },
        getBoundingClientRect: () => ({ height: 150 }),
        hasAttribute: name => empty && name === 'data-empty',
        setPointerCapture: id => captured.add(id),
        hasPointerCapture: id => captured.has(id),
        releasePointerCapture: id => captured.delete(id),
        toggleAttribute() {}, removeAttribute() {}
    };
    const stick = new StickSlider((step, settled) => calls.push([step, settled]));
    const event = (y, pointerId = 1) => ({ target: { closest: () => element }, pointerId, button: 0, clientY: y, preventDefault() {} });
    return { stick, calls, event, captured, style };
}

test('the stick follows the hand from where it was, in whole steps, and stays where it is let go', () => {
    const { stick, calls, event, captured, style } = gesture(10);
    stick.press(event(500));
    stick.move(event(501));
    assert.deepEqual(calls, []);
    stick.move(event(500 + 3.2 * 3.9));
    assert.ok(Math.abs(style.get('--depth') - 13.2) < 1e-9);
    stick.releasePointer(event(0));
    assert.deepEqual(calls, [[13, false], [13, true]]);
    assert.equal(style.get('--depth'), 13);
    assert.equal(captured.size, 0);
});

test('the stick stops at both ends of its travel', () => {
    const { stick, calls, event } = gesture(10);
    stick.press(event(500));
    stick.move(event(900));
    stick.move(event(100));
    stick.release();
    assert.deepEqual(calls, [[20, false], [0, false], [0, true]]);
});

test('an empty slot and a second finger do not move anything', () => {
    const empty = gesture(0, true);
    assert.equal(empty.stick.press(empty.event(0)), true);
    empty.stick.move(empty.event(100));
    empty.stick.release();
    assert.deepEqual(empty.calls, []);

    const held = gesture(0);
    held.stick.press(held.event(0));
    held.stick.press(held.event(0, 2));
    held.stick.move(held.event(78, 2));
    held.stick.releasePointer(held.event(78, 2));
    assert.deepEqual(held.calls, []);
});
