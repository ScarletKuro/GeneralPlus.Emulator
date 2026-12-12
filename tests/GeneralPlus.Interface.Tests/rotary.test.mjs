// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { RotaryWheel } from '../../src/GeneralPlus.Interface/wwwroot/js/rotary.js';

function gesture() {
    const calls = [];
    const captured = new Set();
    const element = {
        dataset: { transitionsPerTurn: '48' },
        style: { setProperty() {} },
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 100, height: 100 }),
        setPointerCapture: id => captured.add(id),
        hasPointerCapture: id => captured.has(id),
        releasePointerCapture: id => captured.delete(id),
        toggleAttribute() {}, removeAttribute() {}
    };
    const wheel = new RotaryWheel((steps, speed) => calls.push({ steps, speed }));
    const event = (degrees, time, pointerId = 1) => ({
        target: { closest: () => element }, pointerId, button: 0, timeStamp: time,
        clientX: 50 + 40 * Math.cos(degrees * Math.PI / 180),
        clientY: 50 + 40 * Math.sin(degrees * Math.PI / 180), preventDefault() {}
    });
    return { wheel, calls, event, captured };
}

test('holding a handle still produces no movement; quarter turns have finite distance', () => {
    const { wheel, calls, event, captured } = gesture();
    wheel.press(event(0, 0));
    wheel.move(event(0, 500));
    assert.deepEqual(calls, []);
    wheel.move(event(90, 1000));
    assert.deepEqual(calls, [{ steps: 12, speed: 12 }]);
    wheel.move(event(90, 2000));
    assert.equal(calls.length, 1);
    wheel.releasePointer(event(90, 2001));
    assert.equal(captured.size, 0);
    wheel.move(event(180, 2100));
    assert.equal(calls.length, 1);
});

test('the same angle moved faster has the same distance at a higher speed', () => {
    const { wheel, calls, event } = gesture();
    wheel.press(event(0, 0));
    wheel.move(event(90, 100));
    assert.deepEqual(calls, [{ steps: 12, speed: 120 }]);
});

test('crossing the angle boundary takes the short path and can reverse', () => {
    const { wheel, calls, event } = gesture();
    wheel.press(event(170, 0));
    wheel.move(event(-170, 100));
    assert.ok(calls[0].steps > 0 && calls[0].steps < 4);
    wheel.move(event(140, 200));
    assert.ok(calls[1].steps < 0 && calls[1].steps > -8);
});

test('another finger cannot turn or release the captured wheel', () => {
    const { wheel, calls, event, captured } = gesture();
    wheel.press(event(0, 0));
    wheel.move(event(90, 100, 2));
    wheel.releasePointer(event(90, 100, 2));
    assert.equal(calls.length, 0);
    assert.equal(captured.size, 1);
    wheel.move(event(90, 200));
    assert.equal(calls[0].steps, 12);
});

test('a complete revolution produces the configured number of transitions', () => {
    const { wheel, calls, event } = gesture();
    wheel.press(event(0, 0));
    for (let step = 1; step <= 24; step++) wheel.move(event(step * 15, step * 30));
    assert.equal(calls.reduce((sum, call) => sum + call.steps, 0), 48);
});
