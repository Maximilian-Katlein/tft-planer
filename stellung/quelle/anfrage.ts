import type { GameData } from './data/types.ts';
import { Rng } from './engine/rng.ts';
import type { Brett, Stein } from './kampf.ts';
import { zuordnung, type Zuordnung } from './zuordnung.ts';

export interface Feld {
  units: { u: string; s: number; r: number; c: number; i: string[] }[];
}

export interface Spiel {
  daten: GameData;
  felder: Feld[];
}

export interface Wissen {
  data: GameData;
  felder: Feld[];
  karte: Zuordnung;
}

export const wissen = (spiel: Spiel): Wissen => ({ data: spiel.daten, felder: spiel.felder, karte: zuordnung(spiel.daten) });

export interface Gegner {
  name: string;
  gewicht: number;
  alter: number;
  brett: Brett;
}

export interface Auftrag {
  nr: number;
  stage: number;
  round: number;
  budgetMs: number;
  maxKaempfe: number | null;
  samen: number;
  maxZuege: number;
  ich: Brett;
  herkunft: number[];
  fest: boolean[];
  gesperrt: Set<number>;
  gegner: Gegner[];
  ohne: string[];
}

const zahl = (x: unknown, lo: number, hi: number, sonst: number): number => {
  const n = typeof x === 'number' && Number.isFinite(x) ? x : sonst;
  return Math.max(lo, Math.min(hi, n));
};
const ganz = (x: unknown, lo: number, hi: number, sonst: number) => Math.round(zahl(x, lo, hi, sonst));
const liste = (x: unknown): unknown[] => (Array.isArray(x) ? x : []);
const objekt = (x: unknown): Record<string, unknown> => (x && typeof x === 'object' && !Array.isArray(x) ? (x as Record<string, unknown>) : {});

interface Unbenannt {
  row: number;
  col: number;
  star: number;
  items: string[];
}

const sternOhne = (w: Wissen, id: string, items: string[]) => (!items.length && (w.data.units.find((d) => d.id === id)?.cost ?? 1) <= 3 ? 1 : 2);

function seite(w: Wissen, roh: unknown, ohne: Set<string>, feind = false) {
  const t = objekt(roh);
  const units: Stein[] = [];
  const herkunft: number[] = [];
  const fest: boolean[] = [];
  const gesperrt = new Set<number>();
  const unbenannt: Unbenannt[] = [];
  const belegt = new Set<number>();
  liste(t.units).slice(0, 40).forEach((x, i) => {
    const u = objekt(x);
    const row = u.row;
    const col = u.col;
    const aufFeld = Number.isInteger(row) && Number.isInteger(col) && (row as number) >= 0 && (row as number) < 4 && (col as number) >= 0 && (col as number) < 7;
    const name = String(u.unit ?? '?').slice(0, 60);
    if (!aufFeld) {
      ohne.add(`ausserhalb:${name}`);
      return;
    }
    const feld = (row as number) * 7 + (col as number);
    if (belegt.has(feld)) {
      ohne.add(`doppelt:${name}`);
      return;
    }
    belegt.add(feld);
    const id = w.karte.einheit(u.unit);
    if (!id && !(feind && name === '?')) ohne.add(name);
    if (!id && !feind) {
      gesperrt.add(feld);
      return;
    }
    const items: string[] = [];
    for (const item of liste(u.items)) {
      const bekannt = w.karte.item(item);
      if (bekannt) {
        if (items.length < 3) items.push(bekannt);
      } else if (item) ohne.add(String(item).slice(0, 60));
    }
    const star = ganz(u.sterne, 0, 4, 0);
    if (!id) {
      unbenannt.push({ row: row as number, col: col as number, star, items });
      return;
    }
    units.push({ id, star: star || sternOhne(w, id, items), row: row as number, col: col as number, items });
    herkunft.push(i);
    fest.push(u.fest === true);
  });
  const augments: string[] = [];
  for (const a of liste(t.augments).slice(0, 8)) {
    const id = w.karte.augment(a);
    if (id) augments.push(id);
    else if (a) ohne.add(String(a).slice(0, 60));
  }
  const brett: Brett = {
    level: ganz(t.level, 1, 11, Math.max(1, Math.min(10, units.length + unbenannt.length || 8))),
    health: ganz(t.hp, 1, 200, 100),
    gold: ganz(t.gold, 0, 999, 30),
    augments,
    units,
  };
  return { brett, herkunft, fest, gesperrt, unbenannt };
}

export function allgemeinesBrett(w: Wissen, feld: Feld, level: number, stage: number): Brett {
  let taschen = stage <= 2 ? 2 : stage === 3 ? 5 : 99;
  const units = feld.units.slice(0, Math.max(1, level)).map((x): Stein => {
    const cost = w.data.units.find((d) => d.id === x.u)?.cost ?? 1;
    const oben = stage <= 2 ? (cost <= 2 ? 2 : 1) : stage === 3 ? (cost <= 3 ? 2 : 1) : level >= 8 ? 3 : 2;
    const items = x.i.slice(0, Math.max(0, taschen));
    taschen -= items.length;
    return { id: x.u, star: Math.min(x.s, oben), row: x.r, col: x.c, items };
  });
  return { level, health: 60, gold: 30, augments: [], units };
}

const reichweite = (w: Wissen, id: string) => w.data.units.find((d) => d.id === id)?.stats.range ?? 1;

function typisch(w: Wissen, stage: number, fern: boolean): string {
  const hoechstens = stage <= 2 ? 2 : stage === 3 ? 3 : 5;
  const passt = (id: string) => reichweite(w, id) > 2 === fern && (w.data.units.find((d) => d.id === id)?.cost ?? 9) <= hoechstens;
  const oft = new Map<string, number>();
  for (const f of w.felder) for (const x of f.units) if (passt(x.u)) oft.set(x.u, (oft.get(x.u) ?? 0) + 1);
  const haeufig = [...oft].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0]))[0]?.[0];
  return haeufig ?? (w.data.units.find((d) => d.shop && passt(d.id)) ?? w.data.units.find((d) => d.shop)!).id;
}

function ergaenze(w: Wissen, brett: Brett, unbenannt: Unbenannt[], level: number | null, stage: number): Brett {
  const units = [...brett.units];
  const vorlagen = [...brett.units].sort((a, b) => a.items.length - b.items.length || (w.data.units.find((d) => d.id === b.id)?.cost ?? 1) - (w.data.units.find((d) => d.id === a.id)?.cost ?? 1));
  const genutzt = [0, 0];
  for (const p of unbenannt) {
    const fern = p.row >= 2;
    const passend = vorlagen.filter((u) => reichweite(w, u.id) > 2 === fern);
    const id = passend.length ? passend[genutzt[+fern]!++ % passend.length]!.id : typisch(w, stage, fern);
    units.push({ id, star: p.star || sternOhne(w, id, p.items), row: p.row, col: p.col, items: p.items });
  }
  const fehlt = level === null || stage < 2 || brett.units.length * 2 < level ? 0 : Math.min(2, level - units.length);
  const belegt = new Set(units.map((u) => u.row * 7 + u.col));
  for (let k = 0; k < fehlt; k++) {
    const vorlage = vorlagen[k % vorlagen.length]!;
    const reihen = reichweite(w, vorlage.id) <= 2 ? [0, 1, 2, 3] : [3, 2, 1, 0];
    const feld = reihen.flatMap((r) => [3, 2, 4, 1, 5, 0, 6].map((c) => r * 7 + c)).find((f) => !belegt.has(f));
    if (feld === undefined) break;
    belegt.add(feld);
    units.push({ id: vorlage.id, star: vorlage.star, row: (feld / 7) | 0, col: feld % 7, items: [] });
  }
  return { ...brett, units };
}

export function lies(w: Wissen, roh: unknown): Auftrag {
  const a = objekt(typeof roh === 'string' ? JSON.parse(roh) : roh);
  const ohne = new Set<string>();
  const stage = ganz(a.stage, 1, 8, 4);
  const samen = ganz(a.samen, 0, 1e9, 1);
  const ich = seite(w, a.ich, ohne);
  const bekannte: Gegner[] = [];
  const unbekannte: { name: string; gewicht: number; level: number }[] = [];
  const eintragen = (x: unknown, i: number, feld: boolean) => {
    const g = objekt(x);
    const name = String(g.name ?? (feld ? `f${i + 1}` : `g${i + 1}`)).slice(0, 40);
    const gewicht = zahl(g.gewicht, 0, 100, 1);
    if (!gewicht) return;
    const s = g.bekannt === false ? null : seite(w, g, ohne, true);
    if (s && s.brett.units.length + s.unbenannt.length) {
      const brett = ergaenze(w, s.brett, s.unbenannt, Number.isInteger(g.level) ? s.brett.level : null, stage);
      bekannte.push({ name, gewicht, alter: zahl(g.alter, 0, 20, feld ? 3 : 0), brett });
    }
    else unbekannte.push({ name, gewicht, level: ganz(g.level, 1, 11, ich.brett.level) });
  };
  liste(a.gegner).slice(0, 16).forEach((g, i) => eintragen(g, i, false));
  liste(a.feld).slice(0, 16).forEach((g, i) => eintragen(g, i, true));
  const hatFeld = bekannte.some((g) => /^f\d/.test(g.name));
  if (w.felder.length && !hatFeld && (unbekannte.length || !bekannte.length)) {
    const rng = new Rng(samen * 31 + 7);
    const wahl = rng.shuffle(w.felder).slice(0, 6);
    const ziele = unbekannte.length ? unbekannte : [{ name: '', gewicht: wahl.length, level: ich.brett.level }];
    for (const z of ziele) {
      wahl.forEach((f, i) => {
        const brett = allgemeinesBrett(w, f, z.level, stage);
        bekannte.push({ name: z.name || `f${i + 1}`, gewicht: z.gewicht / wahl.length, alter: 3, brett });
      });
    }
  }
  const max = a.maxKaempfe;
  return {
    nr: typeof a.nr === 'number' ? a.nr : 0,
    stage,
    round: ganz(a.round, 1, 7, 2),
    budgetMs: zahl(a.budgetMs, 100, 60000, 1800),
    maxKaempfe: typeof max === 'number' && Number.isFinite(max) ? ganz(max, 20, 1e7, 2000) : null,
    samen,
    maxZuege: ganz(a.maxZuege, 0, 20, 3),
    ich: ich.brett,
    herkunft: ich.herkunft,
    fest: ich.fest,
    gesperrt: ich.gesperrt,
    gegner: bekannte,
    ohne: [...ohne],
  };
}

const spiegle = (units: Stein[]): Stein[] => units.map((u) => ({ ...u, col: 6 - u.col }));

export function veraendere(units: Stein[], rng: Rng): Stein[] {
  const out = units.map((u) => ({ ...u }));
  const zuege = 1 + rng.int(2);
  for (let z = 0; z < zuege && out.length; z++) {
    const u = out[rng.int(out.length)]!;
    for (let versuch = 0; versuch < 20; versuch++) {
      const row = rng.chance(0.7) ? u.row : Math.max(0, Math.min(3, u.row + (rng.chance(0.5) ? 1 : -1)));
      const col = rng.chance(0.75) ? Math.max(0, Math.min(6, u.col + (rng.chance(0.5) ? 1 : -1) * (1 + rng.int(2)))) : rng.int(7);
      if (row === u.row && col === u.col) continue;
      const anderer = out.find((x) => x !== u && x.row === row && x.col === col);
      if (anderer) {
        anderer.row = u.row;
        anderer.col = u.col;
      }
      u.row = row;
      u.col = col;
      break;
    }
  }
  return out;
}

export interface Szenario {
  brett: number;
  seed: number;
  gegner: number;
}

export interface Reihe {
  bretter: Brett[];
  szenarien(n: number): Szenario[];
  namen: string[];
}

const ANTEILE = [
  { genau: 0.5, anders: 0.4, spiegel: 0.1 },
  { genau: 0.4, anders: 0.4, spiegel: 0.2 },
  { genau: 0.3, anders: 0.45, spiegel: 0.25 },
];

export function reihe(gegner: Gegner[], samen: number, ab: number, varianten: number): Reihe {
  const rng = new Rng(samen * 1009 + ab);
  const bretter: Brett[] = [];
  const namen = [...new Set(gegner.map((g) => g.name))];
  const arten = gegner.map((g) => {
    const lege = (units: Stein[]) => bretter.push({ ...g.brett, units }) - 1;
    const genau = lege(g.brett.units);
    const anders = Array.from({ length: varianten }, () => lege(veraendere(g.brett.units, rng)));
    const gespiegelt = spiegle(g.brett.units);
    const spiegel = [lege(gespiegelt), ...Array.from({ length: varianten >> 1 }, () => lege(veraendere(gespiegelt, rng)))];
    return { genau, anders, spiegel, anteil: ANTEILE[g.alter < 2 ? 0 : g.alter < 3 ? 1 : 2]!, k: 0, a: 0, s: 0 };
  });
  const summe = gegner.reduce((s, g) => s + g.gewicht, 0);
  const guthaben = gegner.map(() => 0);
  const folge: Szenario[] = [];
  let seed = (samen * 104729 + ab * 15485863) >>> 0;
  return {
    bretter,
    namen,
    szenarien(n) {
      while (folge.length < n) {
        let wahl = 0;
        for (let i = 0; i < gegner.length; i++) {
          guthaben[i]! += gegner[i]!.gewicht / summe;
          if (guthaben[i]! > guthaben[wahl]! + 1e-12) wahl = i;
        }
        guthaben[wahl]!--;
        const art = arten[wahl]!;
        const u = (0.25 + art.k++ * 0.6180339887498949) % 1;
        const brett = u < art.anteil.genau ? art.genau : u < art.anteil.genau + art.anteil.anders ? art.anders[art.a++ % art.anders.length]! : art.spiegel[art.s++ % art.spiegel.length]!;
        folge.push({ brett, seed: (seed += 2654435761) >>> 1, gegner: namen.indexOf(gegner[wahl]!.name) });
      }
      return folge.slice(0, n);
    },
  };
}
