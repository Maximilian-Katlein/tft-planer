import { readFileSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';

const hier = (p) => fileURLToPath(new URL(p, import.meta.url));
const require = createRequire(process.env.ESBUILD_DIR ? `${process.env.ESBUILD_DIR}/x` : import.meta.url);
const esbuild = require('esbuild');
const ziel = hier('../app/Resources/stellung/');

const gemeinsam = { bundle: true, format: 'iife', target: ['safari16', 'chrome110'], charset: 'utf8', minify: true, legalComments: 'none', write: false };
const arbeiter = (await esbuild.build({ ...gemeinsam, entryPoints: [hier('quelle/arbeiter.ts')] })).outputFiles[0].text;
const kopf = '/*! tft-simulator (c) 2026 tft-simulator contributors, MIT, siehe LIZENZ.txt */';
const haupt = (await esbuild.build({ ...gemeinsam, entryPoints: [hier('quelle/rechner.ts')], globalName: 'stellung', define: { __ARBEITER__: JSON.stringify(arbeiter) }, banner: { js: kopf } })).outputFiles[0].text;
writeFileSync(`${ziel}rechner.js`, `${haupt}globalThis.stellung=stellung;\n`);
writeFileSync(`${ziel}LIZENZ.txt`, `Der Kampfsimulator in rechner.js und die Spieldaten in spiel.json stammen aus\ntft-simulator (https://github.com/hao511/tft-simulator), Stand 96b0db5, gekürzt und beschleunigt.\n\n${readFileSync(hier('LICENSE'), 'utf8')}`);

const lies = (p) => JSON.parse(readFileSync(p, 'utf8'));
const nurEnglisch = (x) => {
  if (Array.isArray(x)) return x.map(nurEnglisch);
  if (!x || typeof x !== 'object') return x;
  return Object.fromEntries(Object.entries(x).filter(([k]) => k !== 'zh').map(([k, v]) => [k, nurEnglisch(v)]));
};

function kuerze(d) {
  const ohne = (o, ...k) => Object.fromEntries(Object.entries(o).filter(([x]) => !k.includes(x)));
  return nurEnglisch({
    schema: d.schema,
    set: d.set,
    setKey: d.setKey,
    patch: d.patch,
    build: d.build,
    channel: d.channel,
    roles: Object.fromEntries(Object.entries(d.roles).map(([k, r]) => [k, ohne(r, 'desc')])),
    units: d.units.map((u) => ({ ...ohne(u, 'img', 'code', 'price'), ability: ohne(u.ability, 'footer', 'name'), variants: Object.fromEntries(Object.entries(u.variants).map(([k, v]) => [k, ohne(v, 'footer')])) })),
    traits: d.traits.map((t) => ({ ...ohne(t, 'img', 'desc'), tiers: t.tiers.map((s) => ohne(s, 'desc')) })),
    items: d.items.map((i) => ohne(i, 'img')),
    augments: d.augments.map((a) => ohne(a, 'img')),
  });
}

const spielPfad = `${ziel}spiel.json`;
const daten = process.argv[2] ? kuerze(lies(process.argv[2])) : lies(spielPfad).daten;

const { zuordnung } = await import('./quelle/zuordnung.ts');
const karte = zuordnung(daten);
const kosten = new Map(daten.units.map((u) => [u.id, u.cost]));
const offen = new Set();
const felder = lies(hier('../app/Resources/comps_alle.json')).comps.map((c) => {
  const traegt = new Map((c.items ?? []).map((x) => [x.unit.bild, x.items.map((i) => i.bild)]));
  const units = c.aufstellung.flatMap((a) => {
    const u = karte.einheit(a.bild);
    if (!u) {
      offen.add(a.bild);
      return [];
    }
    const i = (traegt.get(a.bild) ?? []).map((x) => karte.item(x) ?? (offen.add(x), null)).filter(Boolean).slice(0, 3);
    return [{ u, s: a.sterne ?? 2, r: a.row, c: a.col, i, rolle: a.rolle }];
  });
  const rang = (x) => (x.i.length && x.rolle === 'carry' ? 0 : x.i.length ? 1 : x.rolle === 'tank' ? 2 : 3);
  units.sort((a, b) => rang(a) - rang(b) || kosten.get(a.u) - kosten.get(b.u));
  return { units: units.map(({ rolle, ...x }) => x) };
});
writeFileSync(spielPfad, JSON.stringify({ daten, felder }));
for (const f of ['rechner.js', 'spiel.json', 'LIZENZ.txt']) console.log(f, statSync(ziel + f).size, 'Bytes');
if (offen.size) console.log('nicht zugeordnet:', [...offen].join(' '));
