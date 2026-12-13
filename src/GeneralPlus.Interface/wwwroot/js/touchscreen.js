// SPDX-License-Identifier: GPL-2.0-or-later
export class TouchScreen {
    #send;
    #element = null;
    #pointer = null;
    #region = 0;

    constructor(send) {
        this.#send = send;
    }

    press(event) {
        const element = event.target.closest('canvas[data-touchscreen]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        if (this.#regionAt(event) === 0) {
            this.#element = null;
            return true;
        }
        this.#pointer = event.pointerId;
        element.setPointerCapture(event.pointerId);
        this.move(event);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        event.preventDefault();
        this.#setRegion(this.#regionAt(event));
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const element = this.#element;
        const pointer = this.#pointer;
        this.#element = null;
        this.#pointer = null;
        this.#setRegion(0);
        if (element?.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
    }

    #setRegion(region) {
        if (region === this.#region) return;
        this.#region = region;
        this.#send(region);
    }

    #regionAt(event) {
        const r = this.#element.getBoundingClientRect();
        // The image uses object-fit: contain; letterboxing is not a touch surface.
        const ratio = Number(this.#element.dataset.touchAspect);
        const width = Math.min(r.width, r.height * ratio);
        const height = width / ratio;
        const x = event.clientX - r.left - (r.width - width) / 2;
        const y = event.clientY - r.top - (r.height - height) / 2;
        if (width <= 0 || height <= 0 || x < 0 || y < 0 || x >= width || y >= height) return 0;
        return 1 + (x >= width / 2 ? 1 : 0) + (y >= height / 2 ? 2 : 0);
    }
}
