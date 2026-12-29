const fs = require('fs');
const readline = require('readline');
const log = process.env.PROBE_LOG;
const antworten = {
  LAGE: { runde: '3-2', level: 6, gold: 54, hp: 74, aktion: 'KAUFEN', kaufen: ['Olaf', 'Taric'], schritt: 'Buy Olaf and Taric', ablauf: ['SPAREN 50', 'LEVEL 7 @4-1', 'SUCHEN Vayne'], empfehlung: 'Your streak pays for level 7.' },
  DETAILS: {
    bank: ['Olaf 92', null, 'Kennen 95', null, 'Lillia 90', null, null, null, null],
    verkaufen: [{ platz: 1, unit: 'Olaf', grund: 'x' }, { platz: 3, unit: 'Kennen', grund: 'reaches 50 gold' }, { platz: 5, unit: 'Lillia', grund: 'not in your comp' }],
    traeger: ['Gnar 90', 'Taric 90'],
    fehlt: ['Camille', 'Gragas'],
    items: "Last Whisper on Gnar; keep Tear of the Goddess", board: 'Olaf and Taric in front, Varus in the corner.', aufstellung: [],
    pivot: { empfohlen: false, comp: null, grund: 'Your items fit Vayne.' }
  }
};
const spaeher = { gegner: 'Test A', units: [
  { unit: 'Qiyana', seite: 'gegner', sterne: 2, sicher: 92 }, { unit: 'Gragas', seite: 'gegner', sterne: 2, sicher: 90 }, { unit: 'Qiyana', seite: 'spieler', sterne: 1, sicher: 95 }] };
const analyse = String.raw`{"fazit":{"de":"Du hattest ab 4-1 über 60 Gold auf der Bank, während deine HP von 49 auf 18 fielen.","en":"From 4-1 you sat on more than 60 gold while your health fell from 49 to 18."},
 "fokus":{"de":"Unter 50 HP rollst du auf 4-2 bis 20 Gold.","en":"Below 50 HP, roll down to 20 gold on 4-2."},
 "staerken":[{"runde":"2-1","text":{"de":"Level 4 pünktlich auf 2-1.","en":"Level 4 on time at 2-1."}}],
 "fehler":[
  {"runde":"4-5","art":"rollen","schwere":3,"urheber":"spieler","was":{"de":"76 Gold bei 29 HP behalten, obwohl der Coach Rollen riet.","en":"You kept 76 gold at 29 HP although the coach told you to roll."},"besser":{"de":"Auf 4-2 bis 20 Gold rollen, bis Vayne zwei Sterne hat.","en":"Roll down to 20 gold on 4-2 until Vayne has two stars."},"regel":"gibtesnicht"},
  {"runde":"3-2","art":"level","schwere":2,"urheber":"spieler","was":{"de":"Mit 44 Gold auf Level 5 geblieben, Level 6 kam erst auf 3-5.","en":"You stayed level 5 with 44 gold, level 6 only came on 3-5."},"besser":{"de":"Level 6 auf 3-2 kaufen, die Zinsen bleiben fast gleich.","en":"Buy level 6 on 3-2, your interest barely changes."},"regel":"lv6"},
  {"runde":"4-1","art":"items","schwere":2,"urheber":"coach","was":{"de":"Vier Komponenten lagen seit 3-5 ungenutzt, der Coach hat das nicht erwähnt.","en":"Four components sat unused since 3-5 and the coach never mentioned it."},"besser":{"de":"Spätestens auf 4-1 zwei Items für den Tank bauen.","en":"Build two tank items by 4-1 at the latest."},"regel":null},
  {"runde":"9-9","art":"level","schwere":2,"was":{"de":"x","en":"x"},"besser":{"de":"x","en":"x"}},
  {"runde":"3-1","art":"quatsch","was":{"de":"x","en":"x"},"besser":{"de":"x","en":"x"}}]}`;
const training = String.raw`{"anweisungen":[
 {"id":"rollen-unter-50","art":"rollen","urheber":"spieler","ab":"4-1","bis":"5-1","level":null,"gold":{"von":50,"bis":null},"hp":{"von":null,"bis":50},"text":{"de":"Sag klar, dass er jetzt bis 20 Gold rollt. Nenne die HP und die Unit, die er sucht.","en":"Tell them to roll down to 20 gold now. Name their HP and the unit they need."},"grund":{"de":"Du hältst dein Gold fest, wenn deine HP fallen.","en":"You hold on to your gold while your health drops."},"belege":["P1","P2","P3"]},
 {"id":"level-6","art":"level","urheber":"spieler","ab":"3-2","bis":"3-3","level":{"von":null,"bis":5},"gold":null,"hp":null,"text":{"de":"Level 6 ist der erste Klick dieser Runde, vor jedem Kauf.","en":"Level 6 is the first click of this round, before any purchase."},"grund":{"de":"Du levelst in Stage 3 eine bis zwei Runden zu spät.","en":"You level one or two rounds late in stage 3."},"belege":["P1","P2"]},
 {"id":"komponenten","art":"items","urheber":"coach","ab":"3-5","bis":"4-5","level":null,"gold":null,"hp":null,"text":{"de":"Liegen drei oder mehr Komponenten auf der Item-Bank, nenne im Feld items ein Item, das er sofort baut.","en":"With three or more components on the item bench, name one item to build right now."},"grund":{"de":"Der Coach hat ungenutzte Komponenten mehrfach übersehen.","en":"The coach overlooked unused components several times."},"belege":["P2","P3"]},
 {"id":"nur-einmal","art":"items","text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1"]},
 {"id":"verdreht","art":"level","ab":"5-1","bis":"3-1","text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1","P2"]},
 {"id":"unsinn","art":"level","level":{"von":40,"bis":50},"text":{"de":"a","en":"a"},"grund":{"de":"a","en":"a"},"belege":["P1","P2"]}]}`;
readline.createInterface({ input: process.stdin }).on('line', zeile => {
  const n = JSON.parse(zeile);
  if (n.type !== 'user') return;
  const text = n.message.content.filter(c => c.type === 'text').map(c => c.text).join('\n');
  const bilder = n.message.content.filter(c => c.type === 'image').map(c => Buffer.from(c.source.data, 'base64'));
  const art = text.startsWith('Ergebnis') ? 'ANALYSE' : /^(BISHERIGE|P1)/.test(text) ? 'TRAINING' : text.startsWith('Runde ') ? 'SPAEHER' : text.split('\n')[0];
  if (log) {
    fs.appendFileSync(log, JSON.stringify({ art, text, bilder: bilder.map(b => b.length) }) + '\n');
    bilder.forEach(b => fs.writeFileSync(`${log}-${art}.jpg`, b));
  }
  const frueh = art === 'LAGE' && text.includes('FRÜHPHASE:');
  const marke = `${log}-frueh`;
  if (art === 'LAGE' && log) fs.writeFileSync(marke, frueh ? '1' : '');
  if (art === 'DETAILS' && log && fs.existsSync(marke) && fs.readFileSync(marke, 'utf8') === '1')
    antworten.DETAILS = { ...antworten.DETAILS, items: 'keep Recurve Bow', board: 'Kennen in front, next to Gnar.' };
  const antwort = art === 'ANALYSE' ? analyse : art === 'TRAINING' ? training : art === 'SPAEHER' ? JSON.stringify(spaeher)
    : JSON.stringify(frueh ? { ...antworten.LAGE, runde: '2-1', level: 4, gold: 12, hp: 100, kaufen: ['Kennen'], schritt: 'Buy Kennen', ablauf: ['STELLEN Kennen', 'SPAREN 10'], empfehlung: 'Kennen completes your pair.', start: { tempo: 'STARK', comp: process.env.PROBE_COMP } } : antworten[art] || {});
  setTimeout(() => {
  for (let i = 0; i < antwort.length; i += 40)
    console.log(JSON.stringify({ type: 'stream_event', event: { delta: { type: 'text_delta', text: antwort.slice(i, i + 40) } } }));
  console.log(JSON.stringify({ type: 'result', is_error: false, result: antwort }));
  }, 1200);
});
