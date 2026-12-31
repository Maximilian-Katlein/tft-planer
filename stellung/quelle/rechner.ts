import { allgemeinesBrett, type Auftrag, lies, type Reihe, reihe, type Spiel, type Wissen, wissen } from './anfrage.ts';
import { arbeiterQuelle, becken, type Fabrik } from './becken.ts';
import { eiche, EICHUNG } from './eichung.ts';
import { createSim } from './engine/setup.ts';
import { BREITE, type Lage } from './kampf.ts';
import { auftraege, PLAN, suche } from './suche.ts';
import { type Platz, schluessel, zugfolge, zugzahl } from './zuege.ts';

interface Optionen {
  kerne?: number;
  antwort?: (text: string) => void;
  arbeiter?: Fabrik;
}

type Becken = ReturnType<typeof becken>;

let w: Wissen | null = null;
let pool: Becken | null = null;
let optionen: Optionen = {};
let aktuell = 0;
let msJeKampf = 6;

function sende(antwort: Record<string, unknown>): void {
  const text = JSON.stringify(antwort);
  const fenster = globalThis as any;
  if (optionen.antwort) optionen.antwort(text);
  else if (fenster.webkit?.messageHandlers?.stellung) fenster.webkit.messageHandlers.stellung.postMessage(text);
  else if (fenster.chrome?.webview) fenster.chrome.webview.postMessage(text);
}

const fehler = (nr: number, grund: unknown, ohne: string[] = []) => sende({ art: 'fehler', nr, grund: String((grund as Error)?.message ?? grund), ohne });

function probe(wi: Wissen) {
  if (!wi.felder.length) return null;
  const brett = (i: number) => allgemeinesBrett(wi, wi.felder[(i * 7) % wi.felder.length]!, 8, 4);
  const lage: Lage = { stage: 4, round: 2, ich: brett(0), bretter: Array.from({ length: 12 }, (_, i) => brett(i + 1)) };
  const n = lage.ich.units.length;
  const liste = new Int32Array(40 * (n + 2));
  for (let k = 0; k < 40; k++) {
    lage.ich.units.forEach((u, i) => {
      liste[k * (n + 2) + i] = u.row * 7 + u.col;
    });
    liste[k * (n + 2) + n] = k % 12;
    liste[k * (n + 2) + n + 1] = 1000 + k;
  }
  return { lage, auftraege: liste };
}

export function start(text: string, neu: Optionen = {}): void {
  stopp();
  pool?.ende();
  pool = null;
  w = null;
  optionen = neu;
  try {
    const spiel = JSON.parse(text) as Spiel;
    w = wissen(spiel);
    const kerne = Math.max(0, Math.min(8, Math.floor(neu.kerne ?? (globalThis.navigator?.hardwareConcurrency ?? 4) - 1)));
    pool = becken(w.data, text, probe(w), kerne, neu.arbeiter);
  } catch (e) {
    w = null;
    fehler(0, e);
  }
}

export function stopp(): void {
  aktuell++;
  pool?.halt();
}

export function beenden(): void {
  stopp();
  pool?.ende();
  pool = null;
}

export function rechne(anfrage: unknown): Promise<void> {
  const lauf = ++aktuell;
  pool?.halt();
  const beginn = performance.now();
  let nr = 0;
  try {
    nr = Number((typeof anfrage === 'string' ? JSON.parse(anfrage) : (anfrage as any))?.nr) || 0;
  } catch {}
  const ab = (grund: unknown, ohne?: string[]) => {
    fehler(nr, grund, ohne);
    return Promise.resolve();
  };
  if (!w || !pool) return ab('nicht gestartet');
  let auftrag: Auftrag;
  try {
    auftrag = lies(w, anfrage);
  } catch (e) {
    return ab(e);
  }
  if (!auftrag.ich.units.length) return ab('keine bekannte Einheit auf dem eigenen Feld', auftrag.ohne);
  if (!auftrag.gegner.length) return ab('kein Gegner', auftrag.ohne);
  return rechneLauf(lauf, beginn, w, pool, auftrag).catch((e) => {
    if (lauf === aktuell) fehler(auftrag.nr, e, auftrag.ohne);
  });
}

interface Bilanz {
  siege: number;
  n: number;
  je: Map<number, [number, number]>;
}

function bilanz(reiheX: Reihe, werte: ArrayLike<number>, n: number): Bilanz {
  const szenarien = reiheX.szenarien(n);
  const b: Bilanz = { siege: 0, n, je: new Map() };
  for (let i = 0; i < n; i++) {
    const sieg = werte[i * BREITE]!;
    b.siege += sieg;
    const g = szenarien[i]!.gegner;
    const x = b.je.get(g) ?? [0, 0];
    x[0] += sieg;
    x[1]++;
    b.je.set(g, x);
  }
  return b;
}

const rund = (x: number) => Math.round(x * 1000) / 1000;

const zeige = (reiheX: Reihe, b: Bilanz) => ({
  quote: rund(eiche(b.n ? b.siege / b.n : 0)),
  n: b.n,
  je: Object.fromEntries([...b.je].map(([g, [s, n]]) => [reiheX.namen[g]!, rund(eiche(s / n))])),
});

function unterschied(vorher: number[], nachher: number[]) {
  const n = vorher.length / BREITE;
  let summe = 0;
  let quadrate = 0;
  for (let i = 0; i < n; i++) {
    const d = nachher[i * BREITE]! - vorher[i * BREITE]!;
    summe += d;
    quadrate += d * d;
  }
  if (n < 2) return { mittel: 0, unten: -1 };
  const mittel = summe / n;
  const streuung = Math.sqrt(Math.max(0, quadrate - n * mittel * mittel) / (n - 1));
  return { mittel, unten: mittel - (1.96 * Math.max(streuung, 1 / Math.sqrt(n))) / Math.sqrt(n) };
}

async function rechneLauf(lauf: number, beginn: number, wi: Wissen, becke: Becken, auftrag: Auftrag): Promise<void> {
  await becke.warte();
  if (lauf !== aktuell) return;
  const fest = auftrag.maxKaempfe !== null;
  const helfer = Math.max(1, becke.anzahl());
  const ende = beginn + Math.max(50, auftrag.budgetMs - 80);
  let tempo = becke.anzahl() ? becke.tempo() * 0.85 : 1 / msJeKampf;
  let kaempfe = 0;
  const n = auftrag.ich.units.length;
  const lage: Lage = { stage: auftrag.stage, round: auftrag.round, ich: auftrag.ich, bretter: [] };
  const suchReihe = reihe(auftrag.gegner, auftrag.samen, 0, 6);
  const schlussReihe = reihe(auftrag.gegner, auftrag.samen, 1, 10);
  const versatz = suchReihe.bretter.length;
  lage.bretter = [...suchReihe.bretter, ...schlussReihe.bretter];
  becke.setze(lauf, lage);

  const rest = () => (fest ? auftrag.maxKaempfe! - kaempfe : (ende - performance.now()) * tempo);
  const laufe = async (liste: Int32Array, bis: number): Promise<Float64Array | null> => {
    const ab = performance.now();
    const werte = await becke.kaempfe(liste, n + 2, fest ? Number.POSITIVE_INFINITY : bis);
    if (lauf !== aktuell) return null;
    const anzahl = liste.length / (n + 2);
    if (werte) {
      kaempfe += anzahl;
      const ms = performance.now() - ab;
      if (!fest && anzahl >= helfer * 16 && ms > 5) {
        tempo = 0.5 * tempo + 0.5 * (anzahl / ms);
        msJeKampf = becke.anzahl() ? msJeKampf : ms / anzahl;
      }
    }
    return werte;
  };

  const jetzt: Platz = Int8Array.from(auftrag.ich.units, (u) => u.row * 7 + u.col);
  const antwort = (art: string, mehr: Record<string, unknown>) =>
    sende({ art, nr: auftrag.nr, ms: Math.round(performance.now() - beginn), kaempfe, ...mehr, ohne: auftrag.ohne });

  const gefunden = await suche({
    auftrag,
    wissen: wi,
    reihe: suchReihe,
    jetzt,
    kaempfe: (liste) => laufe(liste, ende - Math.min(auftrag.budgetMs * 0.6, Math.max(auftrag.budgetMs * PLAN.schluss, 150 / tempo))),
    rest,
    melde: ({ werte, n: anzahl }) => {
      if (lauf !== aktuell) return;
      const b = zeige(suchReihe, bilanz(suchReihe, werte, anzahl));
      antwort('zwischen', { vorher: b, nachher: b, zuege: [], sicher: false });
    },
  });
  if (lauf !== aktuell) return;

  const plaetze = [jetzt];
  const stelle = (p: Platz) => {
    let i = plaetze.findIndex((q) => schluessel(q) === schluessel(p));
    if (i < 0) i = plaetze.push(p) - 1;
    return i;
  };
  const begrenzt = stelle(gefunden.begrenzt);
  const frei = stelle(gefunden.frei);
  const werte: number[][] = plaetze.map(() => []);
  let n0 = 0;
  const MINDEST = 60;
  const NOETIG = 36;
  const HOECHST = 1500;

  const form = (i: number) => {
    const vorher = zeige(schlussReihe, bilanz(schlussReihe, werte[0]!, n0));
    const u = unterschied(werte[0]!, werte[i]!);
    const sicher = i > 0 && n0 >= NOETIG && u.unten > PLAN.schwelle;
    const zuege = sicher
      ? zugfolge(jetzt, plaetze[i]!).map((z) => ({ ...z, unit: auftrag.herkunft[z.unit]!, tausch: z.tausch === null ? null : auftrag.herkunft[z.tausch]! }))
      : [];
    return { vorher, nachher: sicher ? zeige(schlussReihe, bilanz(schlussReihe, werte[i]!, n0)) : vorher, zuege, sicher };
  };
  const gesamt = (art: string) => {
    const f = form(frei);
    antwort(art, { ...form(begrenzt), frei: { ...f, anzahl: zugzahl(jetzt, plaetze[frei]!) } });
  };

  let halb = false;
  while (n0 < HOECHST) {
    const moeglich = Math.floor(rest() / plaetze.length);
    if (n0 >= MINDEST && moeglich < 4) break;
    const stueck = n0 < MINDEST ? Math.min(12, MINDEST - n0) : Math.min(HOECHST - n0, Math.max(4, fest ? moeglich : Math.min(moeglich, Math.max(8, Math.ceil(moeglich / 2)))));
    const liste = auftraege(schlussReihe, plaetze.map((p) => ({ p, von: n0, bis: n0 + stueck })));
    for (let k = 0; k < stueck * plaetze.length; k++) liste[k * (n + 2) + n]! += versatz;
    const neu = await laufe(liste, n0 < NOETIG ? ende + 1500 : ende);
    if (lauf !== aktuell) return;
    if (!neu) break;
    plaetze.forEach((_, i) => {
      werte[i]!.push(...neu.subarray(i * stueck * BREITE, (i + 1) * stueck * BREITE));
    });
    n0 += stueck;
    if (!halb && !fest && plaetze.length > 1 && n0 >= MINDEST && n0 < HOECHST && rest() > n0 * plaetze.length * 0.5) {
      halb = true;
      gesamt('zwischen');
    }
  }
  if (!n0) return fehler(auftrag.nr, 'Zeit abgelaufen', auftrag.ohne);
  gesamt('fertig');
}

export const intern = {
  plan: PLAN,
  eichung: EICHUNG,
  arbeiter: () => pool?.anzahl() ?? 0,
  arbeiterQuelle,
  wissen: () => w,
  lies: (x: unknown) => lies(w!, x),
  kampf: (szenario: Parameters<typeof createSim>[1], seed: number) => {
    const sim = createSim(w!.data, szenario, { seed });
    sim.run();
    return sim;
  },
};
