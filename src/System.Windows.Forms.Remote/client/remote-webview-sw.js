// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.
//
// The service worker of the display client's web views (remote-webview.js): it serves the HTML documents the
// application writes at addresses of the page's origin under webview/, with a policy that lets them run their scripts
// (the page's own policy allows its own scripts only). The page posts each document before its iframe navigates there;
// nothing else is served or cached.

const documents = new Map(); // path -> html, the newest last
const KEEP = 32;

self.addEventListener('install', () => self.skipWaiting());
self.addEventListener('activate', (e) => e.waitUntil(self.clients.claim()));

self.addEventListener('message', (e) => {
  const data = e.data || {};
  if (typeof data.path === 'string' && typeof data.html === 'string') {
    documents.delete(data.path);
    documents.set(data.path, data.html);
    while (documents.size > KEEP) {
      documents.delete(documents.keys().next().value);
    }
  }

  if (e.ports && e.ports[0]) {
    e.ports[0].postMessage(true);
  }
});

self.addEventListener('fetch', (e) => {
  const url = new URL(e.request.url);
  if (url.origin !== self.location.origin || !documents.has(url.pathname)) {
    return;
  }

  e.respondWith(new Response(documents.get(url.pathname), {
    headers: {
      'Content-Type': 'text/html; charset=utf-8',
      'Content-Security-Policy': "default-src * data: blob: 'unsafe-inline' 'unsafe-eval'; frame-ancestors 'self'",
      'Cache-Control': 'no-store',
    },
  }));
});
