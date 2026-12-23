// SPDX-License-Identifier: GPL-2.0-or-later
// Slides a drawn accessory into the device and out again; it stays where it is let go. Its element
// gives the steps from out to in (data-slider), the axis (data-axis) and how far that moves the
// picture, as a part of its size on that axis (data-travel, negative towards the left or top).
export class AccessorySlider {
    #send;
    #element = null;
    #pointer = null;
    #horizontal = false;
    #start = 0;
    #startDepth = 0;
    #travel = 0;
    #maximum = 0;
    #depth = 0;

    // Calls send with a depth in whole steps, and whether the accessory was let go there.
    constructor(send) {
        this.#send = send;
    }

    press(event) {
        const element = event.target.closest('[data-slider]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null || element.hasAttribute('data-empty')) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#maximum = Number(element.dataset.slider);
        this.#horizontal = element.dataset.axis === 'x';
        const { width, height } = element.getBoundingClientRect();
        this.#travel = (this.#horizontal ? width : height) * Number(element.dataset.travel);
        this.#start = this.#position(event);
        this.#startDepth = this.#depth = Number(element.style.getPropertyValue('--depth'));
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const moved = (this.#position(event) - this.#start) / this.#travel * this.#maximum;
        const depth = Math.max(0, Math.min(this.#maximum, this.#startDepth + moved));
        this.#element.style.setProperty('--depth', depth);
        const step = Math.round(depth);
        if (step !== this.#depth) {
            this.#depth = step;
            this.#send(step, false);
        }
    }

    #position(event) {
        return this.#horizontal ? event.clientX : event.clientY;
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
