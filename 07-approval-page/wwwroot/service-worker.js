// 最小 service worker：只缓存静态外壳（app.css、图标），不缓存 Blazor 交互和工单数据。
// 工单数据每次都走网络，避免离线看到过期草稿。
const CACHE = 'workorder-shell-v1';
const SHELL = ['/', '/app.css', '/icon-192.png', '/icon-512.png', '/manifest.webmanifest'];

self.addEventListener('install', event => {
    event.waitUntil(caches.open(CACHE).then(c => c.addAll(SHELL)));
    self.skipWaiting();
});

self.addEventListener('activate', event => {
    event.waitUntil(
        caches.keys().then(keys =>
            Promise.all(keys.filter(k => k !== CACHE).map(k => caches.delete(k)))
        )
    );
    self.clients.claim();
});

self.addEventListener('fetch', event => {
    const url = new URL(event.request.url);
    // 只接管同源的静态外壳请求；其他一律走网络
    if (event.request.method === 'GET' && url.origin === self.location.origin
        && SHELL.includes(url.pathname)) {
        event.respondWith(
            caches.match(event.request).then(hit => hit || fetch(event.request))
        );
    }
});
