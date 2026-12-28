// SPDX-License-Identifier: GPL-2.0-or-later
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { createContext, runInContext } from 'node:vm';

const source = await readFile(new URL('../../src/GeneralPlus.Web/wwwroot/js/worker.js', import.meta.url), 'utf8');

function fixture() {
    const calls = [];
    let listener;
    const context = createContext({
        self: { addEventListener: (_, callback) => { listener = callback; }, requestAnimationFrame() {} },
        emulator: {
            FollowPhone: (...reading) => calls.push(reading),
            SendInput: (action, value) => calls.push([action, value]),
            Frame: () => calls.push('frame')
        }
    });
    runInContext(source, context);
    runInContext('callbacks = emulator', context);
    return { calls, send: data => listener({ data }), frame: () => runInContext('onAnimationFrame(0)', context) };
}

test('a quick turn and its return between two frames both reach the emulator', () => {
    const f = fixture();
    const there = [1000, 0, 0, 0, 0, 900, 100], back = [0, 1000, 0, 0, 0, -900, 100];
    f.send({ type: 'phoneMotion', reading: there });
    f.send({ type: 'phoneMotion', reading: back });
    f.frame();
    f.frame();
    assert.deepEqual(f.calls, [there, back, 'frame', 'frame']);
});

test('straightening the phone comes after the readings before it', () => {
    const f = fixture();
    const reading = [0, 1000, 0, 0, 0, 0, 16];
    f.send({ type: 'phoneMotion', reading });
    f.send({ type: 'command', action: 'motion.phone', value: 1 });
    f.frame();
    assert.deepEqual(f.calls, [reading, ['motion.phone', 1], 'frame']);
});
