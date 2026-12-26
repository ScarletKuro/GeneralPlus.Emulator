// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { LinkMailbox } from '../../src/GeneralPlus.Web/wwwroot/js/link-mailbox.js';

function read(buffer) {
    const view = new DataView(buffer);
    const packets = [];
    for (let at = 4; at < buffer.byteLength;) {
        const length = view.getUint16(at, true);
        packets.push([...new Uint8Array(buffer, at + 2, length)]);
        at += 2 + length;
    }
    return { last: view.getUint32(0, true), packets };
}

test('a waiting worker gets the next packet at once, and only once', () => {
    const mailbox = new LinkMailbox();
    const answers = [];
    mailbox.wait(0, answer => answers.push(read(answer)));
    assert.equal(answers.length, 0);

    assert.equal(mailbox.add(Uint8Array.of(1, 2)), 1);
    assert.equal(mailbox.add(Uint8Array.of(3)), 2);
    assert.deepEqual(answers, [{ last: 1, packets: [[1, 2]] }]);
});

test('a wait returns the packets whose messages the worker has not read, in order', () => {
    const mailbox = new LinkMailbox();
    for (const value of [1, 2, 3, 4]) {
        mailbox.add(Uint8Array.of(value));
    }
    mailbox.received(1);

    let answer = null;
    mailbox.wait(2, packets => answer = read(packets));

    assert.deepEqual(answer, { last: 4, packets: [[3], [4]] });
});

test('a packet that arrives after a wait gave up is not lost', () => {
    const mailbox = new LinkMailbox();
    mailbox.wait(0, () => { }); // The service worker stopped listening at its limit.
    mailbox.add(Uint8Array.of(7));

    let answer = null;
    mailbox.wait(0, packets => answer = read(packets));

    assert.deepEqual(answer, { last: 1, packets: [[7]] });
});

test('a packet stays intact when the message moves its bytes to the worker', () => {
    const mailbox = new LinkMailbox();
    const bytes = Uint8Array.of(5, 6);
    mailbox.add(bytes);
    structuredClone(bytes, { transfer: [bytes.buffer] });

    let answer = null;
    mailbox.wait(0, packets => answer = read(packets));

    assert.deepEqual(answer.packets, [[5, 6]]);
});
