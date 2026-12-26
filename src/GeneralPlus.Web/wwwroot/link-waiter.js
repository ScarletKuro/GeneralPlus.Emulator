// SPDX-License-Identifier: GPL-2.0-or-later
// A service worker that lets the emulation worker wait for a link packet in the middle of a
// frame: the worker sends a blocking request, and this passes it to the page holding the link
// and answers with the page's packets, or with nothing once the limit has passed. Everything
// else goes to the network as if this did not exist. page.js registers it only for games that
// need it.

const waitPath = new URL('link-wait/', self.registration.scope).pathname;

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', event => event.waitUntil(self.clients.claim()));

self.addEventListener('fetch', event => {
    const url = new URL(event.request.url);
    if (url.origin === self.location.origin && url.pathname.startsWith(waitPath)) {
        event.respondWith(answer(url));
    }
});

async function answer(url) {
    const id = url.pathname.slice(waitPath.length);
    const after = Number(url.searchParams.get('after'));
    const limit = Number(url.searchParams.get('limit'));
    const pages = await self.clients.matchAll({ type: 'window', includeUncontrolled: true });
    const packets = await new Promise(resolve => {
        setTimeout(() => resolve(null), limit);
        // Several tabs may run the emulator; only the one with this link answers.
        for (const page of pages) {
            const { port1, port2 } = new MessageChannel();
            port1.onmessage = event => resolve(event.data);
            page.postMessage({ type: 'linkWait', id, after }, [port2]);
        }
    });
    return packets === null
        ? new Response(null, { status: 204 })
        : new Response(packets, { headers: { 'Content-Type': 'application/octet-stream', 'Cache-Control': 'no-store' } });
}
