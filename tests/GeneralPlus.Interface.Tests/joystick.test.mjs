// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { TouchJoystick } from '../../src/GeneralPlus.Interface/wwwroot/js/joystick.js';

const Right = 5;

function hold(context, setUp = () => {}) {
    context.mock.timers.enable({ apis: ['setTimeout'] });
    const inputs = [];
    const joystick = new TouchJoystick((input, down) => inputs.push([input, down]), () => {});
    setUp(joystick);
    const element = {
        dataset: { firstInput: '4' },
        style: { setProperty() {}, removeProperty() {} },
        getBoundingClientRect: () => ({ left: 0, top: 0, width: 100, height: 100 }),
        setPointerCapture() {},
        hasPointerCapture: () => false,
        toggleAttribute() {},
        removeAttribute() {}
    };
    joystick.press({ target: { closest: () => element }, preventDefault() {}, button: 0, pointerId: 1, clientX: 95, clientY: 50 });
    return { joystick, inputs };
}

test('a held direction stays held until the finger lifts', context => {
    const { joystick, inputs } = hold(context);
    context.mock.timers.tick(5000);
    assert.deepEqual(inputs, [[Right, true]]);
    joystick.releasePointer({ pointerId: 1 });
    assert.deepEqual(inputs, [[Right, true], [Right, false]]);
});

test('a held direction taps again and again when chosen', context => {
    const { inputs } = hold(context, joystick => joystick.setRepeatEnabled(true));
    context.mock.timers.tick(350);
    context.mock.timers.tick(80);
    assert.deepEqual(inputs, [[Right, true], [Right, false], [Right, true]]);
});
