// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { PressButtons } from '../../src/GeneralPlus.Interface/wwwroot/js/press-button.js';

function create() {
    const buttons = new PressButtons();
    const button = { clicks: 0, contains: other => other === button, click: () => click({ isTrusted: false }) };
    function click({ target = button, isTrusted = true, detail = 1 }) {
        let stopped = false;
        buttons.click({ target, isTrusted, detail, preventDefault() {}, stopImmediatePropagation: () => stopped = true });
        if (!stopped && target === button) {
            button.clicks++;
        }
    }
    return { buttons, button, click };
}

test('a press clicks at once, although a second finger never gets a click of its own', () => {
    const { buttons, button } = create();
    buttons.press(button);
    buttons.press(button);
    assert.equal(button.clicks, 2);
});

test('the click that follows a press of the only finger does not count again', () => {
    const { buttons, button, click } = create();
    buttons.press(button);
    click({});
    assert.equal(button.clicks, 1);
    click({});
    assert.equal(button.clicks, 2);
});

test('a key still clicks the button, and other buttons are left alone', () => {
    const { buttons, button, click } = create();
    buttons.press(button);
    click({ detail: 0 });
    assert.equal(button.clicks, 2);
    buttons.press(button);
    const other = {};
    click({ target: other });
    click({});
    assert.equal(button.clicks, 4);
});
