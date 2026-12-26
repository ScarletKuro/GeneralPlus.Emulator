// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { InternetLink } from '../../src/GeneralPlus.Interface/wwwroot/js/internet-link.js';
import { encode } from '../../src/GeneralPlus.Interface/wwwroot/js/link-code.js';

const print = Array.from({ length: 32 }, () => 'A7').join(':');
const sdp = ['v=0', 'a=candidate:1 1 udp 2113937151 192.168.1.2 59064 typ host', 'a=ice-ufrag:abcd',
    'a=ice-pwd:0123456789abcdefghijklmn', `a=fingerprint:sha-256 ${print}`, 'a=setup:actpass', 'a=mid:0', ''].join('\r\n');

// A browser's connection, which takes in the other player's addresses and description only when the test lets it.
class Connection extends EventTarget {
    static last;
    iceGatheringState = 'new';
    connectionState = 'new';
    knocks = 0;
    addressTaken = Promise.resolve();
    descriptionTaken = Promise.resolve();
    channel = new EventTarget();

    constructor() {
        super();
        Connection.last = this;
        this.channel.close = () => { };
    }

    createDataChannel() { return this.channel; }
    async createOffer() { return { type: 'offer', sdp }; }
    async createAnswer() { return { type: 'answer', sdp }; }
    setRemoteDescription() { return this.descriptionTaken; }
    addIceCandidate() {
        this.knocks++;
        return this.addressTaken;
    }
    async setLocalDescription(description) {
        this.localDescription = description;
        this.iceGatheringState = 'complete';
        this.dispatchEvent(new Event('icegatheringstatechange'));
    }
    close() { }
}

function open(t) {
    t.mock.timers.enable({ apis: ['setTimeout', 'setInterval'] });
    globalThis.RTCPeerConnection = Connection;
    const reports = [];
    const link = new InternetLink(state => reports.push(state), () => { });
    return { link, reports, connection: Connection.last };
}

const settle = () => new Promise(resolve => setImmediate(resolve));

test('a link cancelled while it takes in addresses gives no reply and stays silent', async t => {
    const { link, reports, connection } = open(t);
    let release;
    connection.addressTaken = new Promise(resolve => release = resolve);
    const reply = assert.rejects(link.answer(encode({ type: 'offer', sdp })), /cancelled/);
    await settle();
    assert.equal(connection.knocks, 1);

    link.close();
    const before = reports.length;
    release();
    await reply;
    t.mock.timers.tick(11 * 60 * 1000);
    await settle();
    assert.equal(reports.length, before);
    assert.equal(connection.knocks, 1);
});

test('a link cancelled while it takes in the reply does not go on connecting', async t => {
    const { link, reports, connection } = open(t);
    await link.invite();
    let release;
    connection.descriptionTaken = new Promise(resolve => release = resolve);
    const accepted = assert.rejects(link.accept(encode({ type: 'answer', sdp })), /cancelled/);
    await settle();

    link.close();
    const before = reports.length;
    release();
    await accepted;
    connection.channel.dispatchEvent(new Event('open'));
    t.mock.timers.tick(60 * 1000);
    assert.equal(reports.length, before);
    assert.equal(connection.knocks, 0);
});

test('a link that opens while it takes in the reply stays open', async t => {
    const { link, reports, connection } = open(t);
    await link.invite();
    let release;
    connection.descriptionTaken = new Promise(resolve => release = resolve);
    const accepted = link.accept(encode({ type: 'answer', sdp }));
    await settle();

    // The joining player has been knocking, so the two can meet at once.
    connection.channel.dispatchEvent(new Event('open'));
    release();
    await accepted;
    t.mock.timers.tick(60 * 1000);
    assert.equal(reports.at(-1), 'Connected');
    link.close();
});

test('a joining player keeps knocking until the reply is used', async t => {
    const { link, reports, connection } = open(t);
    await link.answer(encode({ type: 'offer', sdp }));
    assert.equal(reports.at(-1), 'Searching');
    t.mock.timers.tick(30 * 1000);
    assert.equal(connection.knocks, 4);
    link.close();
});
