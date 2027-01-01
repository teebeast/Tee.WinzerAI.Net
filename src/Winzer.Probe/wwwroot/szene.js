// Das Tal mit den vier Gütern. Alles ist gezeichnet; Jahreszeit, Wetter und der Zustand jeder Lage bestimmen das Bild.
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => '&#' + c.charCodeAt(0) + ';');
const wuerfel = n => { let s = n * 9301 + 49297; return () => (s = (s * 9301 + 49297) % 233280) / 233280; };

// Je Aufteilung: Hang (oben links, oben rechts, unten rechts, unten links), Bogen, Haus, Schild in Prozent
const BREIT = {
  w: 1600, h: 620, himmel: 205,
  fluss: 'M905 250 C860 285 1010 300 1010 335 C1010 372 640 368 560 408 C470 452 800 470 1120 476 C1400 482 1500 520 1640 560 L1640 470 C1480 440 1330 428 1200 424 C980 416 820 418 860 392 C920 356 1130 362 1120 318 C1112 284 960 280 930 250 Z',
  gut: [
    { hang: [[120, 440], [830, 455], [980, 612], [-40, 612]], bogen: 26, haus: [1130, 560, 1.5], schild: [70.5, 71.5] },
    { hang: [[60, 232], [400, 226], [470, 372], [20, 392]], bogen: 26, haus: [520, 360, .86], schild: [32.5, 34] },
    { hang: [[640, 206], [840, 200], [830, 296], [600, 318]], bogen: 18, haus: [898, 262, .62], schild: [56, 22] },
    { hang: [[1240, 214], [1560, 226], [1610, 384], [1200, 372]], bogen: 26, haus: [1150, 352, .86], schild: [72, 34] },
  ],
};
const SCHMAL = {
  w: 800, h: 780, himmel: 210,
  fluss: 'M395 262 C360 300 470 330 440 372 C410 416 250 430 190 474 C130 520 420 520 830 560 L830 478 C600 470 380 470 420 440 C470 402 560 400 540 350 C520 312 430 300 425 262 Z',
  gut: [
    { hang: [[60, 570], [560, 570], [700, 772], [-60, 772]], bogen: 26, haus: [660, 662, 1.3], schild: [78, 71] },
    { hang: [[10, 262], [250, 254], [262, 400], [-20, 430]], bogen: 22, haus: [316, 392, .8], schild: [22, 31] },
    { hang: [[300, 216], [470, 212], [462, 292], [280, 306]], bogen: 14, haus: [516, 262, .56], schild: [52, 18] },
    { hang: [[580, 276], [820, 268], [840, 440], [560, 424]], bogen: 22, haus: [622, 446, .74], schild: [78, 31.5] },
  ],
};

function jahreszeit(m) {
  if (m === 12 || m <= 2) return { art: 'winter', boden: '#e9eef4', wiese: '#dfe7ef', fern: ['#b9c9da', '#cdd8e4'], weiss: '#74594b', rot: '#6a4a45', himmel: ['#8fb2d1', '#f2e9e4'], baum: '#8d8f98' };
  if (m <= 4) return { art: 'fruehling', boden: '#9dbb4c', wiese: '#86b04a', fern: ['#8db0b8', '#a9c58a'], weiss: m === 4 ? '#94b83c' : '#7a5a45', rot: m === 4 ? '#94b83c' : '#704d44', himmel: ['#58b0dd', '#fbeedd'], baum: '#f3c7d6' };
  if (m <= 8) return { art: 'sommer', boden: '#a5ab4b', wiese: '#6da344', fern: ['#6f9fae', '#7fb072'], weiss: '#2c7a35', rot: '#25693a', himmel: ['#2f97d8', '#ffeec2'], baum: '#2f7a3d' };
  if (m === 9) return { art: 'herbst', boden: '#b9a548', wiese: '#8fa640', fern: ['#7b9aa8', '#a3ac5b'], weiss: '#86962a', rot: '#7c5a2c', himmel: ['#4c9bcd', '#ffe3b0'], baum: '#b0902a' };
  if (m === 10) return { art: 'herbst', boden: '#c09a45', wiese: '#a5a040', fern: ['#8a90a5', '#bf9a4e'], weiss: '#e5a512', rot: '#b2202c', himmel: ['#5c8fbd', '#ffd49a'], baum: '#d9661f' };
  return { art: 'spaet', boden: '#a58a58', wiese: '#93905a', fern: ['#8b90a2', '#a59a78'], weiss: '#b97d1a', rot: '#86202b', himmel: ['#7d93ab', '#f3dcc4'], baum: '#9b5a2e' };
}

function flaeche(g) {
  const [a, b, c, d] = g.hang;
  return (u, v) => {
    const x = (a[0] * (1 - u) + b[0] * u) * (1 - v) + (d[0] * (1 - u) + c[0] * u) * v;
    const y = (a[1] * (1 - u) + b[1] * u) * (1 - v) + (d[1] * (1 - u) + c[1] * u) * v;
    return [x, y - g.bogen * Math.sin(Math.PI * u) * (1 - v * .7)];
  };
}
const p = ([x, y]) => x.toFixed(1) + ' ' + y.toFixed(1);

function lage(at, l, u0, u1, z, gross) {
  const s = 6, oben = [], unten = [];
  for (let i = 0; i <= s; i++) { const u = u0 + (u1 - u0) * i / s; oben.push(p(at(u, 0))); unten.unshift(p(at(u, 1))); }
  const winter = z.art === 'winter', brache = l.stand === 'brache';
  let r = `<path d="M${oben.join('L')}L${unten.join('L')}Z" fill="${brache ? (winter ? '#d6d3d1' : '#96683f') : z.boden}"/>`;
  const reihen = Math.max(2, Math.round((u1 - u0) * (gross ? 40 : 26)));
  const w = gross ? 9 : 4.4, laub = l.rot ? z.rot : z.weiss;
  let d = '', dv = '', dh = '';
  for (let i = 0; i < reihen; i++) {
    const u = u0 + (u1 - u0) * (i + .5) / reihen, a = at(u, .03), m = at(u, .45), b = at(u, .97);
    d += `M${p(a)}L${p(m)}`; dv += `M${p(m)}L${p(b)}`; dh += `M${p([m[0] - w * .22, m[1] - w * .2])}L${p([b[0] - w * .3, b[1] - w * .25])}`;
  }
  const strich = (weg, farbe, breite, extra = '') => `<path d="${weg}" fill="none" stroke="${farbe}" stroke-width="${breite}" ${extra}/>`;
  if (brache) return r + strich(d + dv, winter ? '#b9aca3' : '#7a5231', w * .28) + strich(dv, winter ? '#c9c2bc' : '#8da04a', w * .5, `stroke-dasharray="1 ${w * 5}" stroke-linecap="round"`);
  if (l.stand === 'jung') return r + strich(d + dv, '#7a5a3c', w * .5, `stroke-dasharray="1 ${w * 1.6}" stroke-linecap="round"`) + (winter ? '' : strich(dv, '#7fbf45', w * .6, `stroke-dasharray="1 ${w * 2.6}" stroke-linecap="round"`));
  const kahl = winter || (z.art === 'fruehling' && laub !== '#94b83c');
  if (kahl) r += strich(d + dv, laub, w * .3) + strich(d + dv, laub, w * .55, `stroke-dasharray="1.5 ${w * 1.3}"`);
  else {
    const duenn = l.stand === 'gelesen' ? .6 : 1;
    r += strich(d, '#00000033', w * .75 * duenn, `transform="translate(${w * .3} ${w * .25})"`) + strich(dv, '#00000033', w * 1.05 * duenn, `transform="translate(${w * .35} ${w * .3})"`);
    r += strich(d, laub, w * .7 * duenn, l.stand === 'gelesen' ? `stroke-dasharray="${w} ${w * .6}"` : '') + strich(dv, laub, w * duenn, l.stand === 'gelesen' ? `stroke-dasharray="${w} ${w * .7}"` : '');
    r += strich(dh, '#ffffff55', w * .32 * duenn, `stroke-dasharray="${w * .9} ${w * .5}"`);
    if (l.reife > 0 && l.stand !== 'gelesen') r += strich(dv, l.rot ? '#4a1450' : '#f3ec8a', w * .5, `stroke-dasharray="0 ${w * 1.9}" stroke-linecap="round" transform="translate(${w * .25} 0)"`);
  }
  if (l.stand === 'eiswein') r += strich(dv, '#cfeaff', w * .5, `stroke-dasharray="0 ${w * 1.5}" stroke-linecap="round"`);
  if (l.netz) r += `<path d="M${oben.join('L')}L${unten.join('L')}Z" fill="#ffffff" fill-opacity=".16" stroke="#fff" stroke-opacity=".7" stroke-dasharray="4 4"/>`;
  return r;
}

function baum(x, y, s, z) {
  const kahl = z.art === 'winter';
  return `<g transform="translate(${x} ${y}) scale(${s})"><ellipse cx="6" cy="1" rx="16" ry="4" fill="#0002"/><path d="M-2 0L-1-18H1L2 0Z" fill="#5b3b28"/>${kahl
    ? '<path d="M0-14L-10-32M0-16L9-34M0-20V-40M-5-23L-12-24M5-25L12-24" stroke="#6b5147" stroke-width="2" fill="none"/>'
    : `<circle cy="-28" r="15" fill="${z.baum}"/><circle cx="-9" cy="-20" r="10" fill="${z.baum}"/><circle cx="10" cy="-20" r="10" fill="${z.baum}"/><path d="M-12-32A15 15 0 0 1 4-42A18 18 0 0 0-12-22Z" fill="#fff" opacity=".28"/>`}</g>`;
}

const DACH = ['var(--g0)', 'var(--g1)', 'var(--g2)', 'var(--g3)'];
function hausteil(x, b, h, dach, farbe, winter, fach) {
  const o = 6;
  let r = `<path d="M${x} 0V${-h}H${x + b}V0Z" fill="#fff6e6"/><path d="M${x + b * .62} 0V${-h}H${x + b}V0Z" fill="#0002"/>`;
  if (fach) r += `<path d="M${x} ${-h}V0M${x + b} ${-h}V0M${x} ${-h * .5}H${x + b}M${x + b * .33} ${-h}V0M${x + b * .66} ${-h}V0M${x} ${-h * .5}L${x + b * .33} 0M${x + b} ${-h * .5}L${x + b * .66} 0" stroke="#5b2f22" stroke-width="2.4" fill="none"/>`;
  r += `<path d="M${x - o} ${-h}L${x + b * .18} ${-h - dach}H${x + b * .82}L${x + b + o} ${-h}Z" fill="${farbe}"/><path d="M${x + b * .55} ${-h}L${x + b * .55} ${-h - dach}H${x + b * .82}L${x + b + o} ${-h}Z" fill="#0003"/>`;
  if (winter) r += `<path d="M${x - o + 3} ${-h - 4}L${x + b * .18} ${-h - dach - 3}H${x + b * .82}L${x + b * .9} ${-h - dach * .55}Q${x + b * .5} ${-h - dach * .3} ${x - o + 3} ${-h - 4}Z" fill="#fff"/>`;
  return r;
}
const fenster = (...f) => f.map(([x, y, b = 7, h = 9]) => `<rect x="${x}" y="${y}" width="${b}" height="${h}" rx="1" class="fenster"/>`).join('');

function gut(i, [x, y, s], g, z) {
  const w = z.art === 'winter', f = g.pleite ? '#8b8790' : DACH[i];
  let r = `<g transform="translate(${x} ${y}) scale(${s})"><ellipse cx="22" cy="3" rx="92" ry="9" fill="#0002"/>`;
  if (i === 0) r += hausteil(28, 58, 30, 24, f, w) + '<path d="M44 0V-20H68V0Z" fill="#6b3423"/><path d="M56 0V-20" stroke="#3c1a11"/>' + hausteil(-52, 62, 44, 34, f, w, 1) + fenster([-44, -38], [-24, -38], [-4, -38], [-44, -17]) + '<path d="M-26 0V-17H-14V0Z" fill="#6b3423"/>';
  else if (i === 1) r += hausteil(-46, 84, 34, 20, f, w) + `<path d="M-6 0V-70H18V0Z" fill="#fff6e6"/><path d="M8 0V-70H18V0Z" fill="#0002"/><path d="M-10-70L6-100L22-70Z" fill="${f}"/>` + fenster([-38, -26], [-22, -26], [24, -26], [2, -60], [2, -38]) + '<path d="M0 0V-16H12V0Z" fill="#6b3423"/>';
  else if (i === 2) r += hausteil(-56, 112, 26, 24, f, w) + fenster([-46, -20], [-30, -20], [18, -20], [34, -20]) + '<path d="M-10 0V-19H8V0Z" fill="#6b3423"/>' + `<path d="M62 0V-44A10 10 0 0 1 82-44V0Z" fill="#cfd4da"/><path d="M73 0V-53A10 10 0 0 1 82-44V0Z" fill="#0002"/>`;
  else r += hausteil(-34, 60, 56, 30, f, w, 1) + fenster([-26, -48], [-6, -48], [14, -48], [-26, -22], [14, -22]) + '<path d="M-10 0V-18H4V0Z" fill="#6b3423"/>' + hausteil(34, 36, 22, 16, f, w) + fenster([46, -15]);
  const bau = [...(g.bauten || []), ...(g.vinothek ? ['vinothek'] : [])];
  bau.forEach((b, k) => {
    r += `<g transform="translate(${98 + k * 40} ${4 + k % 2 * 5}) scale(.8)">`;
    if (b === 'vinothek') r += `<path d="M-18 0V-24H18V0Z" fill="#aee0ee"/><path d="M-18-24H18M-6 0V-24M6 0V-24" stroke="#2d5f70" stroke-width="2"/><path d="M-22-24L0-36L22-24Z" fill="${f}"/>`;
    else if (b === 'brennerei') r += hausteil(-16, 30, 22, 14, f, w) + '<path d="M8-30V-54H15V-26Z" fill="#a14a33"/><path d="M11-58q-8-8 2-14t0-14" stroke="#fff" stroke-width="4" opacity=".7" fill="none"/>';
    else if (b === 'schatzkammer') r += '<path d="M-20 0Q-20-30 0-30T20 0Z" fill="#8a8f77"/><path d="M-9 0V-12A9 9 0 0 1 9-12V0Z" fill="#3c1a11"/><circle cy="-10" r="2" fill="#ffd02e"/>';
    else r += hausteil(-18, 36, b === 'gaestehaus' ? 36 : 22, 16, f, w) + fenster([-12, -16], [4, -16]) + (b === 'gaestehaus' ? fenster([-12, -31], [4, -31]) : '<path d="M22 0V-20M34 0V-20M18-20H40" stroke="#6b3423" stroke-width="3"/>');
    r += '</g>';
  });
  if (g.pleite) r += '<path d="M-44-34L20-6M-44-6L20-34" stroke="#4b3a32" stroke-width="6"/>';
  return r + '</g>';
}

export function zeichne(kasten, v, { ich = 0, schilder = true } = {}) {
  const L = kasten.clientWidth && kasten.clientWidth < 620 ? SCHMAL : BREIT, z = jahreszeit(v.monat), rnd = wuerfel(7);
  const { w, h, himmel: H } = L, winter = z.art === 'winter', nass = v.wetterArt === 'nass';
  let r = `<defs><linearGradient id="${kasten.id}h" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${nass ? '#7a8fa3' : z.himmel[0]}"/><stop offset="1" stop-color="${nass ? '#d5dadd' : z.himmel[1]}"/></linearGradient><linearGradient id="${kasten.id}f" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#9ed3e6"/><stop offset="1" stop-color="${winter ? '#5f8fae' : '#1f7fa6'}"/></linearGradient></defs>`;
  r += `<rect width="${w}" height="${H + 120}" fill="url(#${kasten.id}h)"/>`;
  if (!nass) r += `<circle cx="${w * .8}" cy="${winter ? 120 : 74}" r="${winter ? 26 : 36}" class="sonne"/>`;
  for (const [x, y, s] of [[.14, 58, 1.1], [.45, 40, .8], [.68, 92, .7], [.93, 48, .9]]) r += `<path transform="translate(${w * x} ${y}) scale(${s})" d="M-60 0A20 20 0 0 1-32-20A28 28 0 0 1 20-24A22 22 0 0 1 58 0Z" fill="#fff" opacity="${nass ? .55 : .85}"/>`;
  // Ferne Höhen mit Burg
  r += `<path d="M0 ${H - 20}C${w * .12} ${H - 90} ${w * .22} ${H - 74} ${w * .34} ${H - 30}S${w * .56} ${H - 84} ${w * .7} ${H - 44}S${w * .9} ${H - 100} ${w} ${H - 50}V${H + 120}H0Z" fill="${z.fern[0]}"/>`;
  r += `<g transform="translate(${w * .2} ${H - 74}) scale(.9)" fill="${z.fern[0]}"><path d="M-26 8V-14H-20V-20H-14V-14H-4V-38H-8V-44H-4V-40H2V-44H6V-40H12V-44H14V-14H28V8Z"/></g>`;
  r += `<path d="M0 ${H + 26}C${w * .1} ${H - 26} ${w * .24} ${H - 18} ${w * .4} ${H + 12}S${w * .64} ${H - 26} ${w * .78} ${H + 4}S${w * .94} ${H - 18} ${w} ${H + 6}V${h}H0Z" fill="${z.fern[1]}"/>`;
  r += `<path d="M0 ${H + 92}Q${w * .3} ${H + 40} ${w * .56} ${H + 74}T${w} ${H + 80}V${h}H0Z" fill="${z.wiese}"/>`;
  r += `<path d="${L.fluss}" fill="url(#${kasten.id}f)"/>`;
  r += `<path d="${L.fluss}" fill="none" stroke="#fff" stroke-opacity=".45" stroke-width="2.5" stroke-dasharray="46 60"/>`;
  // Dorf am Ufer
  const dx = L === BREIT ? 1010 : 470, dy = L === BREIT ? 398 : 462;
  r += `<g transform="translate(${dx} ${dy}) scale(.62)"><path d="M8 0V-46H22V0Z" fill="#fff6e6"/><path d="M4-46L15-86L26-46Z" fill="#5a6470"/>${[-62, -34, 34, 62].map((x, k) => hausteil(x, 24, 14 + k % 2 * 5, 13, ['#c8553d', '#a8442f'][k % 2], winter)).join('')}</g>`;
  r += `<g transform="translate(${L === BREIT ? 1270 : 330} ${L === BREIT ? 446 : 474})"><path d="M-34 0H36L26 10H-26Z" fill="#7a2f1d"/><path d="M-16 0V-9H12V0Z" fill="#fff6e6"/><path d="M-40 13H42" stroke="#fff" stroke-opacity=".6" stroke-width="2"/></g>`;
  for (let k = 0; k < 9; k++) { const x = w * (.05 + k * .115), y = H + 74 + rnd() * 16; r += baum(x, y, .4 + rnd() * .2, z); }
  // Güter von hinten nach vorn; die eigenen Lagen liegen vorn
  const reihe = v.spieler.map((g, i) => [g, (i - ich + v.spieler.length) % v.spieler.length]).sort((a, b) => L.gut[a[1]].hang[2][1] - L.gut[b[1]].hang[2][1]);
  for (const [g, platz] of reihe) {
    const O = L.gut[platz], at = flaeche(O), i = v.spieler.indexOf(g), vorn = platz === 0;
    const [a, b, c, d] = O.hang, rand = vorn ? 26 : 14;
    const rueck = Array.from({ length: 9 }, (_, k) => p(at(k / 8, 0).map((q, n) => n ? q - rand * .5 : q + (k / 8 - .5) * rand * 2)));
    r += `<path d="M${rueck.join('L')}L${p([c[0] + rand * 2, c[1] + rand])}L${p([d[0] - rand * 2, d[1] + rand])}Z" fill="${z.wiese}"/><path d="M${rueck.join('L')}L${p([c[0] + rand * 2, c[1] + rand])}L${p([d[0] - rand * 2, d[1] + rand])}Z" fill="#0001"/>`;
    const summe = g.lagen.reduce((n, l) => n + Math.sqrt(l.ha), 0) || 1, fuge = .012;
    let u = 0;
    for (const l of g.lagen) {
      const du = Math.sqrt(l.ha) / summe, inhalt = lage(at, l, u + fuge / 2, u + du - fuge / 2, z, vorn);
      r += vorn ? `<g class="lage" data-lage="${esc(l.id)}"><title>${esc(l.name)}: ${esc(l.sorte || 'Brache')}</title>${inhalt}</g>` : inhalt;
      if (l.stand === 'tragend' && v.monat >= 9 && v.monat <= 11) {
        for (let k = 0; k < (vorn ? 2 : 1); k++) { const [x, y] = at(u + du * (.3 + k * .4), .5 + k * .25), s = vorn ? 1.25 : .7; r += `<g transform="translate(${x} ${y}) scale(${s})"><path d="M-4 0V-11A4 4 0 0 1 4-11V0Z" fill="${['#1d4e7a', '#b3125f', '#e9e2d0'][k + i & 1]}"/><circle cy="-17" r="4" fill="#e9b48f"/><path d="M-6-18H6L3-22H-3Z" fill="#e6c35a"/><path d="M5-10H14L12 0H7Z" fill="#8a5a2f"/></g>`; }
      }
      u += du;
    }
    if (winter) r += `<path d="M${rueck.join('L')}" fill="none" stroke="#fff" stroke-width="${vorn ? 10 : 6}" stroke-linecap="round"/>`;
    const [hx, hy, hs] = O.haus;
    if (vorn) r += `<ellipse cx="${hx + 40}" cy="${hy + 34}" rx="${L === BREIT ? 330 : 230}" ry="64" fill="${z.wiese}"/><ellipse cx="${hx + 30}" cy="${hy + 12}" rx="150" ry="16" fill="${winter ? '#cfd6dd' : '#d9bd84'}"/>`;
    r += baum(hx - 78 * hs, hy - 2, hs * .9, z) + gut(i, O.haus, g, z) + baum(hx + 100 * hs, hy + 12 * hs, hs * 1.05, z);
  }
  if (winter) { for (let k = 0; k < 90; k++) r += `<circle cx="${(rnd() * w).toFixed()}" cy="${(rnd() * h).toFixed()}" r="${(1 + rnd() * 2.4).toFixed(1)}" fill="#fff" opacity=".85"/>`; }
  else if (nass) { let d = ''; for (let k = 0; k < 110; k++) { const x = rnd() * w, y = rnd() * h; d += `M${x.toFixed()} ${y.toFixed()}l-6 18`; } r += `<path d="${d}" stroke="#eaf4fb" stroke-width="1.6" opacity=".55"/>`; }
  else if (z.art === 'herbst') r += `<path d="M${w * .3} 84q8-8 14 0q6-8 14 0M${w * .33} 104q7-7 12 0q5-7 12 0M${w * .36} 82q7-7 12 0q5-7 12 0" stroke="#41454f" stroke-width="2.4" fill="none"/>`;
  r += `<rect width="${w}" height="${h}" class="nacht"/>`;
  let svg = kasten.querySelector('svg');
  if (!svg) { kasten.innerHTML = '<svg role="img"></svg><div class="schilder"></div>'; svg = kasten.firstChild; }
  svg.setAttribute('viewBox', `0 0 ${w} ${h}`); kasten.style.aspectRatio = `${w}/${h}`;
  svg.setAttribute('aria-label', `Tal mit ${v.spieler.length} Weingütern, ${v.zug || ''}`);
  svg.innerHTML = r;
  kasten.lastChild.innerHTML = schilder ? v.spieler.map((g, i) => { const [x, y] = L.gut[(i - ich + v.spieler.length) % v.spieler.length].schild; return `<div class="schild g${i}" data-gut="${esc(g.name)}" style="left:${x}%;top:${y}%"><b>${esc(g.name)}</b><span>${g.pleite ? 'pleite' : esc(g.punkte) + (g.punkte === 1 ? ' Punkt' : ' Punkte')}</span>${g.merkmal && !g.pleite ? `<small>${esc(g.merkmal)}</small>` : ''}${v.spruch?.gut === g.id ? `<span class="spruch">„${esc(v.spruch.text)}“</span>` : ''}</div>`; }).join('') : '';
}
