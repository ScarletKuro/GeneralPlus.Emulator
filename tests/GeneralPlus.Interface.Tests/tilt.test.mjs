// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { TiltBar } from '../../src/GeneralPlus.Interface/wwwroot/js/tilt.js';

test('the device leans as far as it is dragged and straightens when let go', () => {
    const calls = [];
    const properties = new Map();
    const element = {
        dataset: {},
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

test('a steering wheel is pulled once each time it goes down, but not while it is steered far', () => {
    let pulls = 0;
    const element = {
        dataset: { pull: '' }, style: { setProperty() {} }, getBoundingClientRect: () => ({ left: 0, width: 100 }),
        setPointerCapture() {}, hasPointerCapture: () => false, toggleAttribute() {}, removeAttribute() {}
    };
    const at = (x, y) => ({ target: { closest: () => element }, pointerId: 1, button: 0, clientX: x, clientY: y, preventDefault() {} });
    const wheel = new TiltBar(() => {}, () => pulls++);

    wheel.press(at(50, 50));
    wheel.move(at(95, 85));
    assert.equal(pulls, 0);
    wheel.move(at(55, 80));
    wheel.move(at(55, 95));
    wheel.move(at(55, 70));
    wheel.move(at(55, 95));
    assert.equal(pulls, 1);
    wheel.move(at(55, 55));
    wheel.move(at(55, 80));
    assert.equal(pulls, 2);
    wheel.releasePointer(at(55, 80));
});

test('the pull key shows a steering wheel pulled down while it is held', t => {
    const properties = new Map();
    const attributes = new Map();
    const element = {
        dataset: { pull: '', leftKey: 'ArrowLeft', rightKey: 'ArrowRight', pullKey: 'ArrowDown' },
        style: { setProperty: (name, value) => properties.set(name, value) },
        toggleAttribute: (name, on) => attributes.set(name, on)
    };
    globalThis.document = { querySelectorAll: () => [element] };
    t.after(() => delete globalThis.document);
    const wheel = new TiltBar(() => {});

    wheel.updateKeys(new Set(['ArrowLeft', 'ArrowDown']));
    assert.deepEqual([properties.get('--tilt'), properties.get('--pull'), attributes.get('data-pulled')], ['-1.00', '1', true]);
    wheel.updateKeys(new Set());
    assert.deepEqual([properties.get('--tilt'), properties.get('--pull'), attributes.get('data-pulled')], ['0.00', '0', false]);
});
