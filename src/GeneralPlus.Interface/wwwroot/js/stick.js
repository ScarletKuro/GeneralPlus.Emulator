// SPDX-License-Identifier: GPL-2.0-or-later
// How far the drawn stick moves, as a part of its picture's height; the desktop app's
// StickSlider.cs draws the same picture.
const Travel = 78 / 150;

// Slides the chosen stick into the device and out again. It stays where it is let go.
export class StickSlider {
    #send;
    #element = null;
    #pointer = null;
    #startY = 0;
    #startDepth = 0;
    #travel = 0;
    #maximum = 0;
    #depth = 0;

    // Calls send with a depth in whole steps, and whether the stick was let go there.
    constructor(send) {
        this.#send = send;
    }

    press(event) {
        const element = event.target.closest('[data-stick]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null || element.hasAttribute('data-empty')) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#maximum = Number(element.dataset.stick);
        this.#travel = element.getBoundingClientRect().height * Travel;
        this.#startY = event.clientY;
        this.#startDepth = this.#depth = Number(element.style.getPropertyValue('--depth'));
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const moved = (event.clientY - this.#startY) / this.#travel * this.#maximum;
        const depth = Math.max(0, Math.min(this.#maximum, this.#startDepth + moved));
        this.#element.style.setProperty('--depth', depth);
        const step = Math.round(depth);
        if (step !== this.#depth) {
            this.#depth = step;
            this.#send(step, false);
        }
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const element = this.#element;
        if (!element) return;
        const pointer = this.#pointer;
        this.#element = null;
        this.#pointer = null;
        element.style.setProperty('--depth', this.#depth);
        element.removeAttribute('data-active');
        if (element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
        this.#send(this.#depth, true);
    }
}
