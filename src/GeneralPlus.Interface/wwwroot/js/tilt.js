// SPDX-License-Identifier: GPL-2.0-or-later
// How far the device's picture travels for a full lean, as a part of the control's width.
const Travel = 0.28;

// Leans the device while its picture is dragged from where it was taken, and straightens it on release.
export class TiltBar {
    #send;
    #element = null;
    #pointer = null;
    #start = 0;
    #percent = 0;

    // Calls send with -100 (left) to 100 (right).
    constructor(send) {
        this.#send = send;
    }

    press(event) {
        const element = event.target.closest('[data-tilt]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#start = event.clientX;
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const travel = this.#element.getBoundingClientRect().width * Travel;
        this.#lean(Math.max(-1, Math.min(1, (event.clientX - this.#start) / travel)));
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const element = this.#element;
        if (!element) return;
        const pointer = this.#pointer;
        this.#lean(0);
        this.#element = null;
        this.#pointer = null;
        element.removeAttribute('data-active');
        if (element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
    }

    updateKeys(keys) {
        if (this.#pointer !== null) return;
        for (const element of document.querySelectorAll('[data-tilt]')) {
            show(element, Number(keys.has('KeyE')) - Number(keys.has('KeyQ')));
        }
    }

    #lean(lean) {
        show(this.#element, lean);
        const percent = Math.round(lean * 100);
        if (percent !== this.#percent) {
            this.#percent = percent;
            this.#send(percent);
        }
    }
}

function show(element, lean) {
    element.style.setProperty('--tilt', lean.toFixed(2));
}
