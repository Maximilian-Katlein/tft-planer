import type { Auftrag, Reihe, Wissen } from './anfrage.ts';
import { Rng } from './engine/rng.ts';
import { BREITE } from './kampf.ts';
import { type Platz, schluessel, versetze, zugzahl } from './zuege.ts';

export const PLAN = {
  rand: 0.25,
  schluss: 0.3,
  erst: 4,
  stufen: [10, 24],
  sieb: 0.25,
  runden: 4,
  eltern: 10,
  kinder: 36,
  halt: 6,
  finale: 6,
  schwelle: 0.03,
};

export type Plan = typeof PLAN;

export interface Kandidat {
  p: Platz;
  zuege: number;
  n: number;
  summe: number;
}

export interface Stand {
  auftrag: Auftrag;
  wissen: Wissen;
  reihe: Reihe;
  jetzt: Platz;
  kaempfe(auftraege: Int32Array): Promise<Float64Array | null>;
  rest(): number;
  melde(basis: { p: Platz; werte: Float64Array; n: number }): void;
}

export const wertung = (werte: Float64Array, k: number): number => werte[k * BREITE]! + PLAN.rand * werte[k * BREITE + 1]!;

export function auftraege(reihe: Reihe, liste: { p: Platz; von: number; bis: number }[]): Int32Array {
  const n = liste[0]?.p.length ?? 0;
  const anzahl = liste.reduce((s, x) => s + Math.max(0, x.bis - x.von), 0);
  const out = new Int32Array(anzahl * (n + 2));
  const szenarien = reihe.szenarien(liste.reduce((s, x) => Math.max(s, x.bis), 0));
  let ab = 0;
  for (const { p, von, bis } of liste) {
    for (let i = von; i < bis; i++) {
      out.set(p, ab);
      out[ab + n] = szenarien[i]!.brett;
      out[ab + n + 1] = szenarien[i]!.seed;
      ab += n + 2;
    }
  }
  return out;
}

const REIHEN = { tank: [9, 3, 0.3, 0.3], nah: [3, 3, 2, 1], kurz: [0.3, 4, 4, 1], fern: [0.2, 0.5, 2, 9] };

export async function suche(stand: Stand): Promise<{ begrenzt: Platz; frei: Platz }> {
  const { auftrag, wissen, jetzt, reihe } = stand;
  const n = jetzt.length;
  const rng = new Rng(auftrag.samen * 7907 + 3);
  const defs = auftrag.ich.units.map((u) => wissen.data.units.find((d) => d.id === u.id)!);
  const art = defs.map((d) => REIHEN[d.role?.cls === 'Tank' ? 'tank' : d.stats.range <= 1 ? 'nah' : d.stats.range === 2 ? 'kurz' : 'fern']);
  const fest = new Uint8Array(28);
  for (const f of auftrag.gesperrt) fest[f] = 1;
  auftrag.fest.forEach((x, i) => {
    if (x) fest[jetzt[i]!] = 1;
  });
  const frei = auftrag.ich.units.map((_, i) => i).filter((i) => !auftrag.fest[i]);

  const pool = new Map<string, Kandidat>();
  const basisKey = schluessel(jetzt);
  const basis: number[] = [];
  let basisWerte = new Float64Array(0);
  const nimm = (p: Platz): Kandidat | null => {
    const k = schluessel(p);
    if (k === basisKey || pool.has(k)) return null;
    const c = { p, zuege: zugzahl(jetzt, p), n: 0, summe: 0 };
    pool.set(k, c);
    return c;
  };
  const mittel = (c: Kandidat) => c.summe / (c.n + PLAN.halt);

  async function pruefe(liste: Kandidat[], bis: number): Promise<boolean> {
    const vorher = basis.length;
    if (bis > vorher) {
      const werte = await stand.kaempfe(auftraege(reihe, [{ p: jetzt, von: vorher, bis }]));
      if (!werte) return false;
      const neu = new Float64Array(bis * BREITE);
      neu.set(basisWerte);
      neu.set(werte, vorher * BREITE);
      basisWerte = neu;
      for (let i = vorher; i < bis; i++) basis.push(wertung(werte, i - vorher));
    }
    const offen = liste.filter((c) => c.n < bis);
    const gruppe = Math.max(8, Math.ceil(240 / bis));
    for (let ab = 0; ab < offen.length; ab += gruppe) {
      const teil = offen.slice(ab, ab + gruppe);
      const werte = await stand.kaempfe(auftraege(reihe, teil.map((c) => ({ p: c.p, von: c.n, bis }))));
      if (!werte) return false;
      let k = 0;
      for (const c of teil) {
        for (let i = c.n; i < bis; i++) c.summe += wertung(werte, k++) - basis[i]!;
        c.n = bis;
      }
    }
    return true;
  }

  const eignung = (i: number, feld: number) => art[i]![(feld / 7) | 0]!;
  const zufall = (p: Platz): Platz => {
    for (let versuch = 0; versuch < 30; versuch++) {
      const i = frei[rng.int(frei.length)]!;
      const feld = rng.int(28);
      if (fest[feld] || feld === p[i]) continue;
      const j = p.indexOf(feld);
      if (rng.next() * 9 > eignung(i, feld)) continue;
      if (j >= 0 && rng.next() * 9 > eignung(j, p[i]!) + 0.3) continue;
      return versetze(p, i, feld);
    }
    return p;
  };

  if (!frei.length) return { begrenzt: jetzt, frei: jetzt };

  const rest = stand.rest();
  const reserve = 3 * Math.max(30, Math.min(900, Math.floor((rest * PLAN.schluss) / 3)));
  const suchbudget = Math.max(0, rest - reserve);
  const bleibt = () => stand.rest() - reserve;

  const einzel: { p: Platz; rang: number }[] = [];
  const paare = new Set<string>();
  for (const i of frei) {
    for (let feld = 0; feld < 28; feld++) {
      if (fest[feld] || feld === jetzt[i]) continue;
      const p = versetze(jetzt, i, feld);
      const k = schluessel(p);
      if (paare.has(k)) continue;
      paare.add(k);
      const j = jetzt.indexOf(feld);
      const gut = j >= 0 ? (eignung(i, feld) + eignung(j, jetzt[i]!)) / 2 : eignung(i, feld);
      einzel.push({ p, rang: Math.log(0.3 + gut) + 1.6 * rng.next() });
    }
  }
  einzel.sort((a, b) => b.rang - a.rang);

  const spiegel = (p: Platz): Platz => Int8Array.from(p, (f, i) => (auftrag.fest[i] ? f : f - (f % 7) + 6 - (f % 7)));
  const gueltig = (p: Platz) => new Set(p).size === n && p.every((f, i) => f === jetzt[i] || !fest[f]);
  const muster = heuristik(defs.map((d, i) => ({ d, items: auftrag.ich.units[i]!.items.length })), jetzt, auftrag.fest, fest);
  const ganze = [muster, spiegel(muster), spiegel(jetzt)].filter(gueltig);

  const tiefe = PLAN.stufen[0]!;
  const rang = (liste: Iterable<Kandidat>) => [...liste].sort((a, b) => mittel(b) - mittel(a));
  const ergebnis = () => {
    const alle = [...pool.values()].filter((c) => c.n);
    const meiste = alle.reduce((s, c) => Math.max(s, c.n), 0);
    const tiefste = alle.filter((c) => c.n >= Math.min(tiefe, meiste));
    const b = rang(tiefste.filter((c) => c.zuege <= auftrag.maxZuege))[0];
    const f = rang(tiefste)[0];
    return { begrenzt: b && mittel(b) > 0 ? b.p : jetzt, frei: f && mittel(f) > 0 ? f.p : jetzt };
  };

  const anteilErst = Math.max(12, Math.min(einzel.length, Math.floor((suchbudget * 0.34) / PLAN.erst)));
  const erste = [...ganze, ...einzel.slice(0, anteilErst).map((x) => x.p)].map(nimm).filter((c) => c !== null);
  if (!(await pruefe(erste, PLAN.erst))) return ergebnis();
  stand.melde({ p: jetzt, werte: basisWerte, n: basis.length });

  let stufe = rang(pool.values());
  for (const bis of PLAN.stufen) {
    if (bleibt() <= 0) break;
    stufe = stufe.slice(0, Math.max(4, Math.min(Math.ceil(stufe.length * PLAN.sieb), Math.floor(bleibt() / 3 / (bis - PLAN.erst)))));
    if (!(await pruefe(stufe, bis))) return ergebnis();
    stufe = rang(stufe);
  }

  const anwenden = (p: Platz, q: Platz): Platz => {
    let out = p;
    for (let i = 0; i < n; i++) if (q[i] !== jetzt[i] && out[i] !== q[i]) out = versetze(out, i, q[i]!);
    return out;
  };

  for (let runde = 0; runde < PLAN.runden && bleibt() > tiefe * 8; runde++) {
    const alle = rang(pool.values());
    const nah = alle.filter((c) => c.zuege <= auftrag.maxZuege).slice(0, PLAN.eltern);
    const weit = alle.slice(0, PLAN.eltern);
    const anzahl = Math.max(4, Math.min(PLAN.kinder, Math.floor(bleibt() / (PLAN.runden - runde) / tiefe / 1.6)));
    const kinder: Kandidat[] = [];
    for (let versuch = 0; kinder.length < anzahl && versuch < anzahl * 12; versuch++) {
      const eltern = rng.chance(0.75) && nah.length ? nah : weit;
      const a = eltern[Math.floor(rng.next() * rng.next() * eltern.length)];
      const b = eltern[rng.int(eltern.length)];
      if (!a || !b) break;
      let p = rng.chance(0.55) && a !== b ? anwenden(a.p, b.p) : zufall(a.p);
      if (rng.chance(0.3)) p = zufall(p);
      if (!gueltig(p)) continue;
      if (eltern === nah && zugzahl(jetzt, p) > auftrag.maxZuege) continue;
      const c = nimm(p);
      if (c) kinder.push(c);
    }
    if (!(await pruefe(kinder, PLAN.erst + 2))) return ergebnis();
    const besser = rang(kinder).slice(0, Math.max(2, Math.ceil(kinder.length / 4)));
    if (!(await pruefe(besser, tiefe))) return ergebnis();
  }

  const alle = rang([...pool.values()].filter((c) => c.n >= tiefe));
  const nah = alle.filter((c) => c.zuege <= auftrag.maxZuege).slice(0, PLAN.finale);
  const weit = alle.filter((c) => !nah.includes(c)).slice(0, PLAN.finale >> 1);
  const letzte = [...nah, ...weit];
  if (letzte.length && bleibt() > 0) {
    const tief = Math.min(400, Math.max(...letzte.map((c) => c.n), basis.length) + Math.floor(bleibt() / (letzte.length + 1)));
    for (let bis = basis.length; bis < tief && bleibt() > 0; ) {
      bis = Math.min(tief, bis + 24);
      if (!(await pruefe(letzte, bis))) break;
    }
  }
  return ergebnis();
}

function heuristik(einheiten: { d: { role: { cls: string } | null; stats: { range: number } }; items: number }[], jetzt: Platz, bleibt: boolean[], fest: Uint8Array): Platz {
  const out = Int8Array.from(jetzt);
  const belegt = new Set<number>();
  for (let f = 0; f < 28; f++) if (fest[f]) belegt.add(f);
  const mitte = [3, 2, 4, 1, 5, 0, 6];
  const ecken = [0, 6, 1, 5, 2, 4, 3];
  const ordnung = einheiten.map((_, i) => i).filter((i) => !bleibt[i]);
  const klasse = (i: number) => (einheiten[i]!.d.role?.cls === 'Tank' ? 0 : einheiten[i]!.d.stats.range <= 2 ? 1 : 2);
  ordnung.sort((a, b) => klasse(a) - klasse(b) || einheiten[b]!.items - einheiten[a]!.items);
  for (const i of ordnung) {
    const k = klasse(i);
    const reihen = k === 0 ? [0, 1, 2, 3] : k === 1 ? [1, 0, 2, 3] : [3, 2, 1, 0];
    const spalten = k === 2 ? ecken : mitte;
    const feld = reihen.flatMap((r) => spalten.map((c) => r * 7 + c)).find((f) => !belegt.has(f));
    if (feld === undefined) continue;
    belegt.add(feld);
    out[i] = feld;
  }
  return out;
}
