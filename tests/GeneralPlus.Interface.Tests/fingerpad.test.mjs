// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { FingerPad } from '../../src/GeneralPlus.Interface/wwwroot/js/fingerpad.js';

// A pad of 132 pixels; points are from its middle.
function create(t) {
    t.mock.timers.enable({ apis: ['setTimeout'] });
    const calls = [];
    const element = {
        dataset: {},
        style: { setProperty() {} },
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 132, height: 132 }),
        setPointerCapture() {}, hasPointerCapture: () => false, toggleAttribute() {}, removeAttribute() {}
    };
    const at = (x, y, pointerId = 1) => ({ target: { closest: () => element }, pointerId, button: 0,
        clientX: x + 66, clientY: y + 66, preventDefault() {} });
    const pad = new FingerPad((input, down) => calls.push(down ? input : -input));
    const taken = () => calls.splice(0);
    return { pad, at, taken, element, tick: ms => t.mock.timers.tick(ms) };
}

test('a tap in the middle puts the finger in, presses flat and takes it out later', t => {
    const { pad, at, taken, tick } = create(t);
    pad.press(at(4, -6));
    assert.deepEqual(taken(), [3, 4, 5, 6, 7]);
    pad.releasePointer(at(4, -6));
    assert.deepEqual(taken(), [-4, -5, -6, -7]);
    tick(400);
    pad.press(at(0, 0));
    assert.deepEqual(taken(), [4, 5, 6, 7]);
    pad.releasePointer(at(0, 0));
    taken();
    tick(500);
    assert.deepEqual(taken(), [-3]);
});

test('touching near a side presses only that side', t => {
    const { pad, at, taken } = create(t);
    pad.press(at(-55, 5));
    assert.deepEqual(taken(), [3, 4]);
});

test('short strokes anywhere lean the way the finger moves', t => {
    const { pad, at, taken, element } = create(t);
    pad.press(at(0, 40));
    assert.deepEqual(taken(), [3, 7]);
    pad.move(at(1, 26));
    assert.deepEqual(taken(), [6, -7]);
    assert.equal(element.dataset.sides, 'up');
    pad.move(at(0, 30));
    assert.deepEqual(taken(), []);
    pad.move(at(0, 40));
    assert.deepEqual(taken(), [-6, 7]);
    pad.move(at(14, 54));
    assert.deepEqual(taken(), [5]);
});

test('another finger is ignored and releasing everything takes the finger out at once', t => {
    const { pad, at, taken, tick } = create(t);
    pad.press(at(0, 0));
    taken();
    pad.press(at(-60, 0, 2));
    pad.move(at(60, 0, 2));
    pad.releasePointer(at(60, 0, 2));
    assert.deepEqual(taken(), []);
    pad.release();
    assert.deepEqual(taken(), [-4, -5, -6, -7, -3]);
    tick(1000);
    assert.deepEqual(taken(), []);
});
