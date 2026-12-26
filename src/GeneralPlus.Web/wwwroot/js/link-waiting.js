// SPDX-License-Identifier: GPL-2.0-or-later
// Lets the emulation worker wait for link packets: installs the service worker that answers its
// blocking requests (link-waiter.js) and passes those requests to the link's mailbox.

import { LinkMailbox } from './link-mailbox.js';

const Attempts = 20;
const AttemptMilliseconds = 100;

let mailbox = null;
let listening = false;

export function canWait() {
    return globalThis.isSecureContext === true && 'serviceWorker' in navigator;
}

// Whose packets the worker may ask for; null when the link has closed.
export function useMailbox(newMailbox) {
    mailbox = newMailbox;
}

export function waitAddress(id) {
    return new URL(`link-wait/${id}`, document.baseURI).href;
}

// Install the service worker and make sure that it answers the emulation worker, which probe asks to try.
export async function prepareWaiting(probe) {
    const controlledBefore = navigator.serviceWorker.controller !== null;
    listen();
    try {
        await navigator.serviceWorker.register(new URL('link-waiter.js', document.baseURI));
        await navigator.serviceWorker.ready;
    } catch (error) {
        console.error('The link service worker could not start:', error);
        throw new Error('This browser does not allow this game to link. Private windows often prevent it; the Android and desktop apps can link it.');
    }
    // It takes over running pages and workers a moment after it starts.
    for (let attempt = 0; attempt < Attempts; attempt++) {
        if (await probe()) {
            return;
        }
        await new Promise(resolve => setTimeout(resolve, AttemptMilliseconds));
    }
    // Older browsers hand over only workers that start afterwards.
    throw new Error(controlledBefore
        ? 'This browser cannot link this game. The Android and desktop apps can.'
        : 'The browser must reload this page once before this game can link. Reload it, then try again.');
}

function listen() {
    if (listening) {
        return;
    }
    listening = true;
    navigator.serviceWorker.addEventListener('message', ({ data, ports }) => {
        if (data?.type !== 'linkWait' || data.id !== mailbox?.id) {
            return;
        }
        if (data.after < 0) {
            ports[0].postMessage(LinkMailbox.empty);
        } else {
            mailbox.wait(data.after, packets => ports[0].postMessage(packets));
        }
    });
    navigator.serviceWorker.startMessages();
}
