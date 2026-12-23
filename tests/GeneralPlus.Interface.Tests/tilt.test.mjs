// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { TiltBar } from '../../src/GeneralPlus.Interface/wwwroot/js/tilt.js';

test('the device leans as far as it is dragged and straightens when let go', () => {
    const calls = [];
    const properties = new Map();
    const element = {
        style: { setProperty: (name, value) => properties.set(name, value) },
        getBoundingClientRect: () => ({ left: 0, width: 100 }),
        setPointerCapture() {}, hasPointerCapture: () => false, toggleAttribute() {}, removeAttribute() {}
    };
    const at = (x, pointerId = 1) => ({ target: { closest: () => element }, pointerId, button: 0, clientX: x, preventDefault() {} });
    const bar = new TiltBar(percent => calls.push(percent));

    bar.press(at(70));
    assert.deepEqual(calls, []);
    bar.move(at(84));
    bar.move(at(500));
    bar.move(at(501));
    bar.move(at(0, 2));
    assert.equal(properties.get('--tilt'), '1.00');
    bar.move(at(56));
    bar.releasePointer(at(56));
    assert.deepEqual(calls, [50, 100, -50, 0]);
    assert.equal(properties.get('--tilt'), '0.00');
});
