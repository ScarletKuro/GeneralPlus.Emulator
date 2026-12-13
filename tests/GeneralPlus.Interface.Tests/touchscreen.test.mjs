// SPDX-License-Identifier: GPL-2.0-or-later
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
const source = await readFile(new URL('../../src/GeneralPlus.Interface/wwwroot/js/touchscreen.js', import.meta.url), 'utf8');
const { TouchScreen } = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));

function fixture() {
    const sent = [];
    let captured = null;
    const element = {
        dataset: { touchAspect: '1' },
        closest: () => element,
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 400, height: 200 }),
        setPointerCapture: id => { captured = id; },
        hasPointerCapture: id => captured === id,
        releasePointerCapture: () => { captured = null; }
    };
    const event = (x, y, id = 1) => ({ target: element, button: 0, clientX: x, clientY: y, pointerId: id, preventDefault() {} });
    return { sent, controller: new TouchScreen(region => sent.push(region)), event };
}

test('one contact follows all four quadrants and releases on capture loss', () => {
    const { sent, controller, event } = fixture();
    controller.press(event(150, 50));
    controller.move(event(250, 50));
    controller.move(event(250, 150));
    controller.move(event(150, 150));
    controller.releasePointer(event(150, 150));
    assert.deepEqual(sent, [1, 2, 4, 3, 0]);
});

test('letterboxing is excluded, extra pointers ignored and blur releases', () => {
    const { sent, controller, event } = fixture();
    controller.press(event(50, 50));
    assert.deepEqual(sent, []);
    controller.press(event(150, 50));
    controller.press(event(250, 150, 2));
    controller.move(event(250, 150, 2));
    controller.releasePointer(event(250, 150, 2));
    controller.move(event(350, 50));
    controller.move(event(150, 50));
    controller.release();
    assert.deepEqual(sent, [1, 0, 1, 0]);
});
