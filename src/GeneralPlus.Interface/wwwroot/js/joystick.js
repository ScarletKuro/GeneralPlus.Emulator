// SPDX-License-Identifier: GPL-2.0-or-later
const DirectionNames = ['left', 'right', 'up', 'down'];
const InitialRepeatDelay = 350;
const RepeatPressDuration = 100;
const RepeatReleaseDuration = 80;

// One captured thumb controls the stick; action buttons can use other pointers.
// Input transitions go through the page's normal source counting, so a held
// keyboard key and the joystick cannot release each other's input.
export class TouchJoystick {
    #sendInput;
    #resumeAudio;
    #element = null;
    #pointerId = null;
    #centerX = 0;
    #centerY = 0;
    #radius = 0;
    #firstInput = 4;
    #input = null;
    #down = false;
    #timer = null;
    #repeatEnabled = false;

    constructor(sendInput, resumeAudio) {
        this.#sendInput = sendInput;
        this.#resumeAudio = resumeAudio;
    }

    press(event) {
        const element = event.target.closest('[data-joystick]');
        if (!element) {
            return false;
        }
        event.preventDefault();
        if (event.button !== 0 || this.#pointerId !== null) {
            return true;
        }
        const bounds = element.getBoundingClientRect();
        this.#element = element;
        this.#pointerId = event.pointerId;
        this.#centerX = bounds.left + bounds.width / 2;
        this.#centerY = bounds.top + bounds.height / 2;
        this.#radius = bounds.width / 2;
        this.#firstInput = Number(element.dataset.firstInput);
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        this.move(event);
        this.#resumeAudio();
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointerId) {
            return;
        }
        const x = event.clientX - this.#centerX;
        const y = event.clientY - this.#centerY;
        const distance = Math.hypot(x, y);
        const travel = this.#radius * 0.42;
        const scale = distance > travel ? travel / distance : 1;
        this.#element.style.setProperty('--joystick-x', `${x * scale}px`);
        this.#element.style.setProperty('--joystick-y', `${y * scale}px`);

        // A smaller release zone prevents chatter at the edge of neutral.
        const deadZone = this.#radius * (this.#input === null ? 0.23 : 0.16);
        if (distance < deadZone) {
            this.#setDirection(null);
            return;
        }
        let direction = Math.abs(x) > Math.abs(y) ? (x < 0 ? 0 : 1) : (y < 0 ? 2 : 3);
        if (this.#input !== null) {
            const previous = this.#input - this.#firstInput;
            const components = [-x, x, -y, y];
            // Stay in the current sector until the new axis clearly wins.
            if (components[previous] > 0 && components[direction] < components[previous] * 1.3) {
                direction = previous;
            }
        }
        this.#setDirection(direction);
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointerId) {
            this.release();
        }
    }

    release() {
        const element = this.#element;
        const pointerId = this.#pointerId;
        this.#pointerId = null;
        this.#setDirection(null);
        if (element) {
            element.removeAttribute('data-active');
            element.style.removeProperty('--joystick-x');
            element.style.removeProperty('--joystick-y');
            if (pointerId !== null && element.hasPointerCapture(pointerId)) {
                element.releasePointerCapture(pointerId);
            }
        }
        this.#element = null;
    }

    setRepeatEnabled(enabled) {
        this.#repeatEnabled = enabled;
        this.#clearTimer();
        if (this.#input !== null) {
            this.#setDown(true);
            this.#scheduleRepeat();
        }
    }

    updateKeys(keys) {
        if (this.#pointerId !== null) {
            return;
        }
        const element = document.querySelector('[data-joystick]');
        if (!element) {
            return;
        }
        const x = Number(keys.has('ArrowRight')) - Number(keys.has('ArrowLeft'));
        const y = Number(keys.has('ArrowDown')) - Number(keys.has('ArrowUp'));
        const travel = element.getBoundingClientRect().width * 0.21;
        const scale = Math.hypot(x, y) || 1;
        element.style.setProperty('--joystick-x', `${x * travel / scale}px`);
        element.style.setProperty('--joystick-y', `${y * travel / scale}px`);
        element.toggleAttribute('data-active', x !== 0 || y !== 0);
    }

    #setDirection(direction) {
        const input = direction === null ? null : this.#firstInput + direction;
        if (input === this.#input) {
            return;
        }
        this.#clearTimer();
        this.#setDown(false);
        this.#input = input;
        if (direction === null) {
            this.#element?.removeAttribute('data-direction');
        } else {
            this.#element.dataset.direction = DirectionNames[direction];
            this.#setDown(true);
            this.#scheduleRepeat();
        }
    }

    #setDown(down) {
        if (this.#input !== null && this.#down !== down) {
            this.#sendInput(this.#input, down);
        }
        this.#down = down;
    }

    #scheduleRepeat() {
        if (this.#repeatEnabled) {
            this.#timer = setTimeout(() => this.#repeat(), InitialRepeatDelay);
        }
    }

    #repeat() {
        if (this.#input === null || !this.#repeatEnabled) {
            return;
        }
        this.#setDown(!this.#down);
        this.#timer = setTimeout(() => this.#repeat(), this.#down ? RepeatPressDuration : RepeatReleaseDuration);
    }

    #clearTimer() {
        clearTimeout(this.#timer);
        this.#timer = null;
    }
}
