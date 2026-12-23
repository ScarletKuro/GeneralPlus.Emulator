// SPDX-License-Identifier: GPL-2.0-or-later
// Pointer travel, for a picture 120 wide, at which a contact closes and, coming back, opens again.
// Pushing takes more, so that stirring in an arc does not push.
const Lean = { close: 14, open: 8 };
const Push = { close: 26, open: 16 };
const FullLean = 36;
const Degrees = 24;
const Depth = 16;

// A straw that leans the way it is dragged, goes down when dragged down and stands up again when let go.
export class Straw {
    #send;
    #element = null;
    #pointer = null;
    #start = null;
    #side = null;
    #pushed = false;

    constructor(send) { this.#send = send; }

    press(event) {
        const element = event.target.closest('[data-straw]');
        if (!element) return false;
        event.preventDefault();
        if (event.button !== 0 || this.#pointer !== null) return true;
        this.#element = element;
        this.#pointer = event.pointerId;
        this.#start = { x: event.clientX, y: event.clientY };
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const scale = 120 / this.#element.getBoundingClientRect().width;
        const x = (event.clientX - this.#start.x) * scale;
        const y = (event.clientY - this.#start.y) * scale;
        const side = x < 0 ? 4 : 5;
        const leans = Math.abs(x) >= (side === this.#side ? Lean.open : Lean.close);
        this.#lean(leans ? side : null);
        this.#push(this.#pushed ? y >= Push.open : y >= Push.close && y > Math.abs(x));
        draw(this.#element, Math.max(-1, Math.min(1, x / FullLean)), Math.max(0, Math.min(1, y / Push.close)));
        show(this.#element, this.#side !== null, this.#pushed);
    }

    #lean(side) {
        if (side === this.#side) return;
        if (this.#side !== null) this.#send(this.#side, false);
        this.#side = side;
        if (side !== null) this.#send(side, true);
    }

    #push(down) {
        if (down === this.#pushed) return;
        this.#pushed = down;
        this.#send(7, down);
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        const pointer = this.#pointer;
        this.#pointer = null;
        this.#lean(null);
        this.#push(false);
        if (this.#element) {
            draw(this.#element, 0, 0);
            show(this.#element, false, false);
            this.#element.removeAttribute('data-active');
            if (pointer !== null && this.#element.hasPointerCapture(pointer)) this.#element.releasePointerCapture(pointer);
        }
        this.#element = null;
    }

    updateKeys(keys) {
        if (this.#pointer !== null) return;
        for (const element of document.querySelectorAll('[data-straw]')) {
            const side = Number(keys.has('ArrowRight')) - Number(keys.has('ArrowLeft'));
            const pushed = keys.has('ArrowDown');
            draw(element, side, Number(pushed));
            show(element, side !== 0, pushed);
        }
    }
}

// Leans the straw by -1 to 1 and pushes it by 0 to 1.
function draw(element, lean, depth) {
    element.style.setProperty('--straw-angle', `${lean * Degrees}deg`);
    element.style.setProperty('--straw-depth', `${depth * Depth}px`);
}

function show(element, stirring, pushed) {
    element.toggleAttribute('data-stirring', stirring);
    element.toggleAttribute('data-pushed', pushed);
}
