// SPDX-License-Identifier: GPL-2.0-or-later
// How far the device's picture travels for a full lean, as a part of the control's width.
const Travel = 0.28;
// How far down a steering wheel is dragged for a jerk, as a part of its width, and back up before the next one.
const PullTravel = 0.28;
const PullAgainTravel = 0.12;

// Leans the device while its picture is dragged from where it was taken, and straightens it on release.
// A control with data-pull is a steering wheel, which is also pulled down.
export class TiltBar {
    #send;
    #pull;
    #element = null;
    #pointer = null;
    #start = 0;
    #top = 0;
    #pulled = false;
    #percent = 0;

    // Calls send with -100 (left) to 100 (right), and pull once for each pull.
    constructor(send, pull = () => {}) {
        this.#send = send;
        this.#pull = pull;
    }

    press(event) {
        const element = event.target.closest('[data-tilt]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#start = event.clientX;
        this.#top = event.clientY;
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const width = this.#element.getBoundingClientRect().width;
        const side = (event.clientX - this.#start) / width;
        this.#lean(Math.max(-1, Math.min(1, side / Travel)));
        if (this.#element.dataset.pull !== undefined) {
            this.#pullTo((event.clientY - this.#top) / width, Math.abs(side));
        }
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const element = this.#element;
        if (!element) return;
        const pointer = this.#pointer;
        this.#lean(0);
        this.#pulled = false;
        element.removeAttribute('data-pulled');
        element.style.setProperty('--pull', '0');
        this.#element = null;
        this.#pointer = null;
        element.removeAttribute('data-active');
        if (element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
    }

    updateKeys(keys) {
        if (this.#pointer !== null) return;
        for (const element of document.querySelectorAll('[data-tilt]')) {
            const { leftKey = 'KeyQ', rightKey = 'KeyE', pullKey } = element.dataset;
            show(element, Number(keys.has(rightKey)) - Number(keys.has(leftKey)));
            if (pullKey) {
                const pulled = keys.has(pullKey);
                element.style.setProperty('--pull', pulled ? '1' : '0');
                element.toggleAttribute('data-pulled', pulled);
            }
        }
    }

    // A thumb that steers far also drifts down, so a pull has to go further down than sideways.
    #pullTo(down, side) {
        this.#element.style.setProperty('--pull', Math.max(0, Math.min(1, down / PullTravel)).toFixed(2));
        if (!this.#pulled && down >= PullTravel && down > side) {
            this.#pulled = true;
            this.#element.toggleAttribute('data-pulled', true);
            this.#pull();
        } else if (this.#pulled && down < PullAgainTravel) {
            this.#pulled = false;
            this.#element.removeAttribute('data-pulled');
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
