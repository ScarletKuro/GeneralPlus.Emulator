// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { SwingPad } from '../../src/GeneralPlus.Interface/wwwroot/js/swing.js';

const Size = 150;

function padWith(calls) {
    const element = {
        dataset: {}, getBoundingClientRect: () => ({ left: 0, top: 0, width: Size, height: Size }),
        setPointerCapture() {}, hasPointerCapture: () => false, toggleAttribute() {}, removeAttribute() {}
    };
    const pad = new SwingPad(side => calls.push(side), () => calls.push('spin'));
    const at = (x, y) => ({ target: { closest: () => element }, pointerId: 1, button: 0, clientX: x, clientY: y, preventDefault() {} });
    return {
        press: (x, y) => pad.press(at(x, y)),
        // In steps, as a pointer reports a movement.
        to(points, from) {
            let [x, y] = from;
            for (const [nextX, nextY] of points) {
                for (let step = 1; step <= 5; step++) {
                    pad.move(at(x + (nextX - x) * step / 5, y + (nextY - y) * step / 5));
                }
                [x, y] = [nextX, nextY];
            }
        },
        circle(turns, direction, steps = 20) {
            pad.press(at(75, 35));
            for (let step = 1; step <= turns * steps; step++) {
                const angle = direction * step / steps * 2 * Math.PI;
                pad.move(at(75 + 40 * Math.sin(angle), 75 - 40 * Math.cos(angle)));
            }
        },
        move: (x, y) => pad.move(at(x, y)),
        release: (x = 0, y = 0, type = 'lostpointercapture') => pad.releasePointer({ ...at(x, y), type })
    };
}

test('a flick swings the sword once to that side, before the thumb lifts', () => {
    const calls = [];
    const pad = padWith(calls);
    for (const end of [[20, 80], [130, 70], [80, 20], [70, 130]]) {
        pad.press(75, 75);
        pad.to([end], [75, 75]);
        pad.release();
    }
    assert.deepEqual(calls, [0, 1, 2, 3]);
});

test('a tap or a thumb that rolls swings nothing', () => {
    const calls = [];
    const pad = padWith(calls);
    pad.press(75, 75);
    pad.to([[85, 80], [75, 75]], [75, 75]);
    pad.release();
    assert.deepEqual(calls, []);
});

test('a flick that ends in a short step or with the release still swings, once', () => {
    const calls = [];
    const pad = padWith(calls);
    // The last step is shorter than the thumb's rolling, but the whole way is long enough.
    pad.press(75, 75);
    pad.move(96, 75);
    pad.move(102, 75);
    assert.deepEqual(calls, [1]);
    pad.release(105, 75, 'pointerup');
    // Too quick for a single report before the thumb lifts.
    pad.press(75, 75);
    pad.release(75, 45, 'pointerup');
    assert.deepEqual(calls, [1, 2]);
});

test('a touch the browser takes away swings nothing', () => {
    const calls = [];
    const pad = padWith(calls);
    pad.press(75, 75);
    pad.release(0, 0, 'pointercancel');
    assert.deepEqual(calls, []);
});

test('turning back swings again without lifting', () => {
    const calls = [];
    const pad = padWith(calls);
    pad.press(75, 75);
    pad.to([[20, 75], [130, 80], [25, 75]], [75, 75]);
    assert.deepEqual(calls, [0, 1, 0]);
});

for (const direction of [1, -1]) {
    for (const steps of [8, 20, 60]) {
        test(`circling ${direction > 0 ? 'right' : 'left'} spins at every half turn, seen ${steps} times a turn`, () => {
            const calls = [];
            padWith(calls).circle(3, direction, steps);
            // The start of a circle is still a swing.
            assert.equal(calls[0], direction > 0 ? 1 : 0);
            const spins = calls.filter(call => call === 'spin').length;
            assert.equal(spins, calls.length - 1);
            assert.ok(spins >= 4 && spins <= 5, `${spins}`);
        });
    }
}
