// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { ButtonSlide } from '../../src/GeneralPlus.Interface/wwwroot/js/button-slide.js';

// Two buttons 50 wide, their centres 60 apart: at (25, 25) and (85, 25).
function create(t) {
    const calls = [];
    const at = left => ({ left, top: 0, width: 50, height: 50 });
    const go = { dataset: { slideTo: '1' }, getBoundingClientRect: () => at(0) };
    const fire = { dataset: {}, getBoundingClientRect: () => at(60) };
    globalThis.document = { querySelector: selector => selector.includes('"1"') ? fire : null };
    t.after(() => delete globalThis.document);
    const slide = new ButtonSlide((button, down) => calls.push([button === fire, down]));
    const move = (x, y = 25, pointerId = 1) => slide.move({ pointerId, clientX: x, clientY: y });
    return { calls, go, fire, slide, move };
}

test('the second button goes down at its edge and up again on the way back, as often as one likes', t => {
    const { calls, go, fire, slide, move } = create(t);
    slide.press(go, { pointerId: 1 });
    move(25);
    move(45);
    assert.deepEqual(calls, []);
    move(56);
    move(85);
    move(52);
    assert.deepEqual(calls, [[true, true]]);
    assert.ok(slide.holds(fire));
    assert.ok(!slide.holds(go));
    move(44);
    move(56);
    assert.deepEqual(calls, [[true, true], [true, false], [true, true]]);
});

test('lifting the thumb or losing the page lets the second button up once', t => {
    const { calls, go, fire, slide, move } = create(t);
    slide.press(go, { pointerId: 1 });
    move(85);
    slide.releasePointer({ pointerId: 1 });
    slide.releasePointer({ pointerId: 1 });
    move(85);
    slide.press(go, { pointerId: 2 });
    move(85, 25, 2);
    slide.release();
    assert.deepEqual(calls, [[true, true], [true, false], [true, true], [true, false]]);
    assert.ok(!slide.holds(fire));
});

test('sliding elsewhere, other fingers and buttons without a neighbour press nothing', t => {
    const { calls, go, fire, slide, move } = create(t);
    slide.press(go, { pointerId: 1 });
    move(25, 90);
    move(85, 90);
    move(-60);
    move(85, 25, 2);
    slide.press(fire, { pointerId: 2 });
    move(25, 25, 2);
    assert.deepEqual(calls, []);
});
