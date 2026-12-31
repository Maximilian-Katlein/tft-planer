import { BREITE, kampfplatz, type Lage } from './kampf.ts';
import type { GameData } from './data/types.ts';

export interface Arbeiter {
  postMessage(m: unknown): void;
  terminate(): void;
  onmessage: ((e: { data: any }) => void) | null;
  onerror: ((e: unknown) => void) | null;
}

export type Fabrik = (quelle: string) => Arbeiter;

declare const __ARBEITER__: string;

export const arbeiterQuelle = __ARBEITER__;

const PAKET = 8;

const blobArbeiter: Fabrik = (quelle) => {
  const adresse = URL.createObjectURL(new Blob([quelle], { type: 'text/javascript' }));
  return new Worker(adresse) as unknown as Arbeiter;
};

const atme = (): Promise<void> =>
  new Promise((fertig) => {
    if (typeof MessageChannel === 'undefined') return void setTimeout(fertig, 0);
    const kanal = new MessageChannel();
    kanal.port1.onmessage = () => {
      kanal.port1.close();
      fertig();
    };
    kanal.port2.postMessage(0);
  });

interface Arbeit {
  lauf: number;
  job: number;
  selbst: boolean;
  auftraege: Int32Array;
  schritt: number;
  aus: Float64Array;
  naechster: number;
  offen: number;
  bis: number;
  fertig(werte: Float64Array | null): void;
}

interface Helfer {
  arbeiter: Arbeiter;
  bereit: boolean;
  tot: boolean;
  beschaeftigt: boolean;
}

export function becken(data: GameData, text: string, probe: unknown, kerne: number, fabrik: Fabrik = blobArbeiter) {
  let helfer: Helfer[] = [];
  let arbeit: Arbeit | null = null;
  let lage: Lage | null = null;
  let lageLauf = -1;
  let hier: ((a: Int32Array) => Float64Array) | null = null;
  let tempo = 0;
  let jobs = 0;
  const frist = performance.now() + 2500;
  let gemeldet: () => void = () => {};
  const bereit = new Promise<void>((fertig) => {
    gemeldet = fertig;
  });
  const pruefeBereit = () => {
    if (helfer.every((h) => h.bereit || h.tot)) gemeldet();
  };

  const schluss = (werte: Float64Array | null) => {
    const a = arbeit;
    arbeit = null;
    a?.fertig(werte);
  };

  const verteile = (h: Helfer) => {
    const a = arbeit;
    if (!a || a.selbst || h.tot || !h.bereit || h.beschaeftigt) return;
    if (a.naechster >= a.auftraege.length) return;
    if (performance.now() > a.bis) {
      if (!a.offen) schluss(null);
      return;
    }
    const ab = a.naechster;
    const stueck = a.auftraege.slice(ab, ab + PAKET * a.schritt);
    a.naechster += stueck.length;
    a.offen++;
    h.beschaeftigt = true;
    h.arbeiter.postMessage({ art: 'kaempfe', lauf: a.lauf, job: a.job, teil: ab / a.schritt, auftraege: stueck });
  };

  const ausfall = (h: Helfer) => {
    const beschaeftigt = h.beschaeftigt;
    h.tot = true;
    h.arbeiter.terminate();
    pruefeBereit();
    const a = arbeit;
    const alle = helfer.every((x) => x.tot);
    if (!a || a.selbst || (!beschaeftigt && !alle)) return;
    a.naechster = 0;
    a.offen = 0;
    a.job = ++jobs;
    if (alle) void selbst(a);
    else for (const x of helfer) verteile(x);
  };

  try {
    for (let i = 0; i < kerne; i++) {
      const h: Helfer = { arbeiter: fabrik(arbeiterQuelle), bereit: false, tot: false, beschaeftigt: false };
      h.arbeiter.onerror = () => ausfall(h);
      h.arbeiter.onmessage = (e) => {
        const m = e.data;
        if (m.art === 'tempo') {
          if (m.ms > 0) tempo += 1 / m.ms;
          return;
        }
        if (m.art === 'bereit') {
          h.bereit = true;
          pruefeBereit();
          verteile(h);
          return;
        }
        h.beschaeftigt = false;
        if (m.art === 'panne') return ausfall(h);
        const a = arbeit;
        if (a && m.job === a.job && m.werte) {
          a.aus.set(m.werte, m.teil * BREITE);
          a.offen--;
          if (!a.offen && a.naechster >= a.auftraege.length) schluss(a.aus);
          else if (!a.offen && performance.now() > a.bis) schluss(null);
        }
        verteile(h);
      };
      helfer.push(h);
      h.arbeiter.postMessage({ art: 'spiel', text, probe });
    }
  } catch {
    for (const h of helfer) h.arbeiter.terminate();
    helfer = [];
  }
  if (!helfer.length) gemeldet();

  async function selbst(a: Arbeit): Promise<void> {
    a.selbst = true;
    while (arbeit === a) {
      if (a.naechster >= a.auftraege.length) return schluss(a.aus);
      if (performance.now() > a.bis) return schluss(null);
      if (!hier) hier = kampfplatz(data, lage!);
      const ab = a.naechster;
      const stueck = a.auftraege.subarray(ab, ab + PAKET * a.schritt);
      a.naechster += stueck.length;
      try {
        a.aus.set(hier(stueck), (ab / a.schritt) * BREITE);
      } catch {
        return schluss(null);
      }
      await atme();
    }
  }

  const lebende = () => helfer.filter((h) => !h.tot && h.bereit);

  return {
    async warte(): Promise<void> {
      const ms = Math.max(0, frist - performance.now());
      let uhr: ReturnType<typeof setTimeout> | undefined;
      await Promise.race([
        bereit,
        new Promise<void>((fertig) => {
          uhr = setTimeout(fertig, ms);
        }),
      ]);
      clearTimeout(uhr);
    },
    tempo: () => (tempo > 0 ? tempo : lebende().length / 8),
    anzahl: () => lebende().length,
    setze(lauf: number, neu: Lage) {
      schluss(null);
      lage = neu;
      lageLauf = lauf;
      hier = null;
      for (const h of helfer) if (!h.tot) h.arbeiter.postMessage({ art: 'lage', lauf, lage: neu });
    },
    kaempfe(auftraege: Int32Array, schritt: number, bis: number): Promise<Float64Array | null> {
      schluss(null);
      return new Promise((fertig) => {
        const a: Arbeit = { lauf: lageLauf, job: ++jobs, selbst: false, auftraege, schritt, aus: new Float64Array((auftraege.length / schritt) * BREITE), naechster: 0, offen: 0, bis, fertig };
        arbeit = a;
        if (!a.auftraege.length) return schluss(a.aus);
        if (lebende().length) for (const h of helfer) verteile(h);
        else void atme().then(() => selbst(a));
      });
    },
    halt: () => schluss(null),
    ende() {
      schluss(null);
      for (const h of helfer) h.arbeiter.terminate();
      helfer = [];
    },
  };
}
