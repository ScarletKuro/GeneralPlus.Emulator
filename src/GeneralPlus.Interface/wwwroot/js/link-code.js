// SPDX-License-Identifier: GPL-2.0-or-later
// The codes two players exchange to link over the internet. A session description holds little
// that differs between two data channels: who may connect (ufrag, password and certificate
// fingerprint) and where (candidates). A code holds only that, short enough for any chat.

const Version = '1';
const Prefixes = { offer: 'GPI', answer: 'GPR' };
// A player's own address and the one the internet sees, over IPv4 and IPv6, for a few networks.
const MostCandidates = 12;

/**
 * The code for a complete session description. Browsers hide a device's own address behind a
 * .local name, which not every network can look up; a host that knows the address gives it.
 */
export function encode({ type, sdp }, ownAddress = null) {
    const value = name => new RegExp(`^a=${name}:(.+)$`, 'm').exec(sdp)?.[1].trim();
    const fingerprint = /^a=fingerprint:sha-256 ([0-9a-f:]+)/im.exec(sdp)?.[1];
    const ufrag = value('ice-ufrag');
    const password = value('ice-pwd');
    if (!fingerprint || !ufrag || !password || value('mid') !== '0') {
        throw new Error('This browser describes its connection in an unknown way.');
    }
    const candidates = [];
    for (const [, , address, port, kind] of sdp.matchAll(/^a=candidate:\S+ 1 (udp) \d+ (\S+) (\d+) typ (host|srflx)/gim)) {
        for (const known of ownAddress && address.endsWith('.local') ? [ownAddress, address] : [address]) {
            const text = `${kind[0]},${known},${port}`;
            if (!candidates.includes(text)) {
                candidates.push(text);
            }
        }
    }
    if (candidates.length === 0) {
        throw new Error('No network connection was found.');
    }
    const print = btoa(String.fromCharCode(...fingerprint.split(':').map(byte => parseInt(byte, 16))));
    const text = [ufrag, password, print, ...candidates.slice(0, MostCandidates)].join(' ');
    const body = Version + btoa(text).replaceAll('+', '-').replaceAll('/', '_').replaceAll('=', '');
    return Prefixes[type] + body + checksum(body);
}

/** The session description in a code of the expected type; throws with a message for the player. */
export function decode(code, type) {
    // Chats wrap and quote long texts.
    const text = code.replace(/[\s"'`<>]/g, '');
    const other = type === 'offer' ? 'answer' : 'offer';
    if (text.startsWith(Prefixes[other])) {
        throw new Error(type === 'offer'
            ? 'This is a reply code. Paste the invite code from the player who invites.'
            : 'This is an invite code. Paste the reply code the other player got for it.');
    }
    const body = text.slice(Prefixes[type].length, -2);
    if (!text.startsWith(Prefixes[type]) || checksum(body) !== text.slice(-2)) {
        throw new Error('The code is incomplete or is not a link code. Copy all of it.');
    }
    if (body[0] !== Version) {
        throw new Error('The other player uses another version of the emulator.');
    }
    const [ufrag, password, print, ...candidates] = atob(body.slice(1).replaceAll('-', '+').replaceAll('_', '/')).split(' ');
    const fingerprint = [...atob(print)].map(byte => byte.charCodeAt(0).toString(16).padStart(2, '0').toUpperCase()).join(':');
    const lines = candidates.slice(0, MostCandidates).map((candidate, index) => {
        const [, kind, address, port] = /^([hs]),([\w.:-]+),(\d{1,5})$/.exec(candidate)
            ?? fail('The code names an unknown kind of address.');
        const direct = kind === 'h';
        const priority = (direct ? 126 : 100) * 2 ** 24 + (65535 - index) * 256 + 255;
        return `candidate:${index + 1} 1 udp ${priority} ${address} ${port} typ ${direct ? 'host' : 'srflx raddr 0.0.0.0 rport 0'}`;
    });
    if (![ufrag, password].every(part => /^[\w+/-]{4,256}$/.test(part))) {
        fail('The code is damaged.');
    }
    const sdp = ['v=0', 'o=- 1 1 IN IP4 127.0.0.1', 's=-', 't=0 0', 'a=group:BUNDLE 0',
        'm=application 9 UDP/DTLS/SCTP webrtc-datachannel', 'c=IN IP4 0.0.0.0', 'a=mid:0',
        `a=ice-ufrag:${ufrag}`, `a=ice-pwd:${password}`, `a=fingerprint:sha-256 ${fingerprint}`,
        `a=setup:${type === 'offer' ? 'actpass' : 'active'}`, 'a=sctp-port:5000', 'a=max-message-size:65536', ''].join('\r\n');
    return { description: { type, sdp }, candidates: lines };
}

function fail(message) {
    throw new Error(message);
}

// Two characters that catch a code cut short or mistyped.
function checksum(text) {
    let sum = 0;
    for (const character of text) {
        sum = (sum * 31 + character.charCodeAt(0)) % 1296;
    }
    return sum.toString(36).padStart(2, '0');
}
