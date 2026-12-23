// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { Straw } from '../../src/GeneralPlus.Interface/wwwroot/js/straw.js';

function drag() {
    const calls = [];
    const properties = new Map();
    const attributes = new Set();
    const element = {
        style: { setProperty: (k, v) => properties.set(k, v) },
        getBoundingClientRect: () => ({ width: 120 }),
        setPointerCapture() {}, hasPointerCapture: () => true, releasePointerCapture() {},
        toggleAttribute: (name, on) => on ? attributes.add(name) : attributes.delete(name),
        removeAttribute: name => attributes.delete(name)
    };
    const event = (x, y) => ({ target: { closest: () => element }, pointerId: 1, button: 0,
        clientX: 200 + x, clientY: 100 + y, preventDefault() {} });
    const straw = new Straw((input, down) => calls.push([input, down]));
    straw.press(event(0, 0));
    return { calls, properties, attributes, event, straw };
}

test('straw stirs to both sides from wherever it was taken, and stands up again', () => {
    const { calls, properties, attributes, event, straw } = drag();
    straw.move(event(-30, 0));
    // A small way back is not a new stir.
    straw.move(event(-10, 0));
    assert.ok(attributes.has('data-stirring'));
    straw.move(event(60, 0));
    assert.equal(properties.get('--straw-angle'), '24deg');
    straw.releasePointer(event(60, 0));
    assert.deepEqual(calls, [[4, true], [4, false], [5, true], [5, false]]);
    assert.equal(properties.get('--straw-angle'), '0deg');
    assert.equal(attributes.size, 0);
});

test('straw is pushed straight down, not by stirring in an arc, and can be stirred while it is down', () => {
    const { calls, event, straw } = drag();
    straw.move(event(40, 30));
    assert.deepEqual(calls, [[5, true]]);
    straw.move(event(0, 30));
    straw.move(event(-40, 30));
    straw.releasePointer(event(-40, 30));
    assert.deepEqual(calls, [[5, true], [5, false], [7, true], [4, true], [4, false], [7, false]]);
});
