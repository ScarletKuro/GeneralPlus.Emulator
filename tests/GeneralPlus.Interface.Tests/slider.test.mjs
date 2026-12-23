// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { AccessorySlider } from '../../src/GeneralPlus.Interface/wwwroot/js/slider.js';

function gesture(depth, empty = false, data = { slider: '20', axis: 'y', travel: '0.52' }) {
    const calls = [];
    const captured = new Set();
    const style = new Map([['--depth', String(depth)]]);
    const element = {
        dataset: data,
        style: { setProperty: (name, value) => style.set(name, value), getPropertyValue: name => style.get(name) },
        getBoundingClientRect: () => ({ width: 200, height: 150 }),
        hasAttribute: name => empty && name === 'data-empty',
        setPointerCapture: id => captured.add(id),
        hasPointerCapture: id => captured.has(id),
        releasePointerCapture: id => captured.delete(id),
        toggleAttribute() {}, removeAttribute() {}
    };
    const stick = new AccessorySlider((step, settled) => calls.push([step, settled]));
    const event = (y, pointerId = 1, x = 0) => ({ target: { closest: () => element }, pointerId, button: 0, clientX: x, clientY: y, preventDefault() {} });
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

test('a sword goes in to the left, whatever the finger does up and down', () => {
    const { stick, calls, event } = gesture(0, false, { slider: '36', axis: 'x', travel: '-0.5' });
    stick.press(event(0, 1, 300));
    stick.move(event(80, 1, 250));
    stick.move(event(-80, 1, 275));
    stick.releasePointer(event(0, 1, 275));
    assert.deepEqual(calls, [[18, false], [9, false], [9, true]]);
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
