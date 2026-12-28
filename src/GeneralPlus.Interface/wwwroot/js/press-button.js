// SPDX-License-Identifier: GPL-2.0-or-later

// Buttons marked data-press act as soon as a finger touches them. A phone makes no click for a
// finger that comes down while another one holds a button, so waiting for one would lose it.
export class PressButtons {
    #pressed = null;

    /** Clicks the button at once. */
    press(button) {
        this.#pressed = button;
        button.click();
    }

    /** Swallows the click the browser makes of the same press; keys and scripts still click. */
    click(event) {
        if (!event.isTrusted) return;
        const again = this.#pressed !== null && event.detail !== 0 && this.#pressed.contains(event.target);
        this.#pressed = null;
        if (again) {
            event.preventDefault();
            event.stopImmediatePropagation();
        }
    }
}
