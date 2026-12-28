const fs = require('fs');
const readline = require('readline');
const log = process.env.PROBE_LOG;
const antworten = {
  LAGE: { runde: '3-2', level: 6, gold: 54, hp: 74, aktion: 'KAUFEN', kaufen: ['Olaf', 'Taric'], schritt: 'Buy Olaf and Taric', empfehlung: 'Then stop at 50 gold and level to 7 at 4-1.' },
  DETAILS: {
    bank: ['Olaf 92', null, 'Kennen 95', null, 'Lillia 90', null, null, null, null],
    verkaufen: [{ platz: 1, unit: 'Olaf', grund: 'x' }, { platz: 3, unit: 'Kennen', grund: 'reaches 50 gold' }, { platz: 5, unit: 'Lillia', grund: 'not in your comp' }],
    traeger: ['Taric 90', 'Varus 90'],
    fehlt: ['Camille', 'Gragas'],
    items: 'Recurve Bow first, build Guinsoo\'s Rageblade on Varus.', board: 'Olaf and Taric in front, Varus in the corner.', aufstellung: [],
    pivot: { empfohlen: false, comp: null, grund: 'Your items fit Vayne.' }
  }
};
readline.createInterface({ input: process.stdin }).on('line', zeile => {
  const n = JSON.parse(zeile);
  if (n.type !== 'user') return;
  const text = n.message.content.filter(c => c.type === 'text').map(c => c.text).join('\n');
  const bilder = n.message.content.filter(c => c.type === 'image').map(c => Buffer.from(c.source.data, 'base64'));
  const art = text.split('\n')[0];
  if (log) {
    fs.appendFileSync(log, JSON.stringify({ art, text, bilder: bilder.map(b => b.length) }) + '\n');
    bilder.forEach(b => fs.writeFileSync(`${log}-${art}.jpg`, b));
  }
  const antwort = JSON.stringify(antworten[art] || {});
  setTimeout(() => {
  for (let i = 0; i < antwort.length; i += 40)
    console.log(JSON.stringify({ type: 'stream_event', event: { delta: { type: 'text_delta', text: antwort.slice(i, i + 40) } } }));
  console.log(JSON.stringify({ type: 'result', is_error: false, result: antwort }));
  }, 1200);
});
