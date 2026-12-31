import { readFileSync } from 'node:fs';
import { runInThisContext } from 'node:vm';
import { Worker } from 'node:worker_threads';

export const pfad = (p) => new URL(p, import.meta.url);

const huelle = `const { parentPort } = require('node:worker_threads');
const self = { postMessage: (m) => parentPort.postMessage(m) };
parentPort.on('message', (data) => self.onmessage({ data }));
`;

export const arbeiter = (quelle) => {
  const w = new Worker(huelle + quelle, { eval: true });
  const a = { postMessage: (m) => w.postMessage(m), terminate: () => void w.terminate(), onmessage: null, onerror: null };
  w.on('message', (data) => a.onmessage?.({ data }));
  w.on('error', (e) => a.onerror?.(e));
  return a;
};

export const buendel = (datei) => pfad(`${process.env.STELLUNG_BUENDEL ?? '../app/Resources/stellung'}/${datei}`);

export function lade() {
  runInThisContext(readFileSync(buendel('rechner.js'), 'utf8'));
  return { stellung: globalThis.stellung, text: readFileSync(buendel('spiel.json'), 'utf8') };
}

export function sitzung({ kerne = 4, fabrik = arbeiter } = {}) {
  const { stellung, text } = lade();
  let hoert = null;
  const alle = [];
  stellung.start(text, {
    kerne,
    arbeiter: fabrik,
    antwort: (t) => {
      const a = JSON.parse(t);
      alle.push(a);
      hoert?.(a);
    },
  });
  const rechne = (anfrage) =>
    new Promise((fertig) => {
      const zwischen = [];
      const nr = anfrage?.nr ?? 0;
      hoert = (a) => {
        if (a.nr !== nr) return;
        if (a.art === 'zwischen') zwischen.push(a);
        else fertig({ ...a, zwischen });
      };
      stellung.rechne(anfrage);
    });
  return { stellung, text, alle, rechne, ende: () => stellung.beenden() };
}
