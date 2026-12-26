// SPDX-License-Identifier: GPL-2.0-or-later
import assert from 'node:assert/strict';
import test from 'node:test';
import { decode, encode } from '../../src/GeneralPlus.Interface/wwwroot/js/link-code.js';

const print = Array.from({ length: 32 }, (_, index) => (index * 7).toString(16).padStart(2, '0').toUpperCase()).join(':');
const sdp = [
    'v=0', 'o=- 46117 2 IN IP4 127.0.0.1', 's=-', 't=0 0', 'a=group:BUNDLE 0', 'm=application 59064 UDP/DTLS/SCTP webrtc-datachannel',
    'c=IN IP4 203.0.113.7', 'a=candidate:1 1 udp 2113937151 0a1b2c3d-0000.local 59064 typ host generation 0',
    'a=candidate:2 1 udp 1677729535 203.0.113.7 59064 typ srflx raddr 0.0.0.0 rport 0 generation 0',
    'a=candidate:3 1 tcp 1518280447 192.168.1.2 9 typ host tcptype active',
    'a=candidate:4 1 udp 2113937151 2001:db8::5 59065 typ host', 'a=ice-ufrag:aB+/', 'a=ice-pwd:0123456789abcdefghijklmn',
    `a=fingerprint:sha-256 ${print}`, 'a=setup:actpass', 'a=mid:0', 'a=sctp-port:5000', ''].join('\r\n');

test('a code carries who may connect and where', () => {
    const { description, candidates } = decode(encode({ type: 'offer', sdp }), 'offer');
    assert.equal(description.type, 'offer');
    for (const line of ['a=ice-ufrag:aB+/', 'a=ice-pwd:0123456789abcdefghijklmn', `a=fingerprint:sha-256 ${print}`, 'a=setup:actpass']) {
        assert.ok(description.sdp.includes(line + '\r\n'), line);
    }
    // Neither TCP, which data channels between browsers rarely use, nor anything twice.
    assert.deepEqual(candidates.map(candidate => candidate.split(' ').slice(4, 8).join(' ')),
        ['0a1b2c3d-0000.local 59064 typ host', '203.0.113.7 59064 typ srflx', '2001:db8::5 59065 typ host']);
    assert.ok(decode(encode({ type: 'answer', sdp }), 'answer').description.sdp.includes('a=setup:active\r\n'));
});

test('a code adds the address behind a hidden name when it is known', () => {
    const { candidates } = decode(encode({ type: 'offer', sdp }, '192.168.1.2'), 'offer');
    assert.deepEqual(candidates.map(candidate => candidate.split(' ')[4]),
        ['192.168.1.2', '0a1b2c3d-0000.local', '203.0.113.7', '2001:db8::5']);
});

test('a code survives being wrapped and quoted by a chat', () => {
    const code = encode({ type: 'offer', sdp });
    assert.match(code, /^[\w-]+$/);
    assert.deepEqual(decode(`  "${code.slice(0, 60)}\n${code.slice(60)}" `, 'offer'), decode(code, 'offer'));
});

test('a wrong code says what is wrong with it', () => {
    const invite = encode({ type: 'offer', sdp });
    const reply = encode({ type: 'answer', sdp });
    assert.throws(() => decode(reply, 'offer'), /reply code/);
    assert.throws(() => decode(invite, 'answer'), /invite code/);
    for (const damaged of [invite.slice(0, -5), invite.replace('GPI1', 'GPI2'), 'hello', '']) {
        assert.throws(() => decode(damaged, 'offer'), /incomplete|another version/);
    }
});

test('a code cannot add lines to the description', () => {
    const forged = encode({ type: 'offer', sdp: sdp.replace('0a1b2c3d-0000.local', 'x;y') });
    assert.throws(() => decode(forged, 'offer'), /unknown kind/);
});
