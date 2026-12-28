// SPDX-License-Identifier: GPL-2.0-or-later
export function motionActivity(rotation, acceleration) {
    if (!Number.isFinite(rotation) || !Number.isFinite(acceleration)) return 0;
    const level = Math.max((Math.abs(rotation) - 15) / 205, (Math.abs(acceleration) - 1.2) / 8.8);
    return Math.round(Math.max(0, Math.min(1, level)) * 20) * 50;
}

function vector(value, names) {
    if (!value || !names.some(name => Number.isFinite(value[name]))) return null;
    return names.map(name => Number.isFinite(value[name]) ? value[name] : 0);
}

async function alreadyGranted(env) {
    try {
        const sensors = ['accelerometer', 'gyroscope'];
        const access = await Promise.all(sensors.map(name => env.navigator.permissions.query({ name })));
        return access.every(status => status.state === 'granted');
    } catch {
        return false; // This browser does not tell.
    }
}

// One reading along the sides of the screen as the page is shown: acceleration with gravity in
// milli-g (a phone at rest reads 1000 upwards) and rotation in degrees per second, each to the
// right, to the top and out of the screen. The sensors report along the phone's own sides.
export function phoneReading(acceleration, rotation, screenAngle) {
    const angle = screenAngle * Math.PI / 180;
    const cosine = Math.cos(angle), sine = Math.sin(angle);
    const onScreen = ([x, y, z], scale) => [x * cosine - y * sine, x * sine + y * cosine, z].map(value => Math.round(value * scale));
    return [...onScreen(acceleration, 1000 / 9.80665), ...onScreen(rotation, 1)];
}

// Safari has reported acceleration with the opposite sign to other browsers. Nobody starts to play
// looking at a screen that faces down with its top down, so the first reading tells.
function isSafariOnTouch(env) {
    const navigator = env.navigator;
    return /iPhone|iPad|iPod/.test(navigator?.userAgent ?? '')
        || /Macintosh/.test(navigator?.userAgent ?? '') && navigator.maxTouchPoints > 1;
}

// How many milliseconds a reading's rotation may stand for; browsers send many readings in that time.
const LongestTurn = 300;

export class DeviceMotionSource {
    #environment;
    #send;
    #gravity = null;
    #lastValue = -1;
    #listener = null;
    #timer = null;
    #stale = null;
    #resolve = null;
    #generation = 0;
    #sendReading;
    #following = false;
    #lastReadingAt = null;
    #sign = null;
    #lockScreen = null;

    constructor(send, sendReading, environment = window) {
        this.#send = send;
        this.#sendReading = sendReading;
        this.#environment = environment;
    }

    async enable(requestPermission, following = false) {
        this.stop();
        const generation = this.#generation;
        const env = this.#environment;
        if (!env.isSecureContext || !env.DeviceMotionEvent) return 0;
        if (typeof env.DeviceMotionEvent.requestPermission === 'function') {
            // Without a tap to answer, use access given before but never prompt for it.
            if (!requestPermission && !await alreadyGranted(env)) return 1;
            try {
                if (await env.DeviceMotionEvent.requestPermission() !== 'granted') return 0;
            } catch { return 0; }
        }
        if (generation !== this.#generation) return 0;
        this.#following = following;
        if (following) this.#keepPicture();
        return new Promise(resolve => {
            this.#resolve = resolve;
            this.#listener = event => this.#reading(event);
            env.addEventListener('devicemotion', this.#listener);
            this.#timer = env.setTimeout(() => this.stop(), 1500);
        });
    }

    stop() {
        this.#generation++;
        const env = this.#environment;
        if (this.#listener) env.removeEventListener('devicemotion', this.#listener);
        env.clearTimeout(this.#timer);
        env.clearTimeout(this.#stale);
        this.#listener = null;
        this.#gravity = null;
        this.#resolve?.(0);
        this.#resolve = null;
        this.#output(0);
        if (this.#following) {
            this.#following = false;
            this.#lastReadingAt = null;
            this.#sign = null;
            env.document?.removeEventListener?.('fullscreenchange', this.#lockScreen);
            env.screen?.orientation?.unlock?.();
            this.#sendReading(null);
        }
    }

    // The picture must not turn with the phone. Most browsers can only hold it in fullscreen.
    #keepPicture() {
        const env = this.#environment;
        this.#lockScreen = () => {
            const orientation = env.screen?.orientation;
            try {
                orientation?.lock?.(orientation.type)?.catch(() => {});
            } catch { /* The player can lock the phone's own rotation. */ }
        };
        env.document?.addEventListener?.('fullscreenchange', this.#lockScreen);
        this.#lockScreen();
    }

    #follow(event) {
        const env = this.#environment;
        const measured = vector(event.accelerationIncludingGravity, ['x', 'y', 'z']);
        if (!measured) return false;
        const rotation = vector(event.rotationRate, ['alpha', 'beta', 'gamma']) ?? [0, 0, 0];
        const angle = env.screen?.orientation?.angle ?? env.orientation ?? 0;
        let reading = phoneReading(measured, rotation, angle);
        this.#sign ??= isSafariOnTouch(env) && reading[1] + reading[2] < 0 ? -1 : 1;
        if (this.#sign < 0) reading = phoneReading(measured.map(value => -value), rotation, angle);
        const now = event.timeStamp ?? 0;
        const elapsed = this.#lastReadingAt === null ? 0 : Math.round(Math.max(0, Math.min(1000, now - this.#lastReadingAt)));
        this.#lastReadingAt = now;
        // After a gap, as when the page was hidden, nobody knows how the phone turned meanwhile.
        if (elapsed > LongestTurn) reading = [...reading.slice(0, 3), 0, 0, 0];
        this.#sendReading([...reading, elapsed]);
        return true;
    }

    reset() {
        this.#gravity = null;
        this.#lastValue = -1;
        this.#output(0);
    }

    #output(value) {
        if (value !== this.#lastValue) {
            this.#lastValue = value;
            this.#send(value);
        }
    }

    #reading(event) {
        const env = this.#environment;
        if (env.document?.visibilityState === 'hidden') {
            this.#gravity = null;
            this.#output(0);
            return;
        }
        if (this.#following) {
            if (this.#follow(event)) {
                env.clearTimeout(this.#timer);
                this.#resolve?.(2);
                this.#resolve = null;
            }
            return;
        }
        const rotation = vector(event.rotationRate, ['alpha', 'beta', 'gamma']);
        let acceleration = vector(event.acceleration, ['x', 'y', 'z']);
        const includingGravity = vector(event.accelerationIncludingGravity, ['x', 'y', 'z']);
        if (!rotation && !acceleration && !includingGravity) return;
        if (!acceleration && includingGravity) {
            this.#gravity ??= [...includingGravity];
            this.#gravity = this.#gravity.map((old, i) => old * .8 + includingGravity[i] * .2);
            acceleration = includingGravity.map((value, i) => value - this.#gravity[i]);
        }
        env.clearTimeout(this.#timer);
        this.#resolve?.(2);
        this.#resolve = null;
        this.#output(motionActivity(Math.hypot(...(rotation ?? [0])), Math.hypot(...(acceleration ?? [0]))));
        env.clearTimeout(this.#stale);
        this.#stale = env.setTimeout(() => { this.#gravity = null; this.#output(0); }, 300);
    }
}
