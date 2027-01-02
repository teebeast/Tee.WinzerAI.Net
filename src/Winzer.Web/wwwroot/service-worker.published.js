// Legt alle Dateien der veröffentlichten Fassung ab: Das Spiel startet danach ohne Netz. Eine neue Fassung wird im
// Hintergrund geladen und gilt, sobald alle Tabs der alten geschlossen sind.
self.importScripts('./service-worker-assets.js');
const prefix = 'winzerai-', cacheName = prefix + self.assetsManifest.version;
const include = [/\.dll$/, /\.wasm$/, /\.html$/, /\.js$/, /\.css$/, /\.ttf$/, /\.png$/, /\.dat$/, /\.webmanifest$/];
const exclude = [/^service-worker\.js$/];
const base = new URL('./', self.location);

self.addEventListener('install', event => event.waitUntil(caches.open(cacheName).then(cache => cache.addAll(
  self.assetsManifest.assets
    .filter(a => include.some(p => p.test(a.url)) && !exclude.some(p => p.test(a.url)))
    .map(a => new Request(new URL(a.url, base), { integrity: a.hash, cache: 'no-cache' }))))));

self.addEventListener('activate', event => event.waitUntil(caches.keys().then(keys => Promise.all(
  keys.filter(key => key.startsWith(prefix) && key !== cacheName).map(key => caches.delete(key))))));

self.addEventListener('fetch', event => {
  if (event.request.method !== 'GET' || !event.request.url.startsWith(base.href)) return;
  event.respondWith((async () => {
    const cache = await caches.open(cacheName);
    // DrawnUi hängt an seine Skripte ?v=…, im Zwischenspeicher liegen sie ohne
    // Nur die Startseite selbst wird ersetzt; andere Adressen wie die Lizenzdatei bleiben, was sie sind
    const start = event.request.mode === 'navigate' && new URL(event.request.url).pathname === base.pathname;
    return await cache.match(start ? new URL('index.html', base) : event.request, { ignoreSearch: true }) ?? fetch(event.request);
  })());
});
