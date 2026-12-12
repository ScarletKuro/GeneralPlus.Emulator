// SPDX-License-Identifier: GPL-2.0-or-later
const FullTurn = 2 * Math.PI;
// Speed counts only time spent turning. Pointer events arrive every few
// milliseconds while a finger moves, so a longer gap between two of them was
// spent holding still and counts as at most MaxEventGap. MaxStepTime bounds the
// time one movement can take, and with it how far a turn resumed after holding
// still can lag behind the finger.
const MaxEventGap = 50;
const MaxStepTime = 250;

export class RotaryWheel {
    #send;
    #element = null;
    #pointer = null;
    #angle = null;
    #centerX = 0;
    #centerY = 0;
    #radius = 0;
    #state = null;
    #states = new WeakMap();

    constructor(send) {
        this.#send = send;
    }

    press(event) {
        const element = event.target.closest('[data-rotary]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        const bounds = element.getBoundingClientRect();
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#centerX = bounds.left + bounds.width / 2;
        this.#centerY = bounds.top + bounds.height / 2;
        this.#radius = bounds.width / 2;
        this.#state = this.#states.get(element) ?? { rotation: 0, remainder: 0 };
        this.#states.set(element, this.#state);
        this.#state.lastEvent = event.timeStamp;
        this.#state.turning = 0;
        this.#angle = this.#pointAngle(event);
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const angle = this.#pointAngle(event);
        const gap = Math.min(MaxEventGap, Math.max(0, event.timeStamp - this.#state.lastEvent));
        this.#state.lastEvent = event.timeStamp;
        if (angle === null || this.#angle === null) {
            this.#angle = angle;
            return;
        }
        let delta = angle - this.#angle;
        if (delta > Math.PI) delta -= FullTurn;
        if (delta < -Math.PI) delta += FullTurn;
        this.#angle = angle;
        if (delta !== 0) this.#state.turning += gap;
        this.#state.rotation += delta;
        this.#element.style.setProperty('--rotary-angle', `${this.#state.rotation}rad`);
        this.#state.remainder += delta * Number(this.#element.dataset.transitionsPerTurn) / FullTurn;
        const steps = Math.trunc(this.#state.remainder + Math.sign(this.#state.remainder) * 1e-9);
        if (steps !== 0) {
            this.#state.remainder -= steps;
            const elapsed = Math.max(1, Math.min(MaxStepTime, this.#state.turning));
            const speed = Math.max(1, Math.min(48000, Math.round(Math.abs(steps) * 1000 / elapsed)));
            this.#state.turning = 0;
            this.#send(steps, speed);
        }
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const element = this.#element;
        const pointer = this.#pointer;
        this.#pointer = null;
        this.#angle = null;
        this.#element = null;
        if (element) {
            element.removeAttribute('data-active');
            if (pointer !== null && element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
        }
    }

    #pointAngle(event) {
        const x = event.clientX - this.#centerX;
        const y = event.clientY - this.#centerY;
        return Math.hypot(x, y) < this.#radius * 0.22 ? null : Math.atan2(y, x);
    }
}
