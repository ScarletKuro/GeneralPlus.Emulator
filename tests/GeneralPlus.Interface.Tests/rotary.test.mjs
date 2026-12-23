// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { RotaryGear, RotaryWheel } from '../../src/GeneralPlus.Interface/wwwroot/js/rotary.js';

const sector = 72;
globalThis.requestAnimationFrame = () => 1;

function gesture() {
    const calls = [];
    const captured = new Set();
    const element = {
        dataset: { sectors: '5', clicksPerSecond: '4' },
        style: { setProperty() {} },
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 120, height: 120 }),
        setPointerCapture: id => captured.add(id),
        hasPointerCapture: id => captured.has(id),
        releasePointerCapture: id => captured.delete(id),
        toggleAttribute() {}, removeAttribute() {}
    };
    const wheel = new RotaryWheel(detents => calls.push(detents));
    const event = (degrees, time, pointerId = 1) => ({
        target: { closest: () => element }, pointerId, button: 0, timeStamp: time,
        clientX: 60 + 48 * Math.cos(degrees * Math.PI / 180),
        clientY: 62 + 48 * Math.sin(degrees * Math.PI / 180), preventDefault() {}
    });
    // Turns from one angle to another in pointer events every 10 ms, as a finger sends them.
    const turn = (from, to, start, duration) => {
        for (let time = 10; time <= duration; time += 10) {
            wheel.move(event(from + (to - from) * time / duration, start + time));
        }
    };
    return { wheel, calls, event, captured, turn };
}

const total = calls => calls.reduce((sum, detents) => sum + detents, 0);

test('a slow turn clicks once, when the next dot nears the indicator', () => {
    const { wheel, calls, event, turn } = gesture();
    wheel.press(event(0, 0));
    turn(0, sector * 0.6, 0, 1000);
    assert.deepEqual(calls, []);
    turn(sector * 0.6, sector, 1000, 1000);
    assert.deepEqual(calls, [1]);
    wheel.releasePointer(event(sector, 2001));
    assert.deepEqual(calls, [1]);
});

test('a hand trembling where the wheel clicks does not click it back', () => {
    const { wheel, calls, event, turn } = gesture();
    wheel.press(event(0, 0));
    turn(0, sector * 0.72, 0, 500);
    for (let time = 510; time < 1000; time += 20) {
        turn(sector * 0.72, sector * 0.6, time, 10);
        turn(sector * 0.6, sector * 0.72, time + 10, 10);
    }
    assert.deepEqual(calls, [1]);
    turn(sector * 0.72, 0, 1000, 500);
    assert.deepEqual(calls, [1, -1]);
});

test('letting go between two dots rolls on to the nearest', () => {
    for (const [stop, clicks] of [[0.4, []], [0.6, [1]], [-0.6, [-1]]]) {
        const { wheel, calls, event, turn } = gesture();
        wheel.press(event(0, 0));
        turn(0, sector * stop, 0, 500);
        wheel.releasePointer(event(sector * stop, 501));
        assert.deepEqual(calls, clicks);
    }
});

test('every dot of a fast spin counts, either way and across the angle boundary', () => {
    const { wheel, calls, event, turn } = gesture();
    wheel.press(event(0, 0));
    turn(0, 720, 0, 400);
    assert.equal(total(calls), 10);
    turn(720, 0, 400, 400);
    assert.equal(total(calls), 0);
});

test('another finger cannot turn or release the captured wheel', () => {
    const { wheel, calls, event, captured } = gesture();
    wheel.press(event(0, 0));
    wheel.move(event(90, 100, 2));
    wheel.releasePointer(event(90, 100, 2));
    assert.equal(calls.length, 0);
    assert.equal(captured.size, 1);
    wheel.move(event(90, 200));
    assert.deepEqual(calls, [1]);
    wheel.releasePointer(event(90, 201));
    assert.equal(captured.size, 0);
    wheel.move(event(180, 300));
    assert.deepEqual(calls, [1]);
});

test('the wheel holds to a dot when turned slowly, runs free when fast, and rests on a dot', () => {
    const settle = (gear, time) => {
        for (let frame = 0; frame < 60; frame++) gear.advance(16, time);
    };
    const slow = new RotaryGear();
    slow.grab();
    slow.turn(0.2, 0);
    settle(slow, 1000);
    assert.ok(slow.shown > 0 && slow.shown < 0.1, `gives a little: ${slow.shown}`);

    const fast = new RotaryGear();
    fast.grab();
    for (let time = 10; time <= 200; time += 10) fast.turn(0.11, time);
    settle(fast, 200);
    assert.ok(Math.abs(fast.shown - 2.2) < 0.001, `follows the hand: ${fast.shown}`);
    fast.release();
    settle(fast, 1000);
    assert.equal(fast.shown, 2);
    assert.equal(fast.advance(16, 1000), false);
});
