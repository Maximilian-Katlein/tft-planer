# Stellung: Rechner

Sucht die Aufstellung, die gegen die möglichen nächsten Gegner am häufigsten gewinnt. Die Kampfmechanik stammt aus [tft-simulator](https://github.com/hao511/tft-simulator) (MIT, `LICENSE`), Stand 96b0db5.

## Bauen

    cd stellung
    npm install --no-save --ignore-scripts esbuild@0.28.2
    node baue.mjs

Das schreibt `app/Resources/stellung/rechner.js` und `LIZENZ.txt` und erneuert in `spiel.json` die allgemeinen Gegnerbretter aus `comps_alle.json`. Neue Spieldaten eines Patches: `node baue.mjs <pfad>/public/data/set19/<patch>.json` aus dem Simulator-Repo. Liegt esbuild woanders: `ESBUILD_DIR=<ordner mit node_modules> node baue.mjs`.

## Prüfen

    node test.mjs
    node bench.mjs --budgets 600,1800,5000
    node bench.mjs --budgets 1500 --kaempfe 1500 --fehler

`--kaempfe` rechnet mit fester Kampfzahl statt mit Zeit und ist damit unabhängig von der Auslastung des Rechners. `--fehler` gibt dem Rechner verlesene Gegnerbretter: ein bis zwei fehlende oder falsche Einheiten, fehlende Items, unbekannte Sterne.

`golden/golden.json.gz` hält 840 Kämpfe fest, gerechnet mit dem unveränderten Simulator. Jede Änderung an `quelle/engine` muss sie bitgleich lassen. Nach einem Patch müssen sie mit dem Simulator des neuen Stands neu erzeugt werden.

## Schnittstelle

`stellung.start(spieltext, {kerne})`, `stellung.rechne(anfrage)`, `stellung.stopp()`, `stellung.beenden()`. In Node zusätzlich `antwort` (Rückruf) und `arbeiter` (siehe `knoten.mjs`).

`rechne` gibt ein Versprechen zurück, das nach der letzten Antwort oder nach einem Abbruch auflöst. Eine WebKit-Ansicht, die nicht sichtbar ist, soll darauf warten (`callAsyncJavaScript("await stellung.rechne(anfrage)")`): Ohne offenen Aufruf drosselt WebKit den Webprozess nach etwa einer Sekunde.

Zusätze zur Anfrage: `maxKaempfe` rechnet mit fester Kampfzahl statt mit `budgetMs` und gibt dann bei gleichem Samen die gleiche Antwort. `feld` nimmt allgemeine Gegnerbretter in der Form von `gegner`; Einträge in `gegner`, die `f1`, `f2` … heißen, zählen genauso.

## Eichung der Anzeige

`quelle/eichung.ts` bildet die gerechnete Siegquote auf die angezeigte ab: eine Tabelle aus Stützpunkten, dazwischen linear. Sie wirkt nur auf `vorher` und `nachher` samt `je`, nicht auf die Suche und nicht auf `sicher`. Ausgeliefert ist sie die Identität.

## Ergänzte Gegnerbretter

Eine Gegnereinheit mit unbekanntem Namen (`unit: "?"`) bekommt einen Ersatz genau auf ihrem Feld: in Reihe 0 und 1 eine erkannte Einheit des Bretts mit kurzer Reichweite, in Reihe 2 und 3 eine mit langer, sonst eine typische Einheit der Stage. Gelesene Sterne und Items bleiben. Liest die App darüber hinaus weniger Einheiten als das `level`, füllt der Rechner ab Stage 2 bis zu zwei Plätze mit Kopien erkannter Einheiten ohne Items auf, sofern mindestens die Hälfte benannt ist. Auf der eigenen Seite sperrt `"?"` nur das Feld.

## Seiten und Spiegelung

`row` 0 ist die vorderste Reihe, `col` zählt von links nach rechts aus Sicht der Seite, der das Brett gehört. Im Kampf wird das Gegnerbrett um 180 Grad gedreht: Die gegnerische `col` c steht auf der eigenen Spalte 6 − c. Ein Leser, der das Gegnerbrett vom eigenen Bildschirm liest (oben, gedreht), rechnet also `col = 6 − Bildschirmspalte` und `row = 0` für die Reihe, die der Mitte am nächsten ist.
