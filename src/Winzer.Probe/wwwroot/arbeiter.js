// Rechnet die Engine abseits der Seite. Läuft als Web Worker; geht das nicht, lädt spiel.js die Datei direkt.
let api;
const pause = () => new Promise(r => setTimeout(r));

async function laden(sende) {
  const [{ dotnet }, gesamt] = await Promise.all([
    import('./laufzeit/dotnet.js'),
    fetch(new URL('./laufzeit/groesse.json', import.meta.url)).then(r => r.json()).then(j => +j.bytes || 0).catch(() => 0),
  ]);
  let da = 0, zuletzt = 0;
  const zaehlen = async uri => {
    const antwort = await fetch(uri);
    if (!antwort.ok || !antwort.body) return antwort;
    const strom = antwort.body.pipeThrough(new TransformStream({
      transform(stueck, weiter) {
        da += stueck.byteLength;
        if (da - zuletzt > 60000 || da >= gesamt) { zuletzt = da; sende({ ereignis: 'laden', da, gesamt }); }
        weiter.enqueue(stueck);
      },
    }));
    return new Response(strom, { status: 200, headers: { 'content-type': antwort.headers.get('content-type') || 'application/wasm' } });
  };
  const { getAssemblyExports, getConfig } = await dotnet
    .withDiagnosticTracing(false)
    .withResourceLoader((art, name, uri) => /wasm|assembly|icu/i.test(art) && !/\.js(\?|$)/.test(uri) ? zaehlen(uri) : undefined)
    .create();
  api = (await getAssemblyExports(getConfig().mainAssemblyName)).Api;
}

const befehle = {
  auswahl: () => api.Auswahl(),
  neu: a => api.Neu(a.platz, JSON.stringify(a.optionen)),
  laden: a => api.Laden(a.platz, a.stand),
  zug: a => api.Zug(a.platz, JSON.stringify(a.aktionen)),
  pruefen: a => api.Pruefen(a.platz, JSON.stringify(a.aktion)),
  zeige: a => api.Zeige(a.platz),
  sichern: a => api.Sichern(a.platz),
  planung: a => api.Planung(a.durchlaeufe, a.weite),
  // Computergegner ziehen lassen: bis ein Mensch dran ist oder „hoechstens“ Züge weit
  async laufen(a, sende) {
    const zeiten = [];
    for (let i = 0; i < (a.hoechstens || 99); i++) {
      const name = api.AmZug(a.platz);
      if (!name) break;
      sende({ ereignis: 'denkt', platz: a.platz, name });
      await pause();
      const t = performance.now();
      api.Gegnerzug(a.platz);
      zeiten.push([name, performance.now() - t]);
    }
    return { sicht: api.Zeige(a.platz), zeiten };
  },
};

export function verbinde(sende) {
  const bereit = laden(sende);
  let reihe = bereit;
  return nachricht => {
    reihe = reihe.catch(() => {}).then(() => bereit).then(() => befehle[nachricht.was](nachricht, sende))
      .then(wert => sende({ nr: nachricht.nr, wert }), e => sende({ nr: nachricht.nr, fehler: String(e?.message || e) }));
  };
}

if (typeof WorkerGlobalScope !== 'undefined' && self instanceof WorkerGlobalScope) {
  const annehmen = verbinde(n => self.postMessage(n));
  self.onmessage = e => annehmen(e.data);
}
