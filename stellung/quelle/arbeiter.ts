import type { GameData } from './data/types.ts';
import { kampfplatz, type Lage } from './kampf.ts';

let daten: GameData | null = null;
let platz: ((a: Int32Array) => Float64Array) | null = null;
let lauf = -1;

const hinaus = (m: unknown) => (self as unknown as { postMessage(m: unknown): void }).postMessage(m);

self.onmessage = (e: MessageEvent) => {
  const m = e.data;
  try {
    if (m.art === 'spiel') {
      daten = JSON.parse(m.text).daten as GameData;
      hinaus({ art: 'bereit' });
      if (m.probe) {
        const probe = kampfplatz(daten, m.probe.lage as Lage);
        probe(m.probe.auftraege);
        const ab = performance.now();
        const werte = probe(m.probe.auftraege);
        hinaus({ art: 'tempo', ms: ((performance.now() - ab) / werte.length) * 3 });
      }
    } else if (m.art === 'lage') {
      lauf = m.lauf;
      platz = kampfplatz(daten!, m.lage as Lage);
    } else if (m.art === 'kaempfe') {
      if (m.lauf !== lauf || !platz) return hinaus({ art: 'ergebnis', job: m.job, teil: m.teil, werte: null });
      hinaus({ art: 'ergebnis', job: m.job, teil: m.teil, werte: platz(m.auftraege) });
    }
  } catch (fehler) {
    hinaus({ art: 'panne', job: m.job, teil: m.teil, grund: String((fehler as Error)?.message ?? fehler) });
  }
};
