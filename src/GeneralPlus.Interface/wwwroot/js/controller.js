// SPDX-License-Identifier: GPL-2.0-or-later
// Game controllers. The browser has no events for their buttons, so they are read before every
// picture while one is connected. Several act as one: any of them can hold a button.

const Resting = [0, 0, 0, 0, 0];

/** Reports what is held whenever it changes, and whether any controller is connected. */
export class ControllerReader {
    #report;
    #reportConnected;
    #reading = false;
    #last = Resting;

    constructor(report, reportConnected) {
        this.#report = report;
        this.#reportConnected = reportConnected;
    }

    /** Begins reading when a controller is there, as after 'gamepadconnected'. */
    connect() {
        if (!this.#reading && connected().length !== 0) {
            this.#reading = true;
            this.#reportConnected(true);
            requestAnimationFrame(() => this.#read());
        }
    }

    /** Lets go of everything until the controller changes again. */
    release() {
        this.#send(Resting);
    }

    #read() {
        const controllers = connected();
        if (controllers.length === 0) {
            this.#reading = false;
            this.release();
            this.#reportConnected(false);
            return;
        }
        // The dialogs are the keyboard's and the pointer's; a page in the background does not play.
        const playing = document.hasFocus() && !document.querySelector('dialog[open]');
        this.#send(playing ? held(controllers) : Resting);
        requestAnimationFrame(() => this.#read());
    }

    #send(state) {
        if (state.some((value, index) => value !== this.#last[index])) {
            this.#last = state;
            this.#report(...state);
        }
    }
}

// Only controllers whose buttons the browser knows: on others any button could be anything.
function connected() {
    return [...navigator.getGamepads()].filter(pad => pad?.connected && pad.mapping === 'standard');
}

// A bit for each button, then both sticks in steps of a tenth, as a resting stick trembles.
function held(controllers) {
    let buttons = 0;
    const axes = [0, 0, 0, 0];
    for (const pad of controllers) {
        pad.buttons.slice(0, 16).forEach((button, index) => {
            buttons |= button.pressed ? 1 << index : 0;
        });
        for (let axis = 0; axis < axes.length; axis++) {
            const value = Math.round((pad.axes[axis] ?? 0) * 10) / 10;
            if (Math.abs(value) > Math.abs(axes[axis])) {
                axes[axis] = value;
            }
        }
    }
    return [buttons, ...axes];
}
