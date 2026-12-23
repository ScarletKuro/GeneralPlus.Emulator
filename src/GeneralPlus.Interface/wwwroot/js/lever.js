// SPDX-License-Identifier: GPL-2.0-or-later
// The lever turns about this height of its picture.
const Pivot = 47 / 134;

// A lever that is swung to either side, holds that direction's input and springs back.
export class SpringLever {
    #send;
    #element = null;
    #pointer = null;
    #direction = null;

    constructor(send) { this.#send = send; }

    press(event) {
        const element = event.target.closest('[data-lever]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        this.move(event);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const bounds = this.#element.getBoundingClientRect();
        const x = event.clientX - bounds.left - bounds.width / 2;
        const y = event.clientY - bounds.top - bounds.height * Pivot;
        const limit = Number(this.#element.dataset.travel);
        const angle = Math.max(-limit, Math.min(limit, Math.atan2(x, Math.max(0, y)) * 180 / Math.PI));
        this.#element.style.setProperty('--lever-angle', `${-angle}deg`);
        this.#setDirection(Math.abs(angle) < 8 ? null : angle < 0 ? 4 : 5);
    }

    #setDirection(direction) {
        if (direction === this.#direction) return;
        if (this.#direction !== null) this.#send(this.#direction, false);
        this.#direction = direction;
        showSide(this.#element, direction === null ? 0 : direction === 4 ? -1 : 1);
        if (direction !== null) this.#send(direction, true);
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const pointer = this.#pointer;
        this.#pointer = null;
        this.#setDirection(null);
        if (this.#element) {
            this.#element.style.removeProperty('--lever-angle');
            this.#element.removeAttribute('data-active');
            if (pointer !== null && this.#element.hasPointerCapture(pointer)) this.#element.releasePointerCapture(pointer);
        }
        this.#element = null;
    }

    updateKeys(keys) {
        if (this.#pointer !== null) return;
        for (const element of document.querySelectorAll('[data-lever]')) {
            const side = Number(keys.has('ArrowRight')) - Number(keys.has('ArrowLeft'));
            element.style.setProperty('--lever-angle', `${-side * Number(element.dataset.travel)}deg`);
            showSide(element, side);
        }
    }
}

// Lights the arrow and label of the side held: -1 left, 1 right, 0 neither.
function showSide(element, side) {
    if (side === 0) {
        delete element.dataset.side;
    } else {
        element.dataset.side = side < 0 ? 'left' : 'right';
    }
}
