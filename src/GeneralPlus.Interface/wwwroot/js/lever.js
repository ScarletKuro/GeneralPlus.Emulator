// SPDX-License-Identifier: GPL-2.0-or-later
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
        this.move(event);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const bounds = this.#element.getBoundingClientRect();
        const x = event.clientX - bounds.left - bounds.width / 2;
        const y = event.clientY - bounds.top - 18;
        const limit = Number(this.#element.dataset.travel);
        const angle = Math.max(-limit, Math.min(limit, Math.atan2(x, Math.max(0, y)) * 180 / Math.PI));
        this.#element.style.setProperty('--lever-angle', `${-angle}deg`);
        this.#setDirection(Math.abs(angle) < 8 ? null : angle < 0 ? 4 : 5);
    }

    #setDirection(direction) {
        if (direction === this.#direction) return;
        if (this.#direction !== null) this.#send(this.#direction, false);
        this.#direction = direction;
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
            if (pointer !== null && this.#element.hasPointerCapture(pointer)) this.#element.releasePointerCapture(pointer);
        }
        this.#element = null;
    }

    updateKeys(keys) {
        if (this.#pointer !== null) return;
        for (const element of document.querySelectorAll('[data-lever]')) {
            const direction = Number(keys.has('ArrowLeft')) - Number(keys.has('ArrowRight'));
            element.style.setProperty('--lever-angle', `${direction * Number(element.dataset.travel)}deg`);
        }
    }
}
