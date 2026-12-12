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
    // Turns from one angle to another in pointer events every 10 ms, as a finger sends them.
    const turn = (from, to, start, duration) => {
        for (let time = 10; time <= duration; time += 10) {
            wheel.move(event(from + (to - from) * time / duration, start + time));
        }
    };
    return { wheel, calls, event, captured, turn };
}

const total = calls => calls.reduce((sum, call) => sum + call.steps, 0);
// Emulated time the handle takes to play the messages: each moves steps / speed.
const playback = calls => calls.reduce((sum, call) => sum + Math.abs(call.steps) / call.speed, 0);
const near = (actual, expected) => Math.abs(actual - expected) <= expected * 0.15;

test('holding a handle still produces no movement; quarter turns have finite distance', () => {
    const { wheel, calls, event, captured, turn } = gesture();
    wheel.press(event(0, 0));
    wheel.move(event(0, 500));
    assert.deepEqual(calls, []);
    turn(0, 90, 500, 1000);
    assert.equal(total(calls), 12);
    assert.ok(near(playback(calls), 1), `plays over ${playback(calls)} s`);
    const sent = calls.length;
    wheel.move(event(90, 2500));
    assert.equal(calls.length, sent);
    wheel.releasePointer(event(90, 2501));
    assert.equal(captured.size, 0);
    wheel.move(event(180, 2600));
    assert.equal(calls.length, sent);
});

test('the same angle moved faster has the same distance at a higher speed', () => {
    const { wheel, calls, event, turn } = gesture();
    wheel.press(event(0, 0));
    turn(0, 90, 0, 100);
    assert.equal(total(calls), 12);
    assert.ok(near(playback(calls), 0.1), `plays over ${playback(calls)} s`);
});

test('a turn resumed after holding still keeps the speed of the finger', () => {
    const { wheel, calls, event, turn } = gesture();
    wheel.press(event(0, 0));
    wheel.move(event(0, 1000));
    turn(0, 90, 3000, 100);
    assert.equal(total(calls), 12);
    // Holding still beforehand must not stretch the quick turn that follows: the
    // first event after it counts at most 50 ms of turning.
    assert.ok(playback(calls) <= 0.1 + 0.05 + 0.005, `plays over ${playback(calls)} s`);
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
