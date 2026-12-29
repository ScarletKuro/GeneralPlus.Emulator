// SPDX-License-Identifier: GPL-2.0-or-later
// Where between the two buttons, from the centre of one to the other's, the second goes down,
// and how far back the thumb rolls to let it up again: it must not flutter in between.
const Enter = 0.5;
const Leave = 0.38;
// How far beside that line the thumb may be, as a part of the second button's width.
const Beside = 0.75;

// A thumb that holds a button marked data-slide-to can slide onto the button with that input
// and press it too, without letting go of the first. Sliding back lets only the second up.
export class ButtonSlide {
    #hold;
    #slides = new Map();

    // Calls hold with the second button and whether it is down.
    constructor(hold) {
        this.#hold = hold;
    }

    press(button, event) {
        const input = button.dataset.slideTo;
        const second = input === undefined ? null : document.querySelector(`.action-button[data-input="${input}"]`);
        if (second) {
            this.#slides.set(event.pointerId, { first: button, second, down: false });
        }
    }

    move(event) {
        const slide = this.#slides.get(event.pointerId);
        if (slide) {
            this.#set(slide, reaches(slide, event));
        }
    }

    releasePointer(event) {
        const slide = this.#slides.get(event.pointerId);
        if (slide) {
            this.#slides.delete(event.pointerId);
            this.#set(slide, false);
        }
    }

    release() {
        for (const pointerId of [...this.#slides.keys()]) {
            this.releasePointer({ pointerId });
        }
    }

    // Whether a thumb has slid onto the button.
    holds(button) {
        return [...this.#slides.values()].some(slide => slide.down && slide.second === button);
    }

    #set(slide, down) {
        if (down !== slide.down) {
            slide.down = down;
            this.#hold(slide.second, down);
        }
    }
}

function reaches({ first, second, down }, event) {
    const from = centre(first);
    const to = centre(second);
    const x = to.x - from.x;
    const y = to.y - from.y;
    const distance = Math.hypot(x, y);
    const along = ((event.clientX - from.x) * x + (event.clientY - from.y) * y) / distance;
    const beside = Math.abs((event.clientX - from.x) * y - (event.clientY - from.y) * x) / distance;
    return along >= distance * (down ? Leave : Enter) && beside <= to.width * Beside;
}

function centre(button) {
    const { left, top, width, height } = button.getBoundingClientRect();
    return { x: left + width / 2, y: top + height / 2, width };
}
