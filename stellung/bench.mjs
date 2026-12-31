import { readFileSync } from 'node:fs';
import { parseArgs } from 'node:util';
import { arbeiter, pfad, sitzung } from './knoten.mjs';

const { values: o } = parseArgs({
  options: {
    anzahl: { type: 'string', default: '60' },
    ab: { type: 'string', default: '0' },
    budgets: { type: 'string', default: '600,1800,5000' },
    kaempfe: { type: 'string' },
    pruefung: { type: 'string', default: '600' },
    kerne: { type: 'string', default: '4' },
    samen: { type: 'string', default: '1' },
    fehler: { type: 'boolean', default: false },
    plan: { type: 'string' },
    roh: { type: 'boolean', default: false },
  },
});

const zufall = (samen) => {
  let a = samen >>> 0;
  const next = () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
  return { next, int: (n) => Math.floor(next() * n), chance: (p) => next() < p };
};

const comps = JSON.parse(readFileSync(pfad('../app/Resources/comps_alle.json'), 'utf8')).comps;
const s = sitzung({ kerne: Number(o.kerne) });
const spiel = JSON.parse(s.text);
const karte = s.stellung.intern.wissen().karte;
if (o.plan) Object.assign(s.stellung.intern.plan, JSON.parse(o.plan));

const brett = (i) =>
  comps[i].aufstellung.map((a) => ({
    unit: a.bild,
    sterne: a.sterne ?? 2,
    items: (comps[i].items.find((x) => x.unit.bild === a.bild)?.items ?? []).map((x) => x.bild).slice(0, 3),
    row: a.row,
    col: a.col,
  }));

function verschiebe(units, zuege, rng) {
  const out = units.map((u) => ({ ...u }));
  for (let z = 0; z < zuege; z++) {
    const u = out[rng.int(out.length)];
    for (let v = 0; v < 30; v++) {
      const row = rng.chance(0.65) ? u.row : Math.max(0, Math.min(3, u.row + (rng.chance(0.5) ? 1 : -1)));
      const col = rng.int(7);
      if (row === u.row && col === u.col) continue;
      const a = out.find((x) => x !== u && x.row === row && x.col === col);
      if (a) Object.assign(a, { row: u.row, col: u.col });
      Object.assign(u, { row, col });
      break;
    }
  }
  return out;
}
const spiegle = (units) => units.map((u) => ({ ...u, col: 6 - u.col }));

function verlesen(units, rng) {
  let out = units.map((u) => ({ ...u, items: u.items.filter(() => !rng.chance(0.25)), sterne: rng.chance(0.3) ? 0 : u.sterne }));
  for (let k = 1 + rng.int(2); k > 0 && out.length > 3; k--) {
    const i = rng.int(out.length);
    if (rng.chance(0.5)) out.splice(i, 1);
    else {
      const kosten = spiel.daten.units.find((d) => d.id === karte.einheit(out[i].unit))?.cost;
      const wahl = spiel.daten.units.filter((d) => d.shop && d.cost === kosten);
      out[i] = { ...out[i], unit: wahl[rng.int(wahl.length)].id.toLowerCase().replace(/^da_(19_)?/, '').replace(/19(?=_|$)/, '') };
    }
  }
  return out;
}

const fertigeBretter = (units) => ({
  level: Math.max(8, units.length),
  health: 60,
  gold: 30,
  augments: [],
  units: units.map((u) => ({ id: karte.einheit(u.unit), star: u.sterne, row: u.row, col: u.col, items: u.items.map((i) => karte.item(i)).filter(Boolean) })),
});

const pruefer = Array.from({ length: Number(o.kerne) }, () => arbeiter(s.stellung.intern.arbeiterQuelle));
await Promise.all(
  pruefer.map(
    (w) =>
      new Promise((r) => {
        w.onmessage = (e) => e.data.art === 'bereit' && r();
        w.postMessage({ art: 'spiel', text: s.text });
      }),
  ),
);
let pruefLauf = 0;
async function pruefe(ich, gegner, plaetze, rng) {
  const n = Number(o.pruefung);
  const bretter = [];
  for (let k = 0; k < n; k++) {
    const u = verschiebe(gegner[k % gegner.length], 2, rng);
    bretter.push(fertigeBretter(rng.chance(0.25) ? spiegle(u) : u));
  }
  const lauf = ++pruefLauf;
  const lage = { stage: 4, round: 5, ich: fertigeBretter(ich), bretter };
  const m = ich.length;
  const samen = rng.int(1e9);
  return Promise.all(
    plaetze.map(async (p) => {
      const werte = new Float64Array(n);
      await Promise.all(
        pruefer.map((w, t) => {
          const nummern = [];
          for (let k = t; k < n; k += pruefer.length) nummern.push(k);
          const auftraege = new Int32Array(nummern.length * (m + 2));
          nummern.forEach((k, j) => {
            auftraege.set(p, j * (m + 2));
            auftraege[j * (m + 2) + m] = k;
            auftraege[j * (m + 2) + m + 1] = samen + k;
          });
          return new Promise((r) => {
            const teil = `${plaetze.indexOf(p)}:${t}`;
            const hoer = (data) => {
              if (data.teil !== teil) return;
              w.hoerer.delete(hoer);
              nummern.forEach((k, j) => (werte[k] = data.werte[j * 3]));
              r();
            };
            if (!w.hoerer) {
              w.hoerer = new Set();
              w.onmessage = (e) => w.hoerer.forEach((h) => h(e.data));
            }
            w.hoerer.add(hoer);
            if (w.lauf !== lauf) w.postMessage({ art: 'lage', lauf: (w.lauf = lauf), lage });
            w.postMessage({ art: 'kaempfe', lauf, teil, auftraege });
          });
        }),
      );
      return werte;
    }),
  );
}

const anwenden = (ich, zuege) => {
  const u = ich.map((x) => ({ ...x }));
  for (const z of zuege) {
    const a = u[z.unit];
    if (a.row !== z.von[0] || a.col !== z.von[1]) throw new Error('Zugfolge passt nicht');
    if (z.tausch !== null) Object.assign(u[z.tausch], { row: a.row, col: a.col });
    else if (u.some((x) => x.row === z.nach[0] && x.col === z.nach[1])) throw new Error('Zielfeld belegt');
    Object.assign(a, { row: z.nach[0], col: z.nach[1] });
  }
  return u.map((x) => x.row * 7 + x.col);
};

const budgets = o.budgets.split(',').map(Number);
const ergebnisse = budgets.map(() => []);
await new Promise((r) => setTimeout(r, 1500));
for (let lage = Number(o.ab); lage < Number(o.ab) + Number(o.anzahl); lage++) {
  const rng = zufall(Number(o.samen) * 100003 + lage);
  const a = rng.int(comps.length);
  const andere = [];
  while (andere.length < 3) {
    const b = rng.int(comps.length);
    if (b !== a && !andere.includes(b)) andere.push(b);
  }
  const ich = brett(a);
  const gemerkt = andere.map((b) => {
    const u = verschiebe(brett(b), 2, rng);
    return rng.chance(0.5) ? spiegle(u) : u;
  });
  const gesehen = o.fehler ? gemerkt.map((g) => verlesen(g, rng)) : gemerkt;
  for (let k = 0; k < budgets.length; k++) {
    const anfrage = {
      nr: lage * 10 + k,
      stage: 4,
      round: 5,
      budgetMs: budgets[k],
      samen: lage + 1,
      maxZuege: 3,
      ...(o.kaempfe ? { maxKaempfe: Number(o.kaempfe.split(',')[k]) } : {}),
      ich: { level: Math.max(8, ich.length), hp: 60, gold: 30, augments: [], units: ich },
      gegner: gesehen.map((units, i) => ({ name: `g${i + 1}`, gewicht: 1, alter: 1, bekannt: true, level: gemerkt[i].length, units })),
    };
    const e = await s.rechne(anfrage);
    if (e.art !== 'fertig') throw new Error(e.grund);
    const jetzt = ich.map((x) => x.row * 7 + x.col);
    const nach = anwenden(ich, e.zuege);
    const frei = anwenden(ich, e.frei.zuege);
    if (e.zuege.length > 3) throw new Error('zu viele Züge');
    const [v, n, f] = await pruefe(ich, gemerkt, [jetzt, nach, frei], zufall(lage * 7 + 991));
    const mittel = (x) => x.reduce((p, q) => p + q, 0) / x.length;
    const d = v.map((x, i) => n[i] - x);
    const md = mittel(d);
    const se = Math.sqrt(d.reduce((p, q) => p + (q - md) ** 2, 0) / (d.length - 1) / d.length);
    ergebnisse[k].push({ lage, vor: mittel(v), nach: mittel(n), frei: mittel(f), rat: e.zuege.length > 0, ratFrei: e.frei.zuege.length > 0, se, ms: e.ms, kaempfe: e.kaempfe, gesagtVor: e.vorher.quote, gesagtNach: e.nachher.quote });
  }
  if (lage % 10 === 9) process.stderr.write(`${lage + 1} `);
}
s.ende();
pruefer.forEach((w) => w.terminate());

const mittel = (x) => x.reduce((p, q) => p + q, 0) / x.length;
const spanne = (x) => {
  const m = mittel(x);
  const se = Math.sqrt(x.reduce((p, q) => p + (q - m) ** 2, 0) / Math.max(1, x.length - 1) / x.length);
  return `${(100 * m).toFixed(1)} [${(100 * (m - 1.96 * se)).toFixed(1)}; ${(100 * (m + 1.96 * se)).toFixed(1)}]`;
};
budgets.forEach((b, k) => {
  const r = ergebnisse[k];
  const rat = r.filter((x) => x.rat);
  console.log(
    `Budget ${o.kaempfe ? o.kaempfe.split(',')[k] + ' Kämpfe' : b + ' ms'}${o.fehler ? ' mit Lesefehlern' : ''}: n=${r.length}, vorher ${spanne(r.map((x) => x.vor))}, nachher ${spanne(r.map((x) => x.nach))}, Gewinn ${spanne(r.map((x) => x.nach - x.vor))}, frei ${spanne(r.map((x) => x.frei))}`,
  );
  const schaetz = r.map((x) => x.gesagtVor - x.vor);
  console.log(`  Schätzung des Rechners für die jetzige Aufstellung minus Wahrheit: ${spanne(schaetz)} Punkte, im Betrag ${(100 * mittel(schaetz.map(Math.abs))).toFixed(1)}`);
  console.log(
    `  Rat in ${rat.length}/${r.length} Lagen; mit Rat schlechter: ${rat.filter((x) => x.nach < x.vor).length}, davon klar (< -2 SE): ${rat.filter((x) => x.nach - x.vor < -2 * x.se).length}; Gewinn mit Rat ${rat.length ? spanne(rat.map((x) => x.nach - x.vor)) : '-'}; frei schlechter: ${r.filter((x) => x.ratFrei && x.frei < x.vor).length}; Ansage-Fehler nachher ${rat.length ? (100 * mittel(rat.map((x) => x.gesagtNach - x.nach))).toFixed(1) : '-'} Punkte; Zeit ${mittel(r.map((x) => x.ms)).toFixed(0)} ms (max ${Math.max(...r.map((x) => x.ms))}), ${mittel(r.map((x) => x.kaempfe)).toFixed(0)} Kämpfe`,
  );
});
if (o.roh) console.log(JSON.stringify(ergebnisse));
