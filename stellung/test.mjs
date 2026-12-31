import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { gunzipSync } from 'node:zlib';
import { abdruck, szenario } from './golden/faelle.mjs';
import { arbeiter, lade, pfad, sitzung } from './knoten.mjs';

const json = (p) => JSON.parse(readFileSync(pfad(p), 'utf8'));
const res = (p) => json(`../app/Resources/${p}`);
const comps = res('comps_alle.json').comps;
const brett = (i) =>
  comps[i].aufstellung.map((a) => ({
    unit: a.bild,
    sterne: a.sterne,
    items: (comps[i].items.find((x) => x.unit.bild === a.bild)?.items ?? []).map((x) => x.bild),
    row: a.row,
    col: a.col,
  }));
const anfrage = (mehr = {}) => ({
  nr: 1,
  stage: 4,
  round: 5,
  budgetMs: 1800,
  samen: 1,
  maxZuege: 3,
  ich: { level: 8, hp: 60, gold: 30, augments: [], units: brett(30) },
  gegner: [8, 9, 11].map((i, k) => ({ name: `g${k + 1}`, gewicht: 1, alter: 1, bekannt: true, level: 8, units: brett(i) })),
  ...mehr,
});
const ohneZeit = ({ ms, zwischen, ...x }) => x;
const warte = (ms) => new Promise((r) => setTimeout(r, ms));

function wende(units, zuege) {
  const u = units.map((x) => ({ ...x }));
  for (const z of zuege) {
    const a = u[z.unit];
    assert.deepEqual([a.row, a.col], z.von);
    const dort = u.findIndex((x) => x.row === z.nach[0] && x.col === z.nach[1]);
    if (z.tausch === null) assert.equal(dort, -1);
    else {
      assert.equal(dort, z.tausch);
      Object.assign(u[z.tausch], { row: a.row, col: a.col });
    }
    Object.assign(a, { row: z.nach[0], col: z.nach[1] });
  }
  return u;
}

test('goldene Kämpfe: Bündel und gekürzte Daten sind bitgleich zum ursprünglichen Simulator', () => {
  const { stellung, text } = lade();
  stellung.start(text, { kerne: 0, antwort: () => {} });
  const g = JSON.parse(gunzipSync(readFileSync(pfad('golden/golden.json.gz'))).toString());
  assert.ok(g.faelle.length >= 300);
  const falsch = [];
  g.faelle.forEach((f, i) => {
    const ist = abdruck(stellung.intern.kampf(szenario(f), f[2]));
    if (JSON.stringify(ist) !== JSON.stringify(g.soll[i])) falsch.push(i);
  });
  stellung.beenden();
  assert.deepEqual(falsch.slice(0, 10), [], `${falsch.length} von ${g.faelle.length} weichen ab`);
});

test('Zuordnung aller Bildschlüssel der App', () => {
  const { stellung, text } = lade();
  stellung.start(text, { kerne: 0, antwort: () => {} });
  const { karte, data } = stellung.intern.wissen();
  const keinKampf = ['da_consumable_championduplicator', 'da_consumable_goldenitemremover', 'da_consumable_itemremover', 'da_consumable_lesserchampionduplicator', 'da_reforger'];
  const bilder = readdirSync(pfad('../app/Resources/img')).map((f) => f.replace(/\.webp$/, ''));
  const items = new Set([...res('items.json').map((i) => i.bild), ...Object.keys(res('embleme.json')), ...bilder.filter((b) => b.startsWith('da_'))]);
  const einheiten = new Set([...Object.keys(res('traits.json').units), ...bilder.filter((b) => !b.startsWith('da_'))]);
  const sammle = (x) => {
    if (Array.isArray(x)) x.forEach(sammle);
    else if (x && typeof x === 'object') {
      if (x.bild) (x.bild.startsWith('da_') ? items : einheiten).add(x.bild);
      Object.values(x).forEach(sammle);
    }
  };
  sammle(comps);
  assert.deepEqual([...einheiten].filter((e) => !karte.einheit(e)), []);
  assert.deepEqual([...items].filter((i) => !karte.item(i)).sort(), keinKampf);
  assert.deepEqual(Object.keys(res('champion_ids_set19.json')).filter((id) => !karte.einheit(id)), []);
  for (const e of Object.keys(res('embleme.json'))) assert.ok(data.items.find((i) => i.id === karte.item(e)).trait, e);
  stellung.beenden();
});

test('Schnittstelle, Zugfolge, Laufzeit und Abbruch', async (t) => {
  const s = sitzung({ kerne: 4 });
  t.after(s.ende);
  await warte(1500);
  const a = anfrage({ nr: 7 });
  const ab = performance.now();
  const e = await s.rechne(a);
  const dauer = performance.now() - ab;
  assert.equal(e.art, 'fertig', e.grund);
  assert.equal(e.nr, 7);
  assert.ok(dauer < 2600, `${dauer} ms`);
  console.log(`  Laufzeit ${Math.round(dauer)} ms bei ${a.budgetMs} ms Budget, ${e.kaempfe} Kämpfe`);
  for (const x of [e, e.frei]) {
    for (const k of ['vorher', 'nachher']) {
      assert.ok(x[k].quote >= 0 && x[k].quote <= 1 && x[k].n > 0);
      assert.deepEqual(Object.keys(x[k].je).sort(), ['g1', 'g2', 'g3']);
    }
    assert.equal(typeof x.sicher, 'boolean');
    assert.equal(x.sicher, x.zuege.length > 0);
    wende(a.ich.units, x.zuege);
  }
  assert.ok(e.zuege.length <= 3);
  assert.deepEqual(e.ohne, []);
  assert.ok(e.zwischen.every((z) => z.art === 'zwischen' && z.nr === 7 && z.vorher.n > 0));

  s.alle.length = 0;
  const abgebrochen = s.stellung.rechne(anfrage({ nr: 8, budgetMs: 5000 }));
  await warte(400);
  const neu = await s.rechne(anfrage({ nr: 9, budgetMs: 600 }));
  assert.equal(neu.art, 'fertig');
  await abgebrochen;
  await s.stellung.rechne(anfrage({ nr: 11, maxKaempfe: 100 }));
  assert.ok(s.alle.some((x) => x.nr === 11 && x.art === 'fertig'), 'das Versprechen löst erst nach der Antwort auf');
  await warte(300);
  assert.ok(!s.alle.some((x) => x.nr === 8 && x.art === 'fertig'));

  s.alle.length = 0;
  s.stellung.rechne(anfrage({ nr: 10 }));
  await warte(200);
  s.stellung.stopp();
  const stand = s.alle.length;
  await warte(2200);
  assert.equal(s.alle.length, stand);
  assert.ok(!s.alle.some((x) => x.art === 'fertig'));
  s.ende();
});

test('gleiche Anfrage, gleicher Samen, feste Kampfzahl: gleiche Antwort mit 4, 1 und 0 Arbeitern', async (t) => {
  const laeufe = [];
  for (const [kerne, fabrik] of [
    [4, arbeiter],
    [1, arbeiter],
    [4, () => {
      throw new Error('keine Arbeiter');
    }],
  ]) {
    const s = sitzung({ kerne, fabrik });
    t.after(s.ende);
    const a = await s.rechne(anfrage({ maxKaempfe: 900 }));
    const b = await s.rechne(anfrage({ maxKaempfe: 900 }));
    assert.equal(a.art, 'fertig', a.grund);
    assert.deepEqual(ohneZeit(b), ohneZeit(a));
    laeufe.push(ohneZeit(a));
    s.ende();
  }
  assert.deepEqual(laeufe[1], laeufe[0]);
  assert.deepEqual(laeufe[2], laeufe[0]);
});

test('unbrauchbare Eingaben', async (t) => {
  const s = sitzung({ kerne: 2 });
  t.after(s.ende);
  const fest = { maxKaempfe: 500 };
  const basis = anfrage().ich;

  const unbekannt = await s.rechne(anfrage({ ...fest, ich: { ...basis, units: [...basis.units, { unit: 'gibtsnicht', sterne: 1, items: ['da_gibtsnicht'], row: 2, col: 2 }] } }));
  assert.equal(unbekannt.art, 'fertig', unbekannt.grund);
  assert.ok(unbekannt.ohne.includes('gibtsnicht'));
  for (const z of [...unbekannt.zuege, ...unbekannt.frei.zuege]) assert.notDeepEqual(z.nach, [2, 2]);

  const doppelt = await s.rechne(anfrage({ ...fest, ich: { ...basis, units: [...basis.units, { ...basis.units[0] }] } }));
  assert.equal(doppelt.art, 'fertig', doppelt.grund);
  assert.ok(doppelt.ohne.some((x) => x.startsWith('doppelt:')));

  const festgehalten = basis.units.map((u, i) => ({ ...u, fest: i < 4 }));
  const fix = await s.rechne(anfrage({ ...fest, maxZuege: 2, ich: { ...basis, units: festgehalten } }));
  assert.ok(fix.zuege.length <= 2);
  for (const z of [...fix.zuege, ...fix.frei.zuege]) assert.ok(z.unit >= 4 && (z.tausch === null || z.tausch >= 4));

  for (const gegner of [
    [],
    [{ name: 'g1', bekannt: false, level: 8, units: [] }],
    [{ name: 'g1', bekannt: true, level: 8, units: [] }],
  ]) {
    const e = await s.rechne(anfrage({ ...fest, gegner }));
    assert.equal(e.art, 'fertig', e.grund);
    assert.ok(e.vorher.quote < 0.999, 'ein unbekannter Gegner ist kein leichter Sieg');
    assert.ok(Object.keys(e.vorher.je).length >= 1);
  }
  const gemischt = await s.rechne(anfrage({ ...fest, gegner: [anfrage().gegner[0], { name: 'g2', bekannt: false, level: 7, units: [] }] }));
  assert.deepEqual(Object.keys(gemischt.vorher.je).sort(), ['g1', 'g2']);
  const mitFeld = await s.rechne(anfrage({ ...fest, gegner: [{ name: 'g1', bekannt: false, level: 8, units: [] }, { ...anfrage().gegner[0], name: 'f1', alter: 3 }] }));
  assert.deepEqual(Object.keys(mitFeld.vorher.je), ['f1']);

  const sterne = await s.rechne(anfrage({ ...fest, ich: { ...basis, units: basis.units.map((u) => ({ ...u, sterne: 0 })) } }));
  assert.equal(sterne.art, 'fertig');

  for (const [nr, kaputt] of [
    [0, null],
    [0, '{'],
    [2, { nr: 2 }],
    [3, anfrage({ nr: 3, ich: { units: [] } })],
    [4, anfrage({ nr: 4, ich: { units: [{ unit: 'kaisa', row: 9, col: -1 }] } })],
  ]) {
    s.alle.length = 0;
    s.stellung.rechne(kaputt);
    await warte(100);
    assert.deepEqual(s.alle.map((x) => [x.art, x.nr]), [['fehler', nr]]);
  }
  s.ende();

  const meldungen = [];
  const { stellung, text } = lade();
  stellung.rechne(anfrage());
  globalThis.webkit = { messageHandlers: { stellung: { postMessage: (t) => meldungen.push(['webkit', JSON.parse(t).art]) } } };
  stellung.start('kein json', { kerne: 0 });
  delete globalThis.webkit;
  globalThis.chrome = { webview: { postMessage: (t) => meldungen.push(['chrome', JSON.parse(t).art]) } };
  stellung.start(JSON.stringify({ daten: JSON.parse(text).daten, felder: [] }), { kerne: 0 });
  stellung.rechne(anfrage({ gegner: [] }));
  delete globalThis.chrome;
  stellung.beenden();
  assert.deepEqual(meldungen, [
    ['webkit', 'fehler'],
    ['chrome', 'fehler'],
  ]);
});

test('verlesene Gegnerbretter werden bis zum Level ergänzt, das eigene Brett nicht', () => {
  const { stellung, text } = lade();
  stellung.start(text, { kerne: 0, antwort: () => {} });
  const basis = anfrage();
  const gegner = basis.gegner[0];
  const lies = (units, mehr = {}) => stellung.intern.lies(anfrage({ gegner: [{ ...gegner, units, ...mehr }] })).gegner[0].brett.units;
  const sechs = gegner.units.slice(0, 6);
  const voll = lies(sechs);
  assert.equal(voll.length, 8);
  assert.equal(new Set(voll.map((u) => u.row * 7 + u.col)).size, 8);
  for (const u of voll.slice(6)) {
    assert.deepEqual(u.items, []);
    assert.ok(voll.slice(0, 6).some((x) => x.id === u.id && x.star === u.star));
  }
  assert.equal(lies(gegner.units.slice(0, 4)).length, 6);
  assert.equal(lies(gegner.units.slice(0, 3)).length, 3);
  assert.equal(lies(sechs, { level: undefined }).length, 6);
  const belegt = new Set(sechs.map((u) => u.row * 7 + u.col));
  const frei = [...Array(28).keys()].find((f) => !belegt.has(f));
  assert.equal(lies([...sechs, { unit: 'gibtsnicht', row: (frei / 7) | 0, col: frei % 7 }]).length, 8);
  assert.equal(stellung.intern.lies(anfrage({ ich: { ...basis.ich, units: basis.ich.units.slice(0, 6) } })).ich.units.length, 6);
  stellung.beenden();
});

test('Eichung ändert nur die angezeigten Quoten', async (t) => {
  const s = sitzung({ kerne: 2 });
  t.after(s.ende);
  const a = anfrage({ maxKaempfe: 900 });
  const roh = await s.rechne(a);
  const tabelle = s.stellung.intern.eichung;
  const vorher = tabelle.map((x) => [...x]);
  tabelle.splice(0, tabelle.length, [0, 0.2], [0.5, 0.4], [1, 0.6]);
  const geeicht = await s.rechne(a);
  tabelle.splice(0, tabelle.length, ...vorher);
  const soll = (q) => (q <= 0.5 ? 0.2 + q * 0.4 : 0.4 + (q - 0.5) * 0.4);
  for (const [x, y] of [
    [roh, geeicht],
    [roh.frei, geeicht.frei],
  ]) {
    assert.deepEqual(y.zuege, x.zuege);
    assert.equal(y.sicher, x.sicher);
    for (const k of ['vorher', 'nachher']) {
      assert.ok(Math.abs(y[k].quote - soll(x[k].quote)) < 0.002);
      for (const g of Object.keys(x[k].je)) assert.ok(Math.abs(y[k].je[g] - soll(x[k].je[g])) < 0.002);
    }
  }
});

test('unbenannte Gegner bekommen einen Ersatz auf ihrem Feld, eigene sperren das Feld', () => {
  const { stellung, text } = lade();
  stellung.start(text, { kerne: 0, antwort: () => {} });
  const { data } = stellung.intern.wissen();
  const fern = (u) => data.units.find((d) => d.id === u.id).stats.range > 2;
  const basis = anfrage();
  const gegner = basis.gegner[0];
  const freie = (units) => {
    const belegt = new Set(units.map((u) => u.row * 7 + u.col));
    return [...Array(28).keys()].filter((f) => !belegt.has(f));
  };
  const lies = (units) => stellung.intern.lies(anfrage({ gegner: [{ ...gegner, level: 8, units }] }));
  const auf = (brett, x) => brett.find((u) => u.row === x.row && u.col === x.col);

  const erkannt = gegner.units.slice(0, 5);
  const orte = freie(erkannt);
  const ort = (row) => {
    const f = orte.find((x) => ((x / 7) | 0) === row);
    orte.splice(orte.indexOf(f), 1);
    return { row, col: f % 7 };
  };
  const fragen = [
    { unit: '?', ...ort(0), sterne: 3, items: ['da_guinsoosrageblade'] },
    { unit: '?', ...ort(1) },
    { unit: '?', ...ort(2) },
    { unit: '?', ...ort(3), sterne: 2 },
  ];
  const a = lies([...erkannt, ...fragen]);
  const brett = a.gegner[0].brett.units;
  assert.equal(brett.length, 9);
  assert.deepEqual(a.ohne, []);
  for (const x of fragen) assert.equal(fern(auf(brett, x)), x.row >= 2, `Reihe ${x.row}`);
  assert.equal(auf(brett, fragen[0]).star, 3);
  assert.equal(auf(brett, fragen[0]).items.length, 1);
  assert.equal(auf(brett, fragen[3]).star, 2);
  assert.deepEqual(auf(brett, fragen[1]).items, []);

  const wenige = lies([gegner.units[0], ...fragen.filter((x) => !(x.row === gegner.units[0].row && x.col === gegner.units[0].col))]).gegner[0].brett.units;
  assert.equal(wenige.length, 5);
  const nur = lies(fragen).gegner[0];
  assert.equal(nur.name, 'g1');
  assert.equal(nur.brett.units.length, 4);
  for (const x of fragen) assert.equal(fern(auf(nur.brett.units, x)), x.row >= 2, `ohne Vorlage, Reihe ${x.row}`);

  const feld = freie(basis.ich.units)[0];
  const eigen = stellung.intern.lies(anfrage({ ich: { ...basis.ich, units: [...basis.ich.units, { unit: '?', row: (feld / 7) | 0, col: feld % 7 }] } }));
  assert.equal(eigen.ich.units.length, basis.ich.units.length);
  assert.ok(eigen.gesperrt.has(feld));
  assert.deepEqual(eigen.ohne, ['?']);
  stellung.beenden();
});
