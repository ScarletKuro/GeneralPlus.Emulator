// SPDX-License-Identifier: GPL-2.0-or-later
// Plays the emulator's mono audio on the browser's audio thread. The worker
// sends each emulated frame's samples over a port; they wait in a ring
// buffer until the audio thread asks for them.

const Capacity = 16384;
// Start or restart playing once 60 ms are queued.
const StartLevel = 2880;
// More than 200 ms queued means the emulator ran ahead of the audio clock;
// drop back to the start level instead of letting latency grow.
const MaximumLevel = 9600;

class EmulatorAudioProcessor extends AudioWorkletProcessor {
    constructor() {
        super();
        this.buffer = new Float32Array(Capacity);
        this.read = 0;
        this.count = 0;
        this.playing = false;
        this.port.onmessage = event => {
            event.data.port.onmessage = message => this.push(message.data);
        };
    }

    push(samples) {
        for (let index = 0; index < samples.length; index++) {
            if (this.count === Capacity) {
                this.read = (this.read + 1) % Capacity;
                this.count--;
            }
            this.buffer[(this.read + this.count) % Capacity] = samples[index];
            this.count++;
        }
        if (this.count > MaximumLevel) {
            this.read = (this.read + this.count - StartLevel) % Capacity;
            this.count = StartLevel;
        }
    }

    process(inputs, outputs) {
        const output = outputs[0][0];
        if (!this.playing && this.count >= StartLevel) {
            this.playing = true;
        }
        if (!this.playing) {
            return true;
        }
        for (let index = 0; index < output.length; index++) {
            if (this.count === 0) {
                // Underrun: the rest stays silent until the buffer refills.
                this.playing = false;
                break;
            }
            output[index] = this.buffer[this.read];
            this.read = (this.read + 1) % Capacity;
            this.count--;
        }
        return true;
    }
}

registerProcessor('emulator-audio', EmulatorAudioProcessor);
