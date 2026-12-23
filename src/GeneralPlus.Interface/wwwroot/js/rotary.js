// SPDX-License-Identifier: GPL-2.0-or-later
// The desktop app's RotaryGear.cs follows the same rules; change them together.
const FullTurn = 2 * Math.PI;
// How close to the indicator, in sectors, a dot clicks in. Until the next one does,
// the wheel can be turned back without having moved the game.
const Catch = 0.3;
// How far the wheel gives while a clicked-in dot is pulled at.
const Give = 0.25;
// The clicks are felt in full below the first speed and not at all above the second,
// in sectors a second.
const SlowSpeed = 2.5;
const FastSpeed = 7;
// Speed is measured over this long, so it falls to nothing when the hand holds still.
const SpeedWindow = 120;
// How quickly the wheel closes in on where it belongs, in milliseconds.
const FollowTime = 14;
const ClickTime = 45;

// The gear behind the wheel, in sectors: takes the hand's movement, counts whole clicks
// and says where the wheel is drawn. It always comes to rest on a click.
export class RotaryGear {
    #hand = 0;
    #movements = [];

    detent = 0;
    shown = 0;
    held = false;

    grab() {
        this.held = true;
        this.#hand = this.detent;
        this.#movements = [];
    }

    // Returns the clicks this movement made.
    turn(sectors, time) {
        this.#hand += sectors;
        this.#movements.push({ sectors, time });
        const before = this.detent;
        while (this.#hand >= this.detent + 1 - Catch) this.detent++;
        while (this.#hand <= this.detent - 1 + Catch) this.detent--;
        return this.detent - before;
    }

    // Lets go: the wheel rolls on to the nearest dot. Returns the click that makes, if any.
    release() {
        if (!this.held) return 0;
        this.held = false;
        const before = this.detent;
        this.detent = Math.round(this.#hand);
        return this.detent - before;
    }

    // Clicks round without the hand, for the keys.
    click(detents) {
        if (!this.held) this.detent += detents;
    }

    // Moves the drawn wheel on by this many milliseconds; false once it has come to rest.
    advance(elapsed, time) {
        const grip = this.held ? this.#grip(time) : 1;
        const away = this.#hand - this.detent;
        const clicked = Math.abs(away) < Catch ? this.detent + away * Give : this.#hand;
        const target = this.held ? this.#hand + (clicked - this.#hand) * grip : this.detent;
        const pace = FollowTime + (ClickTime - FollowTime) * grip;
        this.shown += (target - this.shown) * (1 - Math.exp(-elapsed / pace));
        if (this.held) return true;
        if (Math.abs(target - this.shown) > 0.001) return true;
        this.shown = target;
        return false;
    }

    #grip(time) {
        this.#movements = this.#movements.filter(movement => time - movement.time <= SpeedWindow);
        const travelled = this.#movements.reduce((sum, movement) => sum + movement.sectors, 0);
        const speed = Math.abs(travelled) * 1000 / SpeedWindow;
        return Math.max(0, Math.min(1, (FastSpeed - speed) / (FastSpeed - SlowSpeed)));
    }
}

export class RotaryWheel {
    #send;
    #element = null;
    #pointer = null;
    #angle = null;
    #centerX = 0;
    #centerY = 0;
    #radius = 0;
    #gears = new WeakMap();
    #moving = new Map();
    #frame = null;
    #lastFrame = 0;
    #direction = 0;
    #repeat = null;

    // Calls send with whole clicks, clockwise positive.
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
        // The ring is drawn a little low in its square, under the indicator.
        this.#centerY = bounds.top + bounds.height * 62 / 120;
        this.#radius = bounds.width / 2;
        this.#angle = this.#pointAngle(event);
        this.#gear(element).grab();
        element.setPointerCapture(event.pointerId);
        element.toggleAttribute('data-active', true);
        this.#animate(element);
        return true;
    }

    move(event) {
        if (event.pointerId !== this.#pointer) return;
        const angle = this.#pointAngle(event);
        const previous = this.#angle;
        this.#angle = angle;
        if (angle === null || previous === null) return;
        let delta = angle - previous;
        if (delta > Math.PI) delta -= FullTurn;
        if (delta < -Math.PI) delta += FullTurn;
        const sectors = Number(this.#element.dataset.sectors);
        this.#click(this.#gear(this.#element).turn(delta * sectors / FullTurn, event.timeStamp));
    }

    releasePointer(event) {
        if (event.pointerId === this.#pointer) this.release();
    }

    release() {
        this.hold(0);
        const element = this.#element;
        const pointer = this.#pointer;
        this.#pointer = null;
        this.#angle = null;
        this.#element = null;
        if (element) {
            this.#click(this.#gear(element).release());
            element.removeAttribute('data-active');
            if (pointer !== null && element.hasPointerCapture(pointer)) element.releasePointerCapture(pointer);
        }
    }

    // Shows a held turning key or button. The device turns itself: one click for the press,
    // then more at its own pace after twice as long.
    hold(direction) {
        if (direction === this.#direction) return;
        this.#direction = direction;
        clearTimeout(this.#repeat);
        const element = direction === 0 ? null : document.querySelector('[data-rotary]');
        if (!element) return;
        const interval = 1000 / Number(element.dataset.clicksPerSecond);
        const click = wait => {
            this.#gear(element).click(direction);
            this.#animate(element);
            this.#repeat = setTimeout(() => click(interval), wait);
        };
        click(2 * interval);
    }

    #click(detents) {
        if (detents !== 0) this.#send(detents);
    }

    #gear(element) {
        let gear = this.#gears.get(element);
        if (!gear) {
            gear = new RotaryGear();
            this.#gears.set(element, gear);
        }
        return gear;
    }

    #animate(element) {
        this.#moving.set(element, this.#gear(element));
        if (this.#frame === null) {
            this.#lastFrame = performance.now();
            this.#frame = requestAnimationFrame(time => this.#draw(time));
        }
    }

    #draw(time) {
        const elapsed = Math.max(0, Math.min(50, time - this.#lastFrame));
        this.#lastFrame = time;
        for (const [element, gear] of this.#moving) {
            const moving = gear.advance(elapsed, time);
            const turned = gear.shown / Number(element.dataset.sectors);
            element.style.setProperty('--rotary-angle', `${(turned % 1) * 360}deg`);
            element.toggleAttribute('data-clicked', Math.abs(gear.shown - gear.detent) < 0.1);
            if (!moving) this.#moving.delete(element);
        }
        this.#frame = this.#moving.size === 0 ? null : requestAnimationFrame(next => this.#draw(next));
    }

    #pointAngle(event) {
        const x = event.clientX - this.#centerX;
        const y = event.clientY - this.#centerY;
        return Math.hypot(x, y) < this.#radius * 0.22 ? null : Math.atan2(y, x);
    }
}
