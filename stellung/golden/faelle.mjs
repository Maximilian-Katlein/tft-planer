import { createHash } from 'node:crypto';

export const szenario = ([stage, round, , ...seiten]) => ({
  v: 1,
  stage,
  round,
  teams: seiten.map(([level, gold, augments, units], s) => ({
    level,
    health: 100,
    gold,
    augments,
    traitBonus: {},
    params: {},
    units: units.map(([id, star, row, col, ...items], i) => ({ uid: `${s}-${i}`, id, star, row, col, items })),
  })),
});

const fest = (x) => {
  if (Array.isArray(x)) return x.map(fest);
  if (x && typeof x === 'object') return Object.fromEntries(Object.keys(x).sort().map((k) => [k, fest(x[k])]));
  return x;
};

export function abdruck(sim) {
  const alles = {
    sieger: sim.winner,
    zeit: sim.t,
    units: sim.units.map((u) => [u.def.id, u.team.id, u.star, u.cell, u.alive, u.hp, u.mana, u.items, fest(u.tally)]),
    effekte: sim.teams.map((t) => fest(t.dealt)),
  };
  const sum = (u) => Math.round((u.tally.physical + u.tally.magic + u.tally.true) * 10) / 10;
  return [
    sim.winner,
    Math.round(sim.t * 30),
    ...sim.teams.map((t) => t.units.filter((u) => u.alive && u.counts && !u.summon).length),
    sim.units.filter((u) => u.def.role).map(sum),
    createHash('sha1').update(JSON.stringify(alles)).digest('hex').slice(0, 20),
  ];
}
