// Was der Browser-Kopf vom Browser braucht: Spielstände, Einstellungen, Ton, Tasten und Fenstergröße.
window.winzer = (() => {
  let opened;
  const database = () => opened ??= new Promise((resolve, reject) => {
    const request = indexedDB.open('winzerai', 1);
    request.onupgradeneeded = () => request.result.createObjectStore('spielstaende');
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => { opened = undefined; reject(request.error); };
  });
  const run = async (mode, work) => {
    const db = await database();
    return new Promise((resolve, reject) => {
      const transaction = db.transaction('spielstaende', mode);
      const result = work(transaction.objectStore('spielstaende'));
      transaction.oncomplete = () => resolve(result);
      transaction.onerror = transaction.onabort = () => reject(transaction.error);
    });
  };

  const saves = {
    all: async () => {
      const found = {};
      await run('readonly', store => {
        store.openCursor().onsuccess = e => {
          const cursor = e.target.result;
          if (!cursor) return;
          found[cursor.key] = cursor.value;
          cursor.continue();
        };
      });
      return found;
    },
    put: async (id, content) => {
      await run('readwrite', store => { store.put(content, id); });
      // Bittet den Browser einmal, die Stände bei Platzmangel nicht zu löschen
      if (!saves.asked) { saves.asked = true; navigator.storage?.persist?.(); }
    },
    remove: id => run('readwrite', store => { store.delete(id); }),
  };

  const settings = {
    get: key => { try { return localStorage.getItem('winzerai.' + key); } catch { return null; } },
    set: (key, value) => { try { localStorage.setItem('winzerai.' + key, value); } catch { /* gilt dann nur für diese Sitzung */ } },
  };

  let audio;
  const play = notes => {
    try { audio ??= new AudioContext(); } catch { return; /* kein Audiogerät: Das Spiel bleibt stumm */ }
    if (audio.state === 'suspended') audio.resume();
    let at = audio.currentTime;
    for (const [frequency, seconds, volume] of notes) {
      const tone = audio.createOscillator(), gain = audio.createGain();
      tone.frequency.value = frequency;
      // Weicher Ein- und Ausklang gegen Knacken, wie im Desktop-Kopf
      gain.gain.setValueAtTime(0, at);
      gain.gain.linearRampToValueAtTime(volume, at + 0.009);
      gain.gain.setValueAtTime(volume, at + Math.max(0.009, seconds * 0.4));
      gain.gain.linearRampToValueAtTime(0, at + seconds);
      tone.connect(gain).connect(audio.destination);
      tone.start(at);
      tone.stop(at + seconds);
      at += seconds;
    }
  };

  const keyName = e => {
    if (e.ctrlKey || e.altKey || e.metaKey) return null;
    if (['Space', 'Enter', 'Escape', 'Tab'].includes(e.code)) return e.code;
    if (e.code === 'NumpadEnter') return 'Enter';
    const digit = /^(?:Digit|Numpad)([1-9])$/.exec(e.code);
    if (digit) return digit[1];
    // Buchstaben nach Zeichen, nicht nach Lage: Kürzel gelten auch auf anderen Tastaturbelegungen
    return /^[a-z]$/i.test(e.key) ? e.key.toUpperCase() : null;
  };

  const start = app => {
    const resize = () => app.invokeMethod('Resized', innerWidth, innerHeight);
    addEventListener('resize', resize);
    document.addEventListener('visibilitychange', () => app.invokeMethod('VisibilityChanged', !document.hidden));
    addEventListener('keydown', e => {
      const key = keyName(e);
      if (key && app.invokeMethod('KeyPressed', key)) { e.preventDefault(); e.stopPropagation(); }
    }, true);
    resize();
  };

  return { saves, settings, play, start, cursor: hand => { document.body.style.cursor = hand ? 'pointer' : ''; } };
})();
