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

    constructor(send, environment = window) {
        this.#send = send;
        this.#environment = environment;
    }

    async enable(requestPermission) {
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
