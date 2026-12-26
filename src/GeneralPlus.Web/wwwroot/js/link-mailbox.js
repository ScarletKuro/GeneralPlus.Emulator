// SPDX-License-Identifier: GPL-2.0-or-later
// Keeps the link packets the emulation worker may not have seen yet. Each packet goes to the
// worker as a message, which it reads between frames; a worker that waits inside a frame asks
// for the packets here instead (link-waiter.js), and their numbers tell it which it already has.

export class LinkMailbox {
    #packets = [];
    #last = 0;
    #waiting = null;

    id = crypto.randomUUID();

    // Number a packet from the other player, and hand it over at once if the worker waits.
    add(bytes) {
        const number = ++this.#last;
        this.#packets.push({ number, bytes: bytes.slice() });
        if (this.#waiting !== null) {
            const reply = this.#waiting;
            this.#waiting = null;
            reply(this.#collect());
        }
        return number;
    }

    // The worker has every packet up to this number.
    received(number) {
        while (this.#packets.length > 0 && this.#packets[0].number <= number) {
            this.#packets.shift();
        }
    }

    // Reply with the packets after a number, as soon as there are any.
    wait(after, reply) {
        this.received(after);
        if (this.#packets.length > 0) {
            this.#waiting = null;
            reply(this.#collect());
        } else {
            this.#waiting = reply;
        }
    }

    // An answer without packets, which shows that waiting works.
    static get empty() {
        return new ArrayBuffer(4);
    }

    // The last packet's number, then each packet after its 16-bit length.
    #collect() {
        const size = this.#packets.reduce((total, { bytes }) => total + 2 + bytes.length, 4);
        const all = new Uint8Array(size);
        const view = new DataView(all.buffer);
        view.setUint32(0, this.#last, true);
        let at = 4;
        for (const { bytes } of this.#packets) {
            view.setUint16(at, bytes.length, true);
            all.set(bytes, at + 2);
            at += 2 + bytes.length;
        }
        return all.buffer;
    }
}
