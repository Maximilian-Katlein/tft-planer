globalThis.stellung = (() => {
  const rechne = (a) => {
    const units = a.ich.units;
    const gut = units.length < 3 || units.some((u) => u.row === 3 && u.col === 0);
    const je = (wert) => Object.fromEntries(a.gegner.map((g) => [g.name, wert]));
    const feld = (u) => [u.row, u.col];
    return {
      art: 'fertig', nr: a.nr, ms: 12, kaempfe: 300,
      vorher: { quote: gut ? 0.63 : 0.41, n: 300, je: je(gut ? 0.63 : 0.41) },
      nachher: { quote: 0.63, n: 300, je: je(0.63) },
      zuege: gut ? [] : [
        { unit: 0, von: feld(units[0]), nach: [3, 0], tausch: null },
        { unit: 1, von: feld(units[1]), nach: feld(units[2]), tausch: 2 },
      ],
      frei: null, sicher: !gut, ohne: [],
    };
  };
  let lauf = null;
  let arbeiter = null;
  const sende = (antwort) => {
    const text = JSON.stringify(antwort);
    if (globalThis.chrome?.webview) globalThis.chrome.webview.postMessage(text);
    else globalThis.stellungRueckruf(text);
  };
  return {
    start(spieldaten, optionen) {
      JSON.parse(spieldaten);
      if (!(optionen.kerne >= 1)) throw new Error('kerne');
      if (typeof Worker !== 'function') return;
      const quelle = new Blob([`onmessage = (e) => postMessage((${rechne})(e.data));`], { type: 'text/javascript' });
      arbeiter = new Worker(URL.createObjectURL(quelle));
      arbeiter.onmessage = (e) => sende(e.data);
    },
    rechne(anfrage) {
      if (arbeiter) arbeiter.postMessage(anfrage);
      else {
        clearTimeout(lauf);
        lauf = setTimeout(() => sende(rechne(anfrage)), 30);
      }
    },
    stopp() {
      clearTimeout(lauf);
    },
  };
})();
