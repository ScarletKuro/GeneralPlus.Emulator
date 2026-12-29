// SPDX-License-Identifier: GPL-2.0-or-later
// All distances are parts of the pad's width. How far a flick goes before it is a swing: short,
// so that the sword moves with the thumb and not after it.
const Swing = 0.16;
// How far the thumb moves before its way counts; less is the thumb rolling.
const Step = 0.05;
// Turning back this sharply starts another swing; anything rounder is a circle.
const Reversal = Math.PI * 0.6;
// How far round the thumb goes before it spins the sword, and then before it spins on.
const Circle = Math.PI * 1.5;
const Onwards = Math.PI;
// How long the picture shows a swing, in milliseconds.
const Shown = 200;
const Sides = ['left', 'right', 'up', 'down'];
const Keys = ['KeyA', 'KeyD', 'KeyW', 'KeyS'];

// A pad for a sword: each flick swings it once that way, without waiting for the thumb to lift,
// and circling spins it.
export class SwingPad {
    #swing;
    #spin;
    #element = null;
    #pointer = null;
    #from;
    #last;
    #way = null;
    #turned = 0;
    #swung = false;
    #shown = 0;

    // Calls swing with 0 to 3 for left, right, up and down, and spin at each half turn of a circle.
    constructor(swing, spin) {
        this.#swing = swing;
        this.#spin = spin;
    }

    press(event) {
        const element = event.target.closest('[data-swing]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#last = pointOf(event);
        this.#startStroke();
        this.#way = null;
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const width = this.#element.getBoundingClientRect().width;
        const point = pointOf(event);
        const x = point.x - this.#last.x;
        const y = point.y - this.#last.y;
        if (Math.hypot(x, y) >= Step * width) {
            this.#turn(Math.atan2(y, x));
            this.#last = point;
        }
        // Small steps have no way of their own, but they are part of the stroke.
        const across = point.x - this.#from.x;
        const down = point.y - this.#from.y;
        if (Math.abs(this.#turned) >= Circle) {
            this.#turned -= Math.sign(this.#turned) * Onwards;
            this.#show('spin');
            this.#spin();
        } else if (!this.#swung && Math.hypot(across, down) >= Swing * width) {
            this.#swung = true;
            const side = Math.abs(across) > Math.abs(down) ? Number(across > 0) : 2 + Number(down > 0);
            this.#show(Sides[side]);
            this.#swing(side);
        }
    }

    releasePointer(event) {
        if (event.pointerId !== this.#pointer) return;
        // A quick flick may end further than its last reported movement.
        if (event.type === 'pointerup') this.move(event);
        this.release();
    }

    release() {
        const element = this.#element;
        if (!element) return;
        const pointer = this.#pointer;
        this.#element = null;
        this.#pointer = null;
        element.removeAttribute('data-active');
        if (element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
    }

    updateKeys(keys) {
        for (const element of document.querySelectorAll('[data-swing]')) {
            const side = Keys.findIndex(key => keys.has(key));
            if (keys.has('KeyR')) {
                element.dataset.held = 'spin';
            } else if (side >= 0) {
                element.dataset.held = Sides[side];
            } else {
                delete element.dataset.held;
            }
        }
    }

    #turn(way) {
        if (this.#way !== null) {
            const turn = Math.atan2(Math.sin(way - this.#way), Math.cos(way - this.#way));
            if (Math.abs(turn) >= Reversal) {
                this.#startStroke();
            } else {
                this.#turned += turn;
            }
        }
        this.#way = way;
    }

    #startStroke() {
        this.#from = this.#last;
        this.#swung = false;
        this.#turned = 0;
    }

    #show(movement) {
        const element = this.#element;
        element.dataset.swung = movement;
        clearTimeout(this.#shown);
        this.#shown = setTimeout(() => delete element.dataset.swung, movement === 'spin' ? 3 * Shown : Shown);
    }
}

function pointOf(event) {
    return { x: event.clientX, y: event.clientY };
}
