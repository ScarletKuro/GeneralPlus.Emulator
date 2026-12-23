// SPDX-License-Identifier: GPL-2.0-or-later
const Contact = 3;
const FirstDirection = 4;
const Sides = ['left', 'right', 'up', 'down'];
// How far, in pixels, the finger moves the surface before it slides over it instead, and how
// far it must lean to close only the contacts on that side.
const Travel = 8;
const Lean = 3;
// The tangent of 22.5 degrees: a lean within this of an axis closes that one contact.
const Diagonal = 0.4142;
// Taking a finger out of the device takes a moment, and firmware misses a shorter visit.
const Withdrawal = 500;

// A soft pad with a contact under each side. Touching it puts the finger in and presses it:
// in the middle flat, on all four contacts, or leaning to the side touched. Rubbing leans it
// the way the finger moves, wherever on the pad that is.
export class FingerPad {
    #send;
    #element = null;
    #pointer = null;
    #anchorX = 0;
    #anchorY = 0;
    #flat = false;
    #closed = [false, false, false, false];
    #inside = false;
    #withdrawal = null;

    constructor(send) {
        this.#send = send;
    }

    press(event) {
        const element = event.target.closest('[data-finger-pad]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        this.#enter();
        const { x, y, reach } = this.#position(event);
        const scale = Travel / Math.max(reach, Math.hypot(x, y));
        this.#anchorX = x - x * scale;
        this.#anchorY = y - y * scale;
        this.#flat = true;
        this.move(event);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const { x, y, reach } = this.#position(event);
        let leanX = x - this.#anchorX;
        let leanY = y - this.#anchorY;
        const distance = Math.hypot(leanX, leanY);
        if (distance > Travel) {
            leanX *= Travel / distance;
            leanY *= Travel / distance;
            this.#anchorX = x - leanX;
            this.#anchorY = y - leanY;
        }
        // Between two strokes the pad stays as it was, so turning round presses nothing extra.
        if (distance >= Lean) {
            this.#flat = false;
            this.#close(sidesOf(leanX, leanY));
        } else if (this.#flat) {
            this.#close([true, true, true, true]);
        }
        const limit = value => Math.max(-0.7, Math.min(0.7, value / reach));
        show(this.#element, limit(x), limit(y), leanX / Travel, leanY / Travel);
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.#lift();
    }

    // Lets go of everything at once, as when the game pauses or closes.
    release() {
        this.#lift();
        this.#leave();
    }

    updateKeys(keys) {
        if (this.#pointer !== null) return;
        for (const element of document.querySelectorAll('[data-finger-pad]')) {
            const x = Number(keys.has('ArrowRight')) - Number(keys.has('ArrowLeft'));
            const y = Number(keys.has('ArrowDown')) - Number(keys.has('ArrowUp'));
            element.toggleAttribute('data-active', keys.has('KeyV'));
            show(element, x * 0.4, y * 0.4, x, y);
            showSides(element, [x < 0, x > 0, y < 0, y > 0]);
        }
    }

    #lift() {
        const element = this.#element;
        const pointer = this.#pointer;
        if (pointer === null) return;
        this.#pointer = null;
        this.#close([false, false, false, false]);
        this.#element = null;
        element.removeAttribute('data-active');
        show(element, 0, 0, 0, 0);
        if (element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
        this.#withdrawal = setTimeout(() => this.#leave(), Withdrawal);
    }

    #enter() {
        clearTimeout(this.#withdrawal);
        if (!this.#inside) {
            this.#inside = true;
            this.#send(Contact, true);
        }
    }

    #leave() {
        clearTimeout(this.#withdrawal);
        if (this.#inside) {
            this.#inside = false;
            this.#send(Contact, false);
        }
    }

    #close(sides) {
        for (let side = 0; side < sides.length; side++) {
            if (sides[side] !== this.#closed[side]) this.#send(FirstDirection + side, sides[side]);
        }
        this.#closed = sides;
        showSides(this.#element, sides);
    }

    // Where the pointer is from the middle of the pad.
    #position(event) {
        const bounds = this.#element.getBoundingClientRect();
        return {
            x: event.clientX - bounds.left - bounds.width / 2,
            y: event.clientY - bounds.top - bounds.height / 2,
            reach: bounds.width / 2
        };
    }
}

// The contacts closed by a lean: one, or two between them.
function sidesOf(x, y) {
    const across = Math.abs(x) > Diagonal * Math.abs(y);
    const along = Math.abs(y) > Diagonal * Math.abs(x);
    return [across && x < 0, across && x > 0, along && y < 0, along && y > 0];
}

// The finger's place and the lean, both from -1 to 1.
function show(element, x, y, leanX, leanY) {
    element.style.setProperty('--finger-x', x.toFixed(3));
    element.style.setProperty('--finger-y', y.toFixed(3));
    element.style.setProperty('--lean-x', leanX.toFixed(3));
    element.style.setProperty('--lean-y', leanY.toFixed(3));
}

function showSides(element, sides) {
    element.dataset.sides = Sides.filter((_, side) => sides[side]).join(' ');
}
