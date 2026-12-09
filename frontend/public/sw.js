const CACHE = 'cryptodash-office-v2';
const ASSETS = ['/', '/index.html', '/manifest.webmanifest'];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE).then((c) => c.addAll(ASSETS)).catch(() => {}));
  self.skipWaiting();
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys().then((keys) => Promise.all(keys.filter((k) => k.startsWith('cryptodash-') && k !== CACHE).map((k) => caches.delete(k))))
  );
  self.clients.claim();
});

self.addEventListener('fetch', (event) => {
  const req = event.request;
  const url = new URL(req.url);
  if (req.method !== 'GET' || url.origin !== self.location.origin || url.pathname.startsWith('/api/')) return;
  const network = async () => {
    const response = await fetch(req);
    if (response.ok) {
      const cache = await caches.open(CACHE);
      await cache.put(req.mode === 'navigate' ? '/index.html' : req, response.clone());
    }
    return response;
  };
  // A new deployment must load its current HTML and hashed chunks immediately.
  // Only static assets use cache-first; private API responses are never cached.
  if (req.mode === 'navigate') event.respondWith(network().catch(async () => (await caches.match('/index.html')) || new Response('Aplicativo indisponível offline.', { status: 503 })));
  else if (url.pathname.startsWith('/assets/')) event.respondWith(caches.match(req).then(cached => cached || network()));
});
