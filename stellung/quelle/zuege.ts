export type Platz = Int8Array;

export const schluessel = (p: Platz): string => String.fromCharCode(...p);

export interface Zug {
  unit: number;
  von: [number, number];
  nach: [number, number];
  tausch: number | null;
}

export function zugzahl(von: Platz, nach: Platz): number {
  const belegt = new Int8Array(28).fill(-1);
  for (let i = 0; i < von.length; i++) belegt[von[i]!] = i;
  let falsch = 0;
  let kreise = 0;
  const gesehen = new Uint8Array(von.length);
  for (let i = 0; i < von.length; i++) {
    if (von[i] === nach[i]) continue;
    falsch++;
    if (gesehen[i]) continue;
    let j = i;
    while (j >= 0 && !gesehen[j] && von[j] !== nach[j]) {
      gesehen[j] = 1;
      j = belegt[nach[j]!]!;
    }
    if (j === i) kreise++;
  }
  return falsch - kreise;
}

export function zugfolge(von: Platz, nach: Platz): Zug[] {
  const jetzt = Int8Array.from(von);
  const belegt = new Int8Array(28).fill(-1);
  for (let i = 0; i < jetzt.length; i++) belegt[jetzt[i]!] = i;
  const paar = (f: number): [number, number] => [(f / 7) | 0, f % 7];
  const out: Zug[] = [];
  const ziehe = (i: number) => {
    const a = jetzt[i]!;
    const b = nach[i]!;
    const j = belegt[b]!;
    out.push({ unit: i, von: paar(a), nach: paar(b), tausch: j >= 0 ? j : null });
    belegt[a] = j;
    if (j >= 0) jetzt[j] = a;
    belegt[b] = i;
    jetzt[i] = b;
  };
  for (let weiter = true; weiter; ) {
    weiter = false;
    for (let i = 0; i < jetzt.length; i++) {
      if (jetzt[i] !== nach[i] && belegt[nach[i]!]! < 0) {
        ziehe(i);
        weiter = true;
      }
    }
  }
  for (let i = 0; i < jetzt.length; i++) while (jetzt[i] !== nach[i]) ziehe(i);
  return out;
}

export function versetze(p: Platz, i: number, feld: number): Platz {
  const out = Int8Array.from(p);
  const j = out.indexOf(feld);
  if (j >= 0) out[j] = out[i]!;
  out[i] = feld;
  return out;
}
