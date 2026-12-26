// SPDX-License-Identifier: GPL-2.0-or-later
// Links two players over the internet with WebRTC and no server of ours. One player's invite code
// and the other's reply code, sent through any chat, take the place of a signalling server; link
// data then goes straight between the two.
import { decode, encode } from './link-code.js';

// Public servers that tell each side the address the internet sees it at. They get no link data.
const AddressServers = [{ urls: ['stun:stun.l.google.com:19302', 'stun:stun.cloudflare.com:3478'] }];
// An address server that does not answer must not hold up the code.
const GatheringMilliseconds = 5000;
// Once both codes are in, how long the two may take to find each other.
const ConnectingMilliseconds = 30000;
// How long the joining player waits for the reply to be pasted, and how often it knocks meanwhile:
// routers let the other player in only after a recent knock, and a browser gives up on an address
// that stays silent for 15 seconds.
const WaitingMilliseconds = 10 * 60 * 1000;
const KnockMilliseconds = 10000;

/**
 * One link. `report(state, message)` gives its progress, with the names of LinkState, and
 * `receive(bytes)` a packet from the other player. `ownAddress` is the device's address on its
 * own network, where the host can tell it.
 */
export class InternetLink {
    #report;
    #receive;
    #ownAddress;
    #connection;
    #channel;
    #closed = false;
    #connected = false;
    #deadline = 0;
    #knocking = 0;
    #knocks = 0;

    constructor(report, receive, ownAddress = null, servers = AddressServers) {
        this.#report = report;
        this.#receive = receive;
        this.#ownAddress = ownAddress;
        this.#connection = new RTCPeerConnection({ iceServers: servers });
        this.#connection.addEventListener('connectionstatechange', () => {
            if (this.#connected && this.#connection.connectionState === 'failed') {
                this.#fail('The connection to the other player was lost.');
            }
        });
    }

    /** Starts a link; gives the invite code for the other player. */
    invite() {
        return this.#start(async () => {
            this.#report('Hosting', 'Preparing an invite…');
            this.#use(this.#connection.createDataChannel('link'));
            const code = await this.#describe(await this.#connection.createOffer());
            this.#report('Hosting', 'Send the invite code, then paste the reply.');
            return code;
        });
    }

    /** Takes an invite code; gives the reply code for the player who sent it. */
    answer(code) {
        return this.#start(async () => {
            const { description, candidates } = decode(code, 'offer');
            this.#report('Searching', 'Preparing the reply…');
            this.#connection.addEventListener('datachannel', event => this.#use(event.channel));
            await this.#connection.setRemoteDescription(description);
            const reply = await this.#describe(await this.#connection.createAnswer());
            await this.#knock(candidates);
            this.#requireOpen();
            this.#knocking = setInterval(() => this.#knock(candidates), KnockMilliseconds);
            this.#limit(WaitingMilliseconds, 'The other player did not connect. Ask for a new invite code.');
            this.#report('Searching', 'Send the reply code back. The link opens once it is pasted.');
            return reply;
        });
    }

    /** Takes the reply code for this link's invite. */
    async accept(code) {
        const { description, candidates } = decode(code, 'answer');
        await this.#connection.setRemoteDescription(description);
        this.#requireOpen();
        if (this.#connected) {
            // The joining player's knocks can open the link before this step ends.
            return;
        }
        this.#report('Hosting', 'Connecting…');
        this.#limit(ConnectingMilliseconds, 'No direct connection was possible. Some mobile and office networks do not allow one; try another network.');
        await this.#knock(candidates);
    }

    send(bytes) {
        if (this.#connected && this.#channel.readyState === 'open') {
            this.#channel.send(bytes);
        }
    }

    close() {
        this.#closed = true;
        this.#connected = false;
        clearInterval(this.#knocking);
        clearTimeout(this.#deadline);
        this.#channel?.close();
        this.#connection.close();
    }

    // A link that cannot start is over; one the player ended has been replaced or reported already.
    async #start(step) {
        try {
            return await step();
        } catch (error) {
            if (!this.#closed) {
                this.close();
                this.#report('Off', 'Not linked.');
            }
            throw error;
        }
    }

    // The code for this side, once its addresses are known.
    async #describe(description) {
        const gathered = new Promise(resolve => {
            this.#connection.addEventListener('icegatheringstatechange', () => {
                if (this.#connection.iceGatheringState === 'complete') {
                    resolve();
                }
            });
            setTimeout(resolve, GatheringMilliseconds);
        });
        await this.#connection.setLocalDescription(description);
        await gathered;
        this.#requireOpen();
        return encode(this.#connection.localDescription, this.#ownAddress);
    }

    // The player may have ended the link while a step waited for the browser.
    #requireOpen() {
        if (this.#closed) {
            throw new Error('The link was cancelled.');
        }
    }

    async #knock(candidates) {
        this.#knocks++;
        for (const candidate of candidates) {
            try {
                // A browser ignores a candidate it knows; a new foundation makes it another one.
                const renewed = candidate.replace(/^candidate:\d+/, name => `${name}${this.#knocks}`);
                await this.#connection.addIceCandidate({ candidate: renewed, sdpMid: '0' });
            } catch {
                // An address this side cannot use, such as IPv6 without it; another may work.
            }
        }
    }

    #use(channel) {
        this.#channel = channel;
        channel.binaryType = 'arraybuffer';
        channel.addEventListener('open', () => {
            if (this.#closed) {
                return;
            }
            clearInterval(this.#knocking);
            clearTimeout(this.#deadline);
            this.#connected = true;
            this.#report('Connected', "Linked. Start the game's link on both devices.");
        });
        channel.addEventListener('message', event => this.#receive(new Uint8Array(event.data)));
        channel.addEventListener('close', () => this.#fail('The other player disconnected.'));
    }

    #limit(milliseconds, message) {
        clearTimeout(this.#deadline);
        this.#deadline = setTimeout(() => this.#fail(message), milliseconds);
    }

    #fail(message) {
        if (!this.#closed) {
            this.close();
            this.#report('Failed', message);
        }
    }
}

/** A link whose progress and packets go to a .NET object. */
export function createLink(callbacks, ownAddress) {
    return new InternetLink(
        (state, message) => callbacks.invokeMethodAsync('Report', state, message),
        bytes => callbacks.invokeMethodAsync('Receive', bytes),
        ownAddress);
}
