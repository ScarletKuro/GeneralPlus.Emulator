// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { ControllerReader } from '../../src/GeneralPlus.Interface/wwwroot/js/controller.js';

const pad = (held, axes = [0, 0, 0, 0], mapping = 'standard') =>
    ({ connected: true, mapping, axes, buttons: Array.from({ length: 17 }, (_, index) => ({ pressed: held.includes(index) })) });

function setUp(t) {
    const page = { pads: [], focused: true, dialog: null, frames: [], calls: [], connected: [] };
    t.mock.method(navigator, 'getGamepads', () => page.pads);
    globalThis.document = { hasFocus: () => page.focused, querySelector: () => page.dialog };
    globalThis.requestAnimationFrame = frame => page.frames.push(frame);
    page.frame = () => page.frames.splice(0).forEach(frame => frame());
    page.reader = new ControllerReader((...held) => page.calls.push(held), connected => page.connected.push(connected));
    return page;
}

navigator.getGamepads ??= () => [];

test('what is held is reported when it changes, from all controllers together', t => {
    const page = setUp(t);
    page.pads = [null, pad([0]), pad([12], [0.04, -0.98, 0, 0])];
    page.reader.connect();
    page.reader.connect();
    page.frame();
    page.frame();
    assert.deepEqual(page.connected, [true]);
    assert.deepEqual(page.calls, [[1 | 1 << 12, 0, -1, 0, 0]]);

    page.pads = [];
    page.frame();
    assert.deepEqual(page.calls.at(-1), [0, 0, 0, 0, 0]);
    assert.deepEqual(page.connected, [true, false]);
    assert.equal(page.frames.length, 0);
});

test('nothing is held behind a dialog or another window', t => {
    const page = setUp(t);
    page.pads = [pad([1])];
    page.reader.connect();
    page.frame();
    page.dialog = {};
    page.frame();
    page.dialog = null;
    page.frame();
    page.focused = false;
    page.frame();
    assert.deepEqual(page.calls.map(held => held[0]), [2, 0, 2, 0]);
});

test('a controller with unknown buttons is left alone', t => {
    const page = setUp(t);
    page.pads = [pad([0], [0, 0], '')];
    page.reader.connect();
    assert.deepEqual(page.connected, []);
});
