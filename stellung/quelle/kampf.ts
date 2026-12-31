import type { GameData } from './data/types.ts';
import { emptyTeam, type TeamSetup } from './engine/scenario.ts';
import { bereiteTrupp, createSim, type Trupp } from './engine/setup.ts';

export interface Stein {
  id: string;
  star: number;
  row: number;
  col: number;
  items: string[];
}

export interface Brett {
  level: number;
  health: number;
  gold: number;
  augments: string[];
  units: Stein[];
}

export interface Lage {
  stage: number;
  round: number;
  ich: Brett;
  bretter: Brett[];
}

export const BREITE = 3;

const team = (b: Brett, seite: number): TeamSetup => ({
  ...emptyTeam(),
  level: b.level,
  health: b.health,
  gold: b.gold,
  augments: b.augments,
  units: b.units.map((u, i) => ({ uid: `${seite}-${i}`, id: u.id, star: u.star, row: u.row, col: u.col, items: u.items })),
});

export function kampfplatz(data: GameData, lage: Lage) {
  const ich = team(lage.ich, 0);
  const meinTrupp = bereiteTrupp(ich, data);
  const gegner: { setup: TeamSetup; trupp: Trupp }[] = [];
  const hole = (i: number) => {
    let g = gegner[i];
    if (!g) {
      const setup = team(lage.bretter[i]!, 1);
      g = { setup, trupp: bereiteTrupp(setup, data) };
      gegner[i] = g;
    }
    return g;
  };
  const n = ich.units.length;
  const schritt = n + 2;
  return (auftraege: Int32Array): Float64Array => {
    const anzahl = auftraege.length / schritt;
    const aus = new Float64Array(anzahl * BREITE);
    for (let k = 0; k < anzahl; k++) {
      const ab = k * schritt;
      for (let i = 0; i < n; i++) {
        const feld = auftraege[ab + i]!;
        const u = ich.units[i]!;
        u.row = (feld / 7) | 0;
        u.col = feld % 7;
      }
      const g = hole(auftraege[ab + n]!);
      const seed = auftraege[ab + n + 1]!;
      const sim = createSim(data, { v: 1, stage: lage.stage, round: lage.round, teams: [ich, g.setup] }, { seed, truppen: [meinTrupp, g.trupp] });
      sim.run();
      let rest = 0;
      for (const u of sim.units) if (u.alive && u.counts && !u.summon) rest += (u.team.id === 0 ? 1 : -1) * Math.min(1, Math.max(0, u.hpFrac));
      aus[k * BREITE] = sim.winner === 0 ? 1 : 0;
      aus[k * BREITE + 1] = Math.max(-1, Math.min(1, rest / Math.max(n, g.setup.units.length, 1)));
      aus[k * BREITE + 2] = sim.winner < 0 ? 1 : 0;
    }
    return aus;
  };
}
