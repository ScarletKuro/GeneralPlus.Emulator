// SPDX-License-Identifier: GPL-2.0-or-later
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../src/GeneralPlus.Web/wwwroot/js/device-motion.js', import.meta.url), 'utf8');
const { motionActivity, phoneReading, DeviceMotionSource } = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

function fixture(permission) {
    const listeners = new Map(), timers = new Map(), sent = [], readings = [];
    let timerId = 0;
    const env = {
        isSecureContext: true, document: { visibilityState: 'visible' },
        DeviceMotionEvent: permission === undefined ? {} : { requestPermission: permission },
        addEventListener: (name, callback) => listeners.set(name, callback),
        removeEventListener: name => listeners.delete(name),
        setTimeout: (callback, delay) => { timers.set(++timerId, {callback, delay}); return timerId; },
        clearTimeout: id => timers.delete(id)
    };
    return { env, sent, readings, timers, source: new DeviceMotionSource(value => sent.push(value), reading => readings.push(reading), env),
        emit: event => listeners.get('devicemotion')?.(event) };
}

test('gyro rates use degrees per second, acceleration uses m/s² and still readings ignore noise', () => {
    assert.equal(motionActivity(15, 1.2), 0);
    assert.equal(motionActivity(220, 0), 1000);
    assert.equal(motionActivity(20.125, 0), 50);
    assert.equal(motionActivity(0, 10), 1000);
    assert.equal(motionActivity(NaN, 0), 0);
});

test('gyro-only devices produce activity and stale samples return to still', async () => {
    const f = fixture();
    const ready = f.source.enable(false);
    f.emit({ rotationRate: { alpha: 220, beta: 0, gamma: 0 } });
    assert.equal(await ready, 2);
    assert.equal(f.sent.at(-1), 1000);
    const stale = [...f.timers.values()].find(timer => timer.delay === 300);
    stale.callback();
    assert.equal(f.sent.at(-1), 0);
    f.source.stop();
});

test('permission requires an explicit user gesture and denial leaves manual controls usable', async () => {
    let requests = 0;
    const f = fixture(async () => { requests++; return 'denied'; });
    assert.equal(await f.source.enable(false), 1);
    f.env.navigator = { permissions: { query: async () => ({ state: 'prompt' }) } };
    assert.equal(await f.source.enable(false), 1);
    assert.equal(requests, 0);
    assert.equal(await f.source.enable(true), 0);
    assert.equal(requests, 1);
    assert.equal(f.sent.at(-1), 0);
});

test('permission given before starts readings without a gesture', async () => {
    const f = fixture(async () => 'granted');
    f.env.navigator = { permissions: { query: async () => ({ state: 'granted' }) } };
    const ready = f.source.enable(false);
    await new Promise(resolve => setImmediate(resolve));
    f.emit({ rotationRate: { beta: 220 } });
    assert.equal(await ready, 2);
    f.source.stop();
});

test('null sensor events do not claim availability; no readings time out', async () => {
    const f = fixture();
    const ready = f.source.enable(false);
    f.emit({ acceleration: {x:null, y:null, z:null}, rotationRate:null });
    [...f.timers.values()].find(timer => timer.delay === 1500).callback();
    assert.equal(await ready, 0);
    assert.equal(f.sent.at(-1), 0);
});

test('permission grant starts readings and resume accepts a previously unchanged rate', async () => {
    const f = fixture(async () => 'granted');
    const ready = f.source.enable(true);
    await Promise.resolve();
    f.emit({ rotationRate: { beta: 220 } });
    assert.equal(await ready, 2);
    f.source.reset();
    assert.equal(f.sent.at(-1), 0);
    f.emit({ rotationRate: { beta: 220 } });
    assert.equal(f.sent.at(-1), 1000);
    f.source.stop();
});

test('gravity at rest is not movement and hidden pages release movement', async () => {
    const f = fixture();
    const ready = f.source.enable(false);
    f.emit({ accelerationIncludingGravity: { x: 0, y: 0, z: 9.80665 } });
    assert.equal(await ready, 2);
    assert.equal(f.sent.at(-1), 0);
    f.emit({ acceleration: { x:10, y:0, z:0 } });
    assert.equal(f.sent.at(-1), 1000);
    f.env.document.visibilityState = 'hidden';
    f.emit({ rotationRate: { alpha:220 } });
    assert.equal(f.sent.at(-1), 0);
    f.source.stop();
});

test('readings follow the picture, not the phone, when the page is shown on its side', () => {
    const upright = phoneReading([0, 9.80665, 0], [1, 2, 3], 0);
    assert.deepEqual(upright.map(value => value + 0), [0, 1000, 0, 1, 2, 3]);
    // The phone's top points to the left, so its right side is up.
    assert.deepEqual(phoneReading([9.80665, 0, 0], [0, 5, 0], 90).map(value => value + 0), [0, 1000, 0, -5, 0, 0]);
    assert.deepEqual(phoneReading([-9.80665, 0, 0], [0, 0, 0], 270).map(value => value + 0), [0, 1000, 0, 0, 0, 0]);
});

test('following sends every reading with its time, holds the picture and ends with null', async () => {
    const f = fixture();
    const calls = [];
    f.env.screen = { orientation: { type: 'portrait-primary', angle: 0, lock: async type => { calls.push(type); }, unlock: () => calls.push('unlock') } };
    const ready = f.source.enable(false, true);
    f.emit({ timeStamp: 100, rotationRate: { alpha: 5 } });
    assert.equal(f.readings.length, 0);
    f.emit({ timeStamp: 100, accelerationIncludingGravity: { x: 0, y: 0, z: 9.80665 }, rotationRate: { alpha: 5, beta: 6, gamma: 7 } });
    assert.equal(await ready, 2);
    f.emit({ timeStamp: 116, accelerationIncludingGravity: { x: 0, y: 9.80665, z: 0 } });
    assert.deepEqual(f.readings, [[0, 0, 1000, 5, 6, 7, 0], [0, 1000, 0, 0, 0, 0, 16]]);
    f.env.document.visibilityState = 'hidden';
    f.emit({ timeStamp: 132, accelerationIncludingGravity: { x: 0, y: 9.80665, z: 0 } });
    assert.equal(f.readings.length, 2);
    f.source.stop();
    assert.equal(f.readings.at(-1), null);
    assert.deepEqual(calls, ['portrait-primary', 'unlock']);
});

test('a reading after a gap does not turn the phone for all of it', async () => {
    const f = fixture();
    const ready = f.source.enable(false, true);
    const accelerationIncludingGravity = { x: 0, y: 9.80665, z: 0 }, rotationRate = { alpha: 0, beta: 0, gamma: 220 };
    f.emit({ timeStamp: 100, accelerationIncludingGravity, rotationRate });
    await ready;
    f.emit({ timeStamp: 400, accelerationIncludingGravity, rotationRate });
    f.emit({ timeStamp: 5000, accelerationIncludingGravity, rotationRate });
    f.emit({ timeStamp: 5016, accelerationIncludingGravity, rotationRate });
    assert.deepEqual(f.readings.slice(1), [[0, 1000, 0, 0, 0, 220, 300], [0, 1000, 0, 0, 0, 0, 1000], [0, 1000, 0, 0, 0, 220, 16]]);
    f.source.stop();
});

test('a browser that cannot hold the picture still follows, and Safari signs are put right', async () => {
    const f = fixture();
    f.env.navigator = { userAgent: 'iPhone' };
    f.env.screen = { orientation: { type: 'portrait-primary', angle: 0, lock: () => { throw new Error('unsupported'); } } };
    const ready = f.source.enable(false, true);
    f.emit({ accelerationIncludingGravity: { x: 0, y: -7, z: -7 } });
    assert.equal(await ready, 2);
    assert.ok(f.readings[0][1] > 700 && f.readings[0][2] > 700);
    // Upside down later on is not taken for another sign.
    f.emit({ accelerationIncludingGravity: { x: 0, y: 9.80665, z: 0 } });
    assert.equal(f.readings[1][1], -1000);
    f.source.stop();
});
