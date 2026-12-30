// App ka dhaancha offline bhi khule. Messages aur photo cache nahi hote.
const CACHE = 'nandi-2', SHELL = ['/', '/style.css', '/app.js', '/logo.svg', '/icon-192.png', '/manifest.webmanifest'];
addEventListener('install', e => { skipWaiting(); e.waitUntil(caches.open(CACHE).then(c => c.addAll(SHELL))); });
addEventListener('activate', e => e.waitUntil(caches.keys().then(k => Promise.all(k.filter(x => x !== CACHE).map(x => caches.delete(x)))).then(() => clients.claim())));
addEventListener('fetch', e => {
  const u = new URL(e.request.url);
  if (e.request.method !== 'GET' || u.origin !== location.origin) return;
  const key = u.pathname.startsWith('/u/') ? '/' : u.pathname;
  if (!SHELL.includes(key)) return;
  e.respondWith(fetch(e.request).then(r => {
    if (r.ok) { const copy = r.clone(); e.waitUntil(caches.open(CACHE).then(c => c.put(key, copy))); }
    return r;
  }).catch(() => caches.match(key)));
});
addEventListener('push', e => {
  let d = {}; try { d = e.data.json(); } catch {}
  e.waitUntil(registration.showNotification(d.title || 'Nandi', { body: d.body || 'Naya message', icon: '/icon-192.png', tag: 'c' + d.chat, renotify: true, data: d.chat }));
});
addEventListener('notificationclick', e => {
  e.notification.close();
  const hash = e.notification.data ? '#c' + e.notification.data : '';
  e.waitUntil(clients.matchAll({ type: 'window', includeUncontrolled: true }).then(l => {
    if (!l[0]) return clients.openWindow('/' + hash);
    l[0].postMessage({ open: e.notification.data });
    return l[0].focus();
  }));
});
