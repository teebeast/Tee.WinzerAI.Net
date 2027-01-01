import texte from './stand.js';
import { zeichne } from './szene.js';

const $ = id => document.getElementById(id);
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');
// Die Engine schmückt manche Meldungen mit Bildzeichen; hier sprechen die Texte für sich
const rein = s => esc(String(s ?? '').replace(/[\p{Extended_Pictographic}\uFE0F\u200D]+\s*/gu, ''));
const zahl = n => Math.round(n).toLocaleString('de-DE');
const euro = n => (n < 0 ? '−' : '') + zahl(Math.abs(n)) + ' €';
const MONATE = ['Januar', 'Februar', 'März', 'April', 'Mai', 'Juni', 'Juli', 'August', 'September', 'Oktober', 'November', 'Dezember'];
const SCHLUESSEL = 'winzerai-probe-partie', WUNSCH = 'winzerai-probe-wahl';
const lies = k => { try { return JSON.parse(localStorage.getItem(k)); } catch { return null; } };
const schreib = (k, w) => { try { localStorage.setItem(k, JSON.stringify(w)); return true; } catch { return false; } };

// ---- Verbindung zur Engine ----
let senden, nr = 0;
const wartet = new Map();
const ruf = (was, daten = {}) => new Promise((gut, schlecht) => { wartet.set(++nr, [gut, schlecht]); senden({ nr, was, ...daten }); });
function empfang(n) {
  if (n.ereignis === 'laden') return ladestand(n.da, n.gesamt);
  if (n.ereignis === 'denkt') return n.platz ? rennDenkt(n.name) : denkt(n.name);
  const w = wartet.get(n.nr); if (!w) return; wartet.delete(n.nr);
  n.fehler ? w[1](new Error(n.fehler)) : w[0](n.wert);
}
async function verbinden() {
  try {
    const arbeiter = new Worker(new URL('./arbeiter.js', import.meta.url), { type: 'module' });
    senden = m => arbeiter.postMessage(m);
    await new Promise((gut, schlecht) => { arbeiter.onmessage = e => { empfang(e.data); gut(); }; arbeiter.onerror = e => { e.preventDefault(); schlecht(e); }; });
  } catch {
    // Kein Worker erlaubt: dieselbe Datei auf der Seite selbst ausführen
    senden = (await import('./arbeiter.js')).verbinde(empfang);
  }
}
function ladestand(da, gesamt) {
  const mb = b => (b / 1048576).toLocaleString('de-DE', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
  $('ladetext').textContent = da >= gesamt && gesamt ? 'Geladen, gleich geht es los …' : `Die Spielregeln werden geladen: ${mb(da)}${gesamt ? ' von ' + mb(gesamt) : ''} MB`;
  if (gesamt) $('ladebalken').value = Math.min(100, da / gesamt * 100);
}

// ---- Übersicht ----
let wahl, partie = null, sicht = null, reiter = 'hof', beschaeftigt = false;
const auswahl = (liste, wert) => liste.map(o => `<option value="${esc(o.id)}"${o.id === wert ? ' selected' : ''}>${esc(o.name)}</option>`).join('');
const VERDECKT = ['Weingut Kranich', 'Weingut Eichhorn', 'Weingut Lerchenfeld'];
const ALT = { id: 'alt', name: 'Gegner aus Version 0.3.0' };

function gegnerzeile(vor, i, c, s) {
  return `<fieldset><legend>${vor === 'r' ? `Gut ${i + 1}` : `Nachbar ${i + 1}`}</legend><label>Charakter<select id="${vor}c${i}">${auswahl(wahl.charaktere, c)}</select></label><label>Stufe<select id="${vor}s${i}">${auswahl([...wahl.stufen, ALT], s)}</select></label></fieldset>`;
}
function uebersichtFuellen() {
  const w = lies(WUNSCH) || {};
  $('gebiet').innerHTML = auswahl(wahl.gebiete, w.gebiet || 'mosel');
  $('grad').innerHTML = auswahl(wahl.grade, w.grad || 'normal');
  if (w.blind === false) $('blind').checked = false;
  $('gegnerwahl').innerHTML = [0, 1, 2].map(i => gegnerzeile('g', i, w.gegner?.[i]?.[0] || ['tradition', 'bio', 'schlitzohr'][i], w.gegner?.[i]?.[1] || 'fortgeschritten')).join('') + '<p id="blindtext" class="klein"></p>';
  $('rennwahl').innerHTML = `<h3>Wer läuft mit?</h3>${[0, 1, 2, 3].map(i => gegnerzeile('r', i, ['tradition', 'genossenschaft', 'bio', 'schlitzohr'][i], 'meister')).join('')}<div class="paar"><label>Gebiet<select id="rgebiet">${auswahl(wahl.gebiete, 'mosel')}</select></label><label>Startwert<input id="rstart" inputmode="numeric" maxlength="9" placeholder="zufällig"></label></div>`;
  const merke = () => {
    const blind = $('blind').checked;
    for (const i of [0, 1, 2]) $('gc' + i).closest('label').hidden = blind;
    $('gegnerwahl').classList.toggle('blind', blind);
    $('blindtext').textContent = blind ? 'Drei der vier Charaktere werden zufällig verteilt, keiner doppelt.' : wahl.charaktere.map(c => c.name + ': ' + c.text).join(' ');
    $('gebiettext').textContent = wahl.gebiete.find(g => g.id === $('gebiet').value).text + ' ' + wahl.grade.find(g => g.id === $('grad').value).text + '.';
    schreib(WUNSCH, { gebiet: $('gebiet').value, grad: $('grad').value, blind, gegner: [0, 1, 2].map(i => [$('gc' + i).value, $('gs' + i).value]) });
  };
  $('charaktere').innerHTML = wahl.charaktere.map(c => `<div><dt>${esc(c.name)}</dt><dd>${esc(c.text)}</dd></div>`).join('');
  $('einstellungen').onchange = merke; merke();
  $('einstellungen').onsubmit = $('rennwahl').onsubmit = e => e.preventDefault();
}
function standFuellen() {
  $('standtext').textContent = `${texte.einleitung} Stand: ${texte.datum}.`;
  const name = { erreicht: 'erreicht', offen: 'offen', laeuft: 'läuft' };
  $('ziele').innerHTML = texte.ziele.map(z => `<li class="${esc(z.status)}"><div class="wert">${esc(z.wert)}</div><div><h3>${esc(z.titel)}</h3><p>${esc(z.text)}</p><p class="klein"><b class="marke2">${esc(name[z.status] || z.status)}</b> ${esc(z.ziel)}. Stand: ${esc(z.datum)}</p></div></li>`).join('');
  $('bittenliste').innerHTML = texte.bitten.map(b => `<li><h3>${esc(b.titel)}</h3><p>${esc(b.text)}</p></li>`).join('');
}
const SCHAUBILD = { monat: 10, zug: 'im Oktober', wetterArt: 'sonnig', spieler: [
  { name: 'Dein Weingut', punkte: 0, bauten: [], lagen: [[4, 0, 'tragend'], [3, 1, 'tragend'], [3, 0, 'gelesen'], [2, 1, 'tragend'], [2, 0, 'brache']] },
  { name: '', punkte: 0, bauten: [], lagen: [[4, 1, 'tragend'], [3, 0, 'tragend'], [2, 0, 'gelesen']] },
  { name: '', punkte: 0, bauten: [], lagen: [[4, 0, 'tragend'], [3, 1, 'gelesen'], [3, 0, 'tragend']] },
  { name: '', punkte: 0, bauten: ['schaenke'], lagen: [[4, 1, 'tragend'], [3, 0, 'tragend'], [3, 1, 'jung']] }].map(s => ({ ...s, lagen: s.lagen.map(([ha, rot, stand], i) => ({ id: i, name: '', ha, rot, stand, sorte: 'x', reife: 80 })) })) };

let ansicht = 'uebersicht';
function zeigeAnsicht(a) {
  ansicht = a;
  for (const id of ['uebersicht', 'spiel', 'ende', 'rennbahn']) $(id).hidden = id !== a;
  document.body.dataset.ansicht = a;
  if (a !== 'rennbahn') rennen.laeuft = false;
  if (a === 'uebersicht') { zeichne($('titelbild'), SCHAUBILD, { schilder: false }); angebot(); }
  neuZeichnen();
}
function neuZeichnen() {
  if (ansicht === 'uebersicht') zeichne($('titelbild'), SCHAUBILD, { schilder: false });
  if (ansicht === 'spiel' && sicht) zeichne($('tal'), sicht);
  if (ansicht === 'ende' && sicht) { zeichne($('endbild'), sicht); kurve($('endkurve'), partie.verlauf, sicht); }
  if (ansicht === 'rennbahn' && rennen.sicht) { zeichne($('renntal'), rennen.sicht); kurve($('kurve'), rennen.verlauf, rennen.sicht); }
}
function angebot() {
  const s = lies(SCHLUESSEL) || gesichert, b = $('weiterspielen');
  b.hidden = !(s?.stand && wahl);
  if (s?.stand) b.textContent = `Partie fortsetzen (Jahr ${s.jahr})`;
}
for (const a of document.querySelectorAll('.leiste a')) a.addEventListener('click', () => { if (ansicht !== 'uebersicht') zeigeAnsicht('uebersicht'); });

let meldeUhr;
function melde(text) { const m = $('meldung'); m.textContent = text; m.hidden = false; clearTimeout(meldeUhr); meldeUhr = setTimeout(() => { m.hidden = true; }, 6000); }
const startwert = feld => { const n = parseInt($(feld).value.replace(/\D/g, ''), 10); return n > 0 ? n : 5000000 + Math.floor(Math.random() * 5000000); };

// ---- Eigene Partie ----
async function losspielen() {
  if (beschaeftigt) return;
  const blind = $('blind').checked, wert = startwert('startwert'), gebiet = $('gebiet').value;
  let cs = [0, 1, 2].map(i => $('gc' + i).value);
  if (blind) { cs = wahl.charaktere.map(c => c.id); for (let i = cs.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [cs[i], cs[j]] = [cs[j], cs[i]]; } cs = cs.slice(0, 3); }
  const namen = [];
  const gegner = cs.map((c, i) => {
    let name = blind ? VERDECKT[i] : wahl.charaktere.find(x => x.id === c).gut;
    if (namen.includes(name)) name += ' ' + (i + 1);
    namen.push(name);
    const s = $('gs' + i).value;
    return { name, regionId: gebiet, ai: c, level: s === 'alt' ? null : s };
  });
  const optionen = { seed: wert, rulesVersion: 2, targetPoints: 600, difficulty: $('grad').value, players: [{ name: 'Dein Weingut', regionId: gebiet, ai: null, level: null }, ...gegner] };
  partie = { optionen, blind, verlauf: [], gelesen: null, geraten: null };
  reiter = 'hof'; $('losmeldung').textContent = '';
  nimm(await ruf('neu', { platz: 0, optionen })); zeigeAnsicht('spiel'); scrollTo(0, 0); await sichern();
}
async function fortsetzen(s = lies(SCHLUESSEL) || gesichert) {
  if (!s?.stand || beschaeftigt) return false;
  const a = await ruf('laden', { platz: 0, stand: s.stand });
  if (a[0] === '!') { $('losmeldung').textContent = a.slice(1); return false; }
  partie = s.partie; reiter = 'hof'; zeigeAnsicht('spiel'); nimm(a);
  if (!sicht.vorbei && !sicht.meinZug && !sicht.ich.pleite) await gegnerZiehen();
  return true;
}
let gesichert = null;
async function sichern() {
  if (sicht.vorbei || sicht.ich.pleite) { gesichert = null; try { localStorage.removeItem(SCHLUESSEL); } catch { /* ohne Speicher geht es auch */ } return; }
  gesichert = { stand: await ruf('sichern', { platz: 0 }), partie, jahr: sicht.jahr };
  schreib(SCHLUESSEL, gesichert);
}
function nimm(json) {
  if (json[0] === '!') { melde(rein(json.slice(1)).replace(/&#(\d+);/g, (_, c) => String.fromCharCode(c))); return false; }
  sicht = JSON.parse(json);
  const letzter = partie.verlauf.at(-1), punkt = [sicht.zeit, ...sicht.spieler.map(s => s.punkte)];
  if (letzter && letzter[0] === punkt[0]) partie.verlauf[partie.verlauf.length - 1] = punkt; else partie.verlauf.push(punkt);
  if (sicht.ich.pleite && !partie.pleite) partie.pleite = `Jahr ${sicht.jahr}, ${MONATE[sicht.monat - 1]}`;
  if (sicht.vorbei || sicht.ich.pleite) { ende(); return true; }
  spielZeigen(); return true;
}
async function handeln(aktionen) {
  if (beschaeftigt) return;
  sperren(true);
  try { if (nimm(await ruf('zug', { platz: 0, aktionen }))) await sichern(); } finally { sperren(false); }
}
function sperren(an) { beschaeftigt = an; $('spiel').classList.toggle('wartet', an); $('zugende').disabled = $('spulen').disabled = an; }
function denkt(name) {
  $('denkt').hidden = !name; if (!name) return;
  $('denkt').textContent = `${name} überlegt …`;
  document.querySelectorAll('#tal .schild').forEach(s => s.classList.toggle('denkend', s.dataset.gut === name));
}
async function gegnerZiehen() {
  const a = await ruf('laufen', { platz: 0 }); denkt(''); zeiten(a.zeiten, sicht.spieler);
  nimm(a.sicht); await sichern();
}
async function zugEnde(spulen) {
  if (beschaeftigt) return;
  sperren(true);
  const eintrag = sicht.log.at(-1); partie.gelesen = eintrag ? eintrag.jahr + '|' + eintrag.monat + '|' + eintrag.text : null;
  try {
    const jahr = sicht.jahr;
    do {
      if (!nimm(await ruf('zug', { platz: 0, aktionen: [{ type: 'endTurn' }] }))) break;
      if (sicht.vorbei) { await sichern(); break; }
      if (!sicht.meinZug) await gegnerZiehen(); else await sichern();
    } while (spulen && ansicht === 'spiel' && !sicht.vorbei && sicht.jahr === jahr && !sicht.hinweise.some(h => h.wichtig));
    if (ansicht === 'spiel') {
      if (sicht.auktion?.knoepfe || sicht.hinweise?.some(h => h.bereich === 'hof' && h.wichtig)) reiter = 'hof';
      spielZeigen();
    }
  } catch (e) { melde('Da ist etwas schiefgegangen: ' + e.message + ' Lade die Seite neu und setze die Partie fort.'); }
  finally { denkt(''); sperren(false); }
}

const BEREICHE = [['hof', 'Hof'], ['weinberg', 'Weinberg'], ['keller', 'Keller'], ['verkauf', 'Verkauf'], ['buero', 'Büro']];
const ZIEL = { hof: 'hof', weinberg: 'weinberg', keller: 'keller', auftraege: 'verkauf', betrieb: 'buero' };
let knopfliste = [];
const offeneKunde = new Set();
const steckbrief = s => `<dl class="steckbrief">${s.bekanntIst.map(([a, b]) => `<dt>${esc(a)}</dt><dd>${esc(b)}</dd>`).join('')}</dl>`;

function spielZeigen() {
  const v = sicht, ich = v.ich;
  zeichne($('tal'), v);
  $('datum').textContent = `Jahr ${v.jahr}, ${v.zug}`;
  $('prognose').textContent = `Aussichten: ${Math.round(v.prognose[0] * 100)} % sonnig, ${Math.round(v.prognose[1] * 100)} % wechselhaft, ${Math.round(v.prognose[2] * 100)} % nass`;
  $('werte').innerHTML = [['Punkte', `${zahl(v.spieler[0].punkte)} von ${v.ziel}`], ['Konto', euro(ich.geld), ich.geld < 0], ['Kredit frei', euro(ich.frei)], ['Tank', `${zahl(ich.tank)} von ${zahl(ich.tankMax)} hl`, ich.tank > ich.tankMax * .9], ['Flaschen', zahl(ich.flaschen)]].map(([a, b, rot]) => `<div${rot ? ' class="warn"' : ''}><dt>${a}</dt><dd>${esc(b)}</dd></div>`).join('');
  $('zugende').textContent = `Weiter: ${v.naechster}`;
  $('hinweise').innerHTML = (v.hinweise || []).map(h => `<li class="${h.wichtig ? 'wichtig' : ''}"><button type="button" data-ziel="${ZIEL[h.bereich]}">${rein(h.text)}</button></li>`).join('');
  $('tafel').innerHTML = v.spieler.map((s, i) => [s, i]).sort((a, b) => b[0].punkte - a[0].punkte).map(([s, i]) => `<div class="g${i}"><b>${esc(s.name)}</b><span>${s.pleite ? 'pleite' : zahl(s.punkte)}</span><i style="width:${Math.min(100, s.punkte / v.ziel * 100)}%"></i><small>${s.ha.toLocaleString('de-DE')} ha, Bekanntheit ${s.bekannt}${s.siegel ? ', Siegel ' + esc(s.siegel) : ''}${partie.blind || s.mensch ? '' : ', ' + esc(charakter(s))}</small></div>`).join('');
  // Neues aus dem Dorf merkt sich die Partie: Beim Raten zählt, was man über die Jahre gesehen hat
  partie.dorf ||= [];
  if (v.dorf && partie.dorfzeit !== v.zeit) { partie.dorfzeit = v.zeit; partie.dorf.push(...v.dorf.map(d => [d.gut, `Jahr ${v.jahr}, ${v.zug}`, d.text])); partie.dorfneu = v.dorf.length; }
  $('dorf').innerHTML = v.spieler.slice(1).map((s, n) => {
    const alles = partie.dorf.filter(d => d[0] === s.id), neu = (v.dorf || []).filter(d => d.gut === s.id);
    return `<div class="g${n + 1}"><b>${esc(s.name)}</b>${v.spruch?.gut === s.id ? `<p class="zitat">„${esc(v.spruch.text)}“</p>` : ''}${neu.length ? `<ul class="neu">${neu.map(d => `<li>${rein(d.text)}</li>`).join('')}</ul>` : alles.length ? `<p>Zuletzt ${esc(alles.at(-1)[1])}: ${rein(alles.at(-1)[2])}</p>` : '<p>Noch nichts zu sehen.</p>'}<details id="kunde${n}"${offeneKunde.has(n) ? ' open' : ''}><summary>Was man weiß</summary>${steckbrief(s)}${alles.length ? `<ul class="chronik">${alles.slice(-12).reverse().map(d => `<li><small>${esc(d[1])}</small> ${rein(d[2])}</li>`).join('')}</ul>` : ''}</details></div>`;
  }).join('');
  $('dorf').querySelectorAll('details').forEach((d, n) => d.ontoggle = () => d.open ? offeneKunde.add(n) : offeneKunde.delete(n));
  const zeile = l => `<li class="${l.ton === 'good' ? 'gut' : l.ton === 'bad' ? 'schlecht' : ''}">${rein(l.text)}</li>`;
  const ab = partie.gelesen ? v.log.findLastIndex(l => l.jahr + '|' + l.monat + '|' + l.text === partie.gelesen) + 1 : 0;
  $('neues').innerHTML = v.log.slice(ab).reverse().map(zeile).join('') || '<li>Noch nichts.</li>';
  $('log').innerHTML = v.log.slice(0, ab).reverse().map(zeile).join('');
  blattZeigen();
}
const charakter = s => (wahl.charaktere.find(c => c.id === s.charakter)?.name || '') + ', ' + (s.stufe || 'Version 0.3.0');

function blattZeigen() {
  const v = sicht, blatt = $('blatt'), fokus = document.activeElement?.dataset?.k, offen = [...blatt.querySelectorAll('details[open]')].map(d => d.id);
  $('reiter').innerHTML = BEREICHE.map(([id, name]) => { const n = (v.hinweise || []).filter(h => h.wichtig && ZIEL[h.bereich] === id).length; return `<button type="button" role="tab" id="tab-${id}" data-k="tab-${id}" aria-selected="${id === reiter}" aria-controls="blatt" tabindex="${id === reiter ? 0 : -1}">${name}${n ? `<span class="zahl" aria-label="${n} wichtige Hinweise">${n}</span>` : ''}</button>`; }).join('');
  blatt.setAttribute('aria-labelledby', 'tab-' + reiter);
  knopfliste = [];
  const karten = v.karten?.[reiter] || [];
  let gruppe = '', h = reiter === 'hof' ? hofVorspann(v) : '';
  for (const k of karten) {
    if (k.gruppe !== gruppe) { h += `${gruppe ? '</div>' : ''}<h2>${esc(k.gruppe)}</h2><div class="karten">`; gruppe = k.gruppe; }
    h += karte(k);
  }
  blatt.innerHTML = h + (gruppe ? '</div>' : '') || '<p>Hier gibt es gerade nichts zu tun.</p>';
  hammerZeigen(v);
  for (const id of offen) { const d = $(id); if (d) d.open = true; }
  if (fokus) document.querySelector(`[data-k="${CSS.escape(fokus)}"]`)?.focus({ preventScroll: true });
}
function hofVorspann(v) {
  let h = '';
  const r = v.ich.rueckblick;
  if (r && v.monat <= 3 && r.year === v.jahr - 1) h += `<section class="rueckblick"><h2>Dein Jahr ${r.year}</h2><p>Platz ${r.rank}, ${zahl(r.pointsGained)} Punkte dazu, ${zahl(r.bottlesSold)} Flaschen verkauft, Vermögen ${r.netWorthChange < 0 ? '−' : '+'}${euro(Math.abs(r.netWorthChange))}. Jahresziel „${esc(r.goalText)}“ ${r.goalReached ? 'erreicht' : 'nicht erreicht'}. Der Jahrgang bekommt ${r.vintageStars} von 5 Sternen.</p></section>`;
  const p = v.praemierung;
  if (p?.weine.length && p.jahr === v.jahr) h += `<section class="rueckblick"><h2>${esc(p.name)}</h2>${p.weine.map(w => `<p>${esc(w.wein)}: Jury ${w.jury.map(j => j.toLocaleString('de-DE')).join(', ')}, Wertung ${w.wertung.toLocaleString('de-DE')}. ${w.medaille ? `${esc({ gold: 'Gold', silber: 'Silber', bronze: 'Bronze' }[w.medaille])}, +${w.punkte} Punkte` : 'Keine Medaille'}.</p>`).join('')}</section>`;
  if (v.auktion && !v.auktion.knoepfe && v.auktion.lose.length) h += `<h2>Versteigerung im ${esc(v.auktion.monat)}</h2><div class="karten">${v.auktion.lose.map(l => `<article class="karte"><h3>${esc(l.name)}</h3><p>${l.stand === 'sold' ? `Verkauft an ${esc(l.fuehrt)} für ${euro(l.preis)}.` : l.stand === 'unsold' ? 'Kein Gebot, bleibt unverkauft.' : 'Kommt unter den Hammer. Du bietest live mit.'}</p>${werte([['Fläche', l.ha.toLocaleString('de-DE') + ' ha'], ['Rebe', l.sorte], ['Lage', l.lage], ['Schätzwert', euro(l.schaetzung)], ['Ausruf', euro(l.ausruf)]])}</article>`).join('')}</div>`;
  return h;
}
const werte = w => w.length ? `<dl class="wertliste">${w.map(([a, b]) => `<div><dt>${esc(a)}</dt><dd>${rein(b)}</dd></div>`).join('')}</dl>` : '';
const FLASCHE = '<svg class="flasche" viewBox="0 0 20 44" aria-hidden="true"><path d="M7 1h6v11c0 4 5 5 5 11v17q0 3-3 3H5q-3 0-3-3V23c0-6 5-7 5-11Z"/><path class="etikett" d="M2 26h16v10H2Z"/></svg>';
const BLATT = '<svg class="rebblatt" viewBox="0 0 40 40" aria-hidden="true"><path d="M20 38V24M20 25C12 34 4 31 7 24C-1 22 1 12 8 13C7 5 15 3 20 9C25 3 33 5 32 13C39 12 41 22 33 24C36 31 28 34 20 25Z"/></svg>';
function karte(k) {
  const geht = [], nicht = [];
  k.knoepfe.forEach((b, i) => (b.grund && !b.menge && !b.wahl ? nicht : geht).push(knopf(b, k.id + '-' + i)));
  const bild = !k.bild ? '' : k.id.startsWith('lage-') ? BLATT : FLASCHE;
  return `<article class="karte ${esc(k.bild || '')}" id="k-${esc(k.id)}">${bild}<h3>${rein(k.titel)}</h3>${k.schild ? `<p class="verkauf${k.frei ? ' frei' : ''}">${rein(k.schild)}</p>` : ''}${k.text ? `<p>${rein(k.text)}</p>` : ''}${werte(k.werte)}<div class="knoepfe">${geht.join('')}</div>${nicht.length ? `<details id="d-${esc(k.id)}"><summary>Geht gerade nicht (${nicht.length})</summary><div class="knoepfe">${nicht.join('')}</div></details>` : ''}</article>`;
}
const mengenname = m => m.einheit === '€' ? 'Betrag in €' : m.einheit === '%' ? 'Aufschlag in %' : 'Menge in ' + m.einheit;
function knopf(b, k) {
  const n = knopfliste.push(b) - 1, id = 'x-' + k;
  let feld = '';
  if (b.wahl) feld += `<label class="feld">Auswahl<select id="${esc(id)}w" data-k="${esc(k)}w" data-feld="${n}">${b.wahl.optionen.map(o => `<option value="${esc(o.wert)}">${rein(o.text)}</option>`).join('')}</select></label>`;
  if (b.menge) { const m = b.menge, r = x => Math.round(x * 100) / 100; feld += `<label class="feld">${esc(mengenname(m))}<span class="menge"><input type="range" id="${esc(id)}r" data-k="${esc(k)}r" data-feld="${n}" aria-label="${esc(mengenname(m))}" min="${r(m.min)}" max="${r(m.max)}" step="any" value="${r(m.start)}"><input type="number" id="${esc(id)}z" data-k="${esc(k)}z" data-feld="${n}" min="${r(m.min)}" max="${r(m.max)}" step="any" value="${r(m.start)}"></span></label>`; }
  return `<div class="tat${feld ? ' mitfeld' : ''}">${feld}<button type="button" class="${b.haupt && !b.grund ? 'haupt' : ''}" data-k="${esc(k)}" data-n="${n}"${b.grund ? ' disabled' : ''}>${rein(b.text)}</button><span class="folge" id="${esc(id)}f">${rein(b.grund || b.wirkung || '')}</span></div>`;
}
function hammerZeigen(v) {
  const k = $('hammer'), a = v.auktion, l = a?.lose.find(x => x.dran);
  k.hidden = !l; if (!l) { k.innerHTML = ''; return; }
  k.innerHTML = `<h2>Unter dem Hammer: ${esc(l.name)}</h2><p>${l.ha.toLocaleString('de-DE')} ha, ${esc(l.sorte)}, ${esc(l.lage)}. Schätzwert ${euro(l.schaetzung)}.</p><p class="gebot">${l.fuehrt ? `${esc(l.fuehrt)} ${l.fuehrt === 'Auswärtige Investoren' ? 'führen' : 'führt'} mit ${euro(l.preis)}${l.anteil ? `, das sind ${l.anteil} % vom Schätzwert` : ''}` : `Ausruf ${euro(l.ausruf)}, noch kein Gebot`}</p>${l.zuruf ? `<p class="zitat">${esc(l.fuehrt)}: „${esc(l.zuruf)}“</p>` : ''}${l.gebote.length ? `<ol class="gebote">${l.gebote.slice(-5).map(g => `<li>${esc(g.wer)}: ${euro(g.betrag)}</li>`).join('')}</ol>` : ''}<div class="knoepfe">${a.knoepfe.map((b, i) => knopf(b, 'hammer-' + i)).join('')}</div>`;
}
// Aktion aus Knopf und eingestellten Feldern; Namen der Felder liefert die Engine
function aktionen(n) {
  const b = knopfliste[n], kasten = document.querySelector(`[data-n="${n}"]`).closest('.tat');
  if (!b.menge && !b.wahl) return b.aktion;
  const a = { ...b.aktion[0] };
  if (b.wahl) a[b.wahl.feld] = kasten.querySelector('select').value;
  if (b.menge) { const w = parseFloat(kasten.querySelector('input[type=number]').value); a[b.menge.feld] = Number.isFinite(w) ? w * (b.menge.mal ?? 1) : 0; }
  return [a];
}
let pruefNr = 0;
async function feldGeaendert(e) {
  const f = e.target, n = f.dataset.feld; if (n === undefined) return;
  const b = knopfliste[n], tat = f.closest('.tat');
  if (b.menge && f.type === 'range') {
    let w = +f.value; const { min, max, schritt } = b.menge;
    w = w >= max - schritt / 2 ? max : Math.max(min, Math.round(w / schritt) * schritt);
    tat.querySelector('input[type=number]').value = Math.round(w * 100) / 100 > max ? max : Math.round(w * 100) / 100;
  } else if (b.menge && f.type === 'number') tat.querySelector('input[type=range]').value = f.value;
  if (beschaeftigt) return;
  const meine = tat.dataset.p = String(++pruefNr);
  const r = JSON.parse(await ruf('pruefen', { platz: 0, aktion: aktionen(n)[0] }));
  if (tat.dataset.p !== meine || !tat.isConnected) return;
  const k = tat.querySelector('button'); k.disabled = !!r.grund; k.classList.toggle('haupt', !r.grund && b.haupt); entschaerfen(k);
  tat.querySelector('.folge').textContent = r.grund || r.wirkung || '';
}
function entschaerfen(k) { if (k?.dataset.scharf) { delete k.dataset.scharf; k.textContent = k.dataset.text; k.classList.remove('scharf'); } }
function geklickt(e) {
  const k = e.target.closest('button[data-n]'); if (!k || k.disabled || beschaeftigt) return;
  document.querySelectorAll('[data-scharf]').forEach(x => x !== k && entschaerfen(x));
  if (knopfliste[k.dataset.n].sicher && !k.dataset.scharf) { k.dataset.scharf = 1; k.dataset.text = k.textContent; k.textContent = 'Wirklich? Noch einmal klicken'; k.classList.add('scharf'); return; }
  handeln(aktionen(k.dataset.n));
}

// ---- Ende der Partie ----
function ende() {
  const v = sicht, s = v.spieler.find(x => x.id === v.sieger), i = v.spieler.indexOf(s);
  const gewonnen = s?.mensch, titel = gewonnen ? 'Du hast gewonnen' : v.ich.pleite && !s ? 'Dein Weingut ist pleite' : s ? `${s.name} gewinnt` : 'Die Partie ist zu Ende';
  const raten = partie.blind && !partie.geraten && !partie.ungeraten, offen = v.ich.pleite && !v.vorbei;
  $('endtext').innerHTML = `<div class="innen"><h1>${esc(titel)}</h1><p>Jahr ${v.jahr}, ${esc(MONATE[v.monat - 1])}. ${v.spieler.map(x => `${esc(x.name)}: ${x.pleite ? 'pleite' : zahl(x.punkte) + ' Punkte'}`).join('. ')}.</p>${offen ? '<div><button id="nachspiel" type="button">Nachbarn bis zum Sieger weiterspielen lassen</button></div>' : ''}
  ${raten ? `<form id="ratform"><h2>Wer steckt hinter wem?</h2><div class="ratzeilen">${v.spieler.slice(1).map((x, n) => `<label class="g${n + 1}">${esc(x.name)}<select id="rat${n}"><option value="">Bitte wählen</option>${auswahl(wahl.charaktere)}</select></label>`).join('')}</div><h3>Das konntest du sehen</h3><div class="ratzeilen">${v.spieler.slice(1).map((x, n) => { const d = (partie.dorf || []).filter(e => e[0] === x.id), z = w => d.filter(e => e[2].includes(w)).length; return `<div class="g${n + 1}"><b>${esc(x.name)}</b>${steckbrief(x)}<p class="klein">Hoffeste: ${z('Hoffest')}, Messen: ${z('Weinmesse')}</p></div>`; }).join('')}</div><p class="klein">${wahl.charaktere.map(c => `${esc(c.name)}: ${esc(c.text)}`).join(' ')}</p><div class="losreihe"><button class="haupt" type="submit">Auflösen</button><button id="ohneraten" type="button">Ohne Raten auflösen</button></div><p id="ratmeldung" role="status"></p></form>`
    : `<div class="ergebnis"><h2>${partie.blind && partie.geraten ? `${treffer()} von 3 richtig erkannt` : 'Die Nachbarn'}</h2><ul>${v.spieler.slice(1).map((x, n) => `<li>${esc(x.name)} war: ${esc(charakter(x))}${partie.geraten ? `. Dein Tipp: ${esc(name(partie.geraten[n]))}` : ''}</li>`).join('')}</ul><label for="ergebnistext">Ergebnis zum Zurückgeben</label><textarea id="ergebnistext" readonly rows="8">${esc(ergebnis())}</textarea><div class="losreihe"><button id="kopieren" class="haupt" type="button">Ergebnis kopieren</button><button id="nochmal" type="button">Zur Übersicht</button></div><p id="kopiert" role="status"></p></div>`}
  <h2>So lief die Partie</h2><div id="endkurve" class="kurve"></div></div>`;
  zeigeAnsicht('ende'); scrollTo(0, 0);
  if (offen) $('nachspiel').onclick = async e => { e.target.disabled = true; try { const a = await ruf('laufen', { platz: 0, hoechstens: 3000 }); denkt(''); nimm(a.sicht); } catch (f) { melde('Das hat nicht geklappt: ' + f.message); } };
  if (raten) $('ohneraten').onclick = () => { partie.ungeraten = true; ende(); };
  if (raten) $('ratform').onsubmit = e => {
    e.preventDefault(); const t = [0, 1, 2].map(n => $('rat' + n).value);
    if (t.includes('')) { $('ratmeldung').textContent = 'Wähle für jeden Nachbarn einen Charakter.'; return; }
    partie.geraten = t; ende();
  };
  else {
    $('nochmal').onclick = () => { zeigeAnsicht('uebersicht'); scrollTo(0, 0); };
    $('kopieren').onclick = async () => {
      const f = $('ergebnistext'); f.focus(); f.select();
      try { await navigator.clipboard.writeText(f.value); $('kopiert').textContent = 'Kopiert.'; } catch { $('kopiert').textContent = 'Kopieren ist hier gesperrt. Der Text ist markiert: mit Strg+C übernehmen.'; }
    };
  }
}
const name = id => wahl.charaktere.find(c => c.id === id)?.name || id;
const treffer = () => partie.geraten.filter((t, n) => t === sicht.spieler[n + 1].charakter).length;
function ergebnis() {
  const v = sicht, o = partie.optionen, s = v.spieler.find(x => x.id === v.sieger);
  return [`WinzerAI Probespiel, Fassung 3.6, Regelversion 2, Ziel ${o.targetPoints} Punkte`,
    `Startwert ${o.seed}, Gebiet ${wahl.gebiete.find(g => g.id === o.players[0].regionId).name}, Schwierigkeit ${wahl.grade.find(g => g.id === o.difficulty).name}`,
    `Gegner: ${v.spieler.slice(1).map(x => `${x.name} (${charakter(x)})`).join('; ')}`,
    `Sieger: ${s ? (s.mensch ? 'Mensch' : s.name) : v.ich.pleite ? 'offen' : 'keiner'}, Jahr ${v.jahr}, ${MONATE[v.monat - 1]}${partie.pleite ? ` (Mensch pleite seit ${partie.pleite})` : ''}`,
    `Punkte: ${v.spieler.map(x => `${x.mensch ? 'Mensch' : x.name} ${x.pleite ? 'pleite' : x.punkte}`).join(', ')}`,
    partie.blind && !partie.geraten ? 'Charaktere verborgen, nicht geraten' : partie.blind ? `Charaktere verborgen, ${treffer()} von 3 erkannt (Tipps: ${partie.geraten.map((t, n) => `${v.spieler[n + 1].name} = ${name(t)}`).join('; ')})` : 'Charaktere waren sichtbar',
    `Meister plant mit ${PLAN.text}`].join('\n');
}

// ---- Punkteverlauf ----
function kurve(kasten, verlauf, v) {
  if (!kasten) return;
  const B = Math.max(280, kasten.clientWidth), H = B < 520 ? 300 : 380, l = 40, r = B < 520 ? 96 : 170, o = 14, u = 34;
  const bis = Math.max(2, Math.ceil((verlauf.at(-1)?.[0] || 0) + .01)), hoch = Math.max(v.ziel, ...verlauf.flatMap(p => p.slice(1)));
  const x = t => l + t / bis * (B - l - r), y = p => H - u - p / hoch * (H - u - o);
  let g = '';
  for (let p = 0; p <= hoch; p += 200) g += `<path d="M${l} ${y(p)}H${B - r}" class="gitter"/><text x="${l - 8}" y="${y(p) + 5}" text-anchor="end">${p}</text>`;
  const schritt = Math.ceil(bis / (B < 520 ? 5 : 10));
  for (let j = 0; j < bis; j += schritt) g += `<text x="${x(j)}" y="${H - 10}">Jahr ${j + 1}</text>`;
  g += `<path d="M${l} ${y(v.ziel)}H${B - r}" class="zielstrich"/>`;
  const enden = v.spieler.map((s, i) => ({ s, i, y: y(verlauf.at(-1)?.[i + 1] || 0) })).sort((a, b) => a.y - b.y);
  enden.forEach((e, n) => { if (n) e.y = Math.max(e.y, enden[n - 1].y + 32); });
  const zuviel = enden.at(-1).y + 14 - (H - u + 8); if (zuviel > 0) { enden.at(-1).y -= zuviel; for (let n = enden.length - 2; n >= 0; n--) enden[n].y = Math.min(enden[n].y, enden[n + 1].y - 32); }
  v.spieler.forEach((s, i) => { g += `<path d="M${verlauf.map(p => x(p[0]).toFixed(1) + ' ' + y(p[i + 1]).toFixed(1)).join('L')}" class="linie" stroke="var(--g${i})"/>`; });
  const kurz = n => { const w = n.replace(/^(Weingut|Genossenschaft|Weinhaus|Biohof) /, ''); return B < 520 && w.length > 12 ? w.slice(0, 11) + '…' : B < 520 ? w : n; };
  if (verlauf.length) for (const e of enden) { const ex = x(verlauf.at(-1)[0]), ey = y(verlauf.at(-1)[e.i + 1]); g += `<circle cx="${ex}" cy="${ey}" r="5" fill="var(--g${e.i})" class="punkt"/><path d="M${ex + 7} ${ey}L${ex + 14} ${e.y}" stroke="var(--g${e.i})"/><text x="${ex + 18}" y="${e.y - 1}" class="endname">${esc(kurz(e.s.name))}</text><text x="${ex + 18}" y="${e.y + 14}">${zahl(verlauf.at(-1)[e.i + 1])}</text>`; }
  const jahre = Array.from({ length: Math.floor(verlauf.at(-1)?.[0] || 0) }, (_, j) => verlauf.findLast(p => p[0] < j + 1 + .01));
  const offen = kasten.querySelector('details')?.open;
  kasten.innerHTML = `<svg viewBox="0 0 ${B} ${H}" height="${H}" role="img" aria-label="Punkteverlauf der vier Güter">${g}<path class="faden" d="M0 0" /></svg><div class="tipp" hidden></div><details${offen ? ' open' : ''}><summary>Als Tabelle</summary><div class="scroll"><table><thead><tr><th>Ende Jahr</th>${v.spieler.map(s => `<th>${esc(s.name)}</th>`).join('')}</tr></thead><tbody>${jahre.map((p, j) => `<tr><td>${j + 1}</td>${p.slice(1).map(q => `<td>${zahl(q)}</td>`).join('')}</tr>`).join('')}</tbody></table></div></details>`;
  const svg = kasten.firstChild, tipp = kasten.children[1], faden = svg.querySelector('.faden');
  svg.onpointermove = e => {
    if (!verlauf.length) return;
    const t = (e.clientX - svg.getBoundingClientRect().left - l) / (B - l - r) * bis, p = verlauf.reduce((a, b) => Math.abs(b[0] - t) < Math.abs(a[0] - t) ? b : a), px = x(p[0]);
    faden.setAttribute('d', `M${px} ${o}V${H - u}`); tipp.hidden = false;
    tipp.innerHTML = `<b>Jahr ${Math.floor(p[0]) + 1}, ${MONATE[Math.min(11, Math.floor((p[0] % 1) * 12 + .01))]}</b>${v.spieler.map((s, i) => [s, i]).sort((a, b) => p[b[1] + 1] - p[a[1] + 1]).map(([s, i]) => `<span class="g${i}">${esc(s.name)} ${zahl(p[i + 1])}</span>`).join('')}`;
    tipp.style.left = Math.min(Math.max(0, px + 12), B - 210) + 'px';
  };
  svg.onpointerleave = () => { tipp.hidden = true; faden.setAttribute('d', 'M0 0'); };
}

// ---- Rennen ----
const rennen = { laeuft: false, arbeitet: false, sicht: null, verlauf: [] };
// Vorausschau des Meisters im Browser; veroeffentlicht wird das Gemessene in „weitsicht“
const PLAN = { durchlaeufe: 48, weite: 28, text: '48 Durchläufen, 28 Züge weit; im Desktop-Spiel sind es 96 Durchläufe' };
const mess = { n: 0, ms: 0, max: 0 };
function zeiten(liste, spieler) {
  for (const [n, ms] of liste) if (spieler.find(s => s.name === n)?.stufe === 'Meister') { mess.n++; mess.ms += ms; mess.max = Math.max(mess.max, ms); }
  weitsichtText();
}
const sek = ms => (ms / 1000).toLocaleString('de-DE', { maximumFractionDigits: 2 });
function weitsichtText() {
  $('weitsicht').textContent = `Der Meister rechnet im Browser mit ${PLAN.text}.` + (mess.n ? ` Auf deinem Gerät braucht er im Mittel ${sek(mess.ms / mess.n)} s je Zug, höchstens ${sek(mess.max)} s.` : '');
}
async function rennenStarten() {
  if (rennen.arbeitet) return;
  const namen = [], players = [0, 1, 2, 3].map(i => {
    const c = $('rc' + i).value, s = $('rs' + i).value; let name = wahl.charaktere.find(x => x.id === c).gut;
    if (namen.includes(name)) name += ' ' + (i + 1); namen.push(name);
    return { name, regionId: $('rgebiet').value, ai: c, level: s === 'alt' ? null : s };
  });
  rennen.wert = startwert('rstart'); rennen.verlauf = [];
  rennNimm(await ruf('neu', { platz: 1, optionen: { seed: rennen.wert, rulesVersion: 2, targetPoints: 600, difficulty: 'normal', players } }));
  zeigeAnsicht('rennbahn'); scrollTo(0, 0); rennen.laeuft = true; rennLaufen();
}
function rennNimm(json) {
  const v = rennen.sicht = JSON.parse(json), p = [v.zeit, ...v.spieler.map(s => s.punkte)];
  if (rennen.verlauf.at(-1)?.[0] === p[0]) rennen.verlauf[rennen.verlauf.length - 1] = p; else rennen.verlauf.push(p);
}
function rennZeigen() {
  const v = rennen.sicht, s = v.spieler.find(x => x.id === v.sieger);
  zeichne($('renntal'), v); kurve($('kurve'), rennen.verlauf, v);
  $('renndatum').textContent = `Jahr ${v.jahr}, ${v.zug}`;
  $('laeufer').innerHTML = v.spieler.map((g, i) => `<article class="g${i}"><h3>${esc(g.name)}</h3><b class="stand">${g.pleite ? 'pleite' : zahl(g.punkte)}</b><p class="klein">${esc(charakter(g))}. ${g.ha.toLocaleString('de-DE')} ha${g.siegel ? ', Siegel ' + esc(g.siegel) : ''}</p>${g.gedanke ? `<p class="gedanke">„${rein(g.gedanke)}“</p>` : `<p class="klein">${g.stufe === 'Meister' ? 'Hat noch nicht nachgedacht.' : 'Spielt nach festen Gewohnheiten, ohne vorauszuplanen.'}</p>`}</article>`).join('');
  if (v.vorbei) $('rennstatus').textContent = s ? `${s.name} gewinnt. Startwert ${rennen.wert}` : 'Zu Ende';
  $('pause').textContent = v.vorbei ? 'Noch einmal' : rennen.laeuft ? 'Pause' : 'Weiter';
}
function rennDenkt(name) { $('rennstatus').textContent = `${name} überlegt …`; document.querySelectorAll('#renntal .schild').forEach(s => s.classList.toggle('denkend', s.dataset.gut === name)); }
async function rennLaufen() {
  if (rennen.arbeitet) return; rennen.arbeitet = true;
  try {
    rennZeigen();
    while (rennen.laeuft && !rennen.sicht.vorbei) {
      const tempo = +$('tempo').value;
      const a = await ruf('laufen', { platz: 1, hoechstens: tempo ? 1 : 4 });
      zeiten(a.zeiten, rennen.sicht.spieler); rennNimm(a.sicht); rennZeigen();
      await new Promise(f => setTimeout(f, tempo));
    }
    if (!rennen.sicht.vorbei) $('rennstatus').textContent = 'Pause';
  } catch (e) { rennen.laeuft = false; melde('Das Rennen ist stehen geblieben: ' + e.message); }
  finally { rennen.arbeitet = false; rennZeigen(); }
}

// ---- Ereignisse ----
$('los').onclick = losspielen;
$('weiterspielen').onclick = () => fortsetzen();
$('rennlos').onclick = rennenStarten;
$('pause').onclick = () => { if (rennen.sicht?.vorbei) return rennenStarten(); rennen.laeuft = !rennen.laeuft; $('pause').textContent = rennen.laeuft ? 'Pause' : 'Weiter'; if (rennen.laeuft) rennLaufen(); };
$('neuesrennen').onclick = $('rennzurueck').onclick = e => { zeigeAnsicht('uebersicht'); e.target.id === 'neuesrennen' ? $('rennen').scrollIntoView() : scrollTo(0, 0); };
$('zugende').onclick = () => zugEnde(false);
$('spulen').onclick = () => zugEnde(true);
$('verlassen').onclick = () => { if (!beschaeftigt) { zeigeAnsicht('uebersicht'); scrollTo(0, 0); } };
$('blatt').addEventListener('click', geklickt); $('hammer').addEventListener('click', geklickt);
$('blatt').addEventListener('input', feldGeaendert); $('hammer').addEventListener('input', feldGeaendert);
const oeffne = r => { reiter = r; blattZeigen(); };
$('hinweise').onclick = e => { const b = e.target.closest('[data-ziel]'); if (b) { oeffne(b.dataset.ziel); $('reiter').scrollIntoView({ block: 'start' }); $('blatt').focus({ preventScroll: true }); } };
$('reiter').onclick = e => { const b = e.target.closest('[role=tab]'); if (b) { oeffne(b.id.slice(4)); $('tab-' + reiter).focus({ preventScroll: true }); } };
$('reiter').onkeydown = e => { const d = { ArrowRight: 1, ArrowLeft: -1 }[e.key]; if (!d) return; e.preventDefault(); const i = BEREICHE.findIndex(b => b[0] === reiter); oeffne(BEREICHE[(i + d + 5) % 5][0]); $('tab-' + reiter).focus(); };
$('tal').onclick = e => { const l = e.target.closest('[data-lage]'); if (!l) return; oeffne('weinberg'); $('k-lage-' + l.dataset.lage)?.scrollIntoView({ block: 'center' }); };
let groesse; const beobachter = new ResizeObserver(() => { if (groesse !== innerWidth) { groesse = innerWidth; neuZeichnen(); } }); beobachter.observe(document.body);

async function start(daten) {
  daten = daten || {};
  standFuellen(); zeigeAnsicht('uebersicht'); weitsichtText();
  try {
    await verbinden();
    wahl = JSON.parse(await ruf('auswahl'));
    await ruf('planung', PLAN);
  } catch (e) {
    $('ladetext').textContent = 'Die Spielregeln konnten nicht geladen werden. Lade die Seite neu oder nimm einen aktuellen Browser. (' + e.message + ')'; $('ladebalken').hidden = true; return;
  }
  uebersichtFuellen(); $('ladung').hidden = true; $('los').disabled = $('rennlos').disabled = false; angebot();
  // Nach einer neuen Fassung der Seite geht es dort weiter, wo man war
  if (daten.partie?.stand && daten.ansicht === 'spiel') await fortsetzen(daten.partie);
  document.body.dataset.bereit = '1';
}
const hot = window.claude?.hot;
hot?.snapshot?.(() => ({ ansicht, partie: gesichert }));
if (hot?.ready) hot.ready(start); else start(hot?.data);
