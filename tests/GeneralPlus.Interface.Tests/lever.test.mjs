// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { SpringLever } from '../../src/GeneralPlus.Interface/wwwroot/js/lever.js';

test('lever clamps travel, holds contacts, crosses neutral and releases capture', () => {
    const calls = [];
    const properties = new Map();
    let captured = false;
    const element = {
        dataset: { travel: '35' },
        style: { setProperty: (k, v) => properties.set(k, v), removeProperty: k => properties.delete(k) },
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 120, height: 134 }),
        setPointerCapture() { captured = true; },
        hasPointerCapture() { return captured; },
        releasePointerCapture() { captured = false; },
        toggleAttribute() {}, removeAttribute() {}
    };
    const event = x => ({ target: { closest: () => element }, pointerId: 1,
        button: 0, clientX: x, clientY: 97, preventDefault() {} });
    const lever = new SpringLever((input, down) => calls.push([input, down]));
    lever.press(event(-500));
    assert.equal(properties.get('--lever-angle'), '35deg');
    lever.move(event(-500));
    assert.deepEqual(calls, [[4, true]]);
    assert.equal(element.dataset.side, 'left');
    lever.move(event(60));
    assert.equal(element.dataset.side, undefined);
    lever.move(event(500));
    assert.equal(properties.get('--lever-angle'), '-35deg');
    assert.equal(element.dataset.side, 'right');
    lever.releasePointer(event(500));
    assert.deepEqual(calls, [[4, true], [4, false], [5, true], [5, false]]);
    assert.equal(captured, false);
    assert.equal(properties.has('--lever-angle'), false);
    assert.equal(element.dataset.side, undefined);
});
