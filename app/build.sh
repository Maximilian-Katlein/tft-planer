#!/bin/zsh
set -e
cd "$(dirname "$0")"
A=build/TFT-Planer.app
rm -rf "$A"
mkdir -p "$A/Contents/MacOS"
cp Info.plist "$A/Contents/"
V=$(sed -nE 's/^## Patch ([0-9]+\.[0-9]+\.[0-9]+).*/\1/p' ../CHANGELOG.md | head -1)
plutil -replace CFBundleShortVersionString -string "$V" "$A/Contents/Info.plist"
plutil -replace CFBundleVersion -string "$V" "$A/Contents/Info.plist"
cp -R Resources "$A/Contents/Resources"
cp AppIcon.icns "$A/Contents/Resources/"
swiftc -O -wmo -num-threads 4 -swift-version 5 -enable-bare-slash-regex -parse-as-library -target arm64-apple-macosx14.0 Model.swift Rang.swift Wechsel.swift Bank.swift ItemLeser.swift ItemRat.swift Wissen.swift CoachStil.swift Schluesselbund.swift SpielFenster.swift Sparsam.swift Zielboard.swift Traits.swift BrettLoeser.swift TraitLeser.swift Engine.swift EngineTexte.swift EngineVerlauf.swift Planwahl.swift HpLeser.swift Muenze.swift EngineLagebau.swift EngineRechner.swift EngineRat.swift EngineKi.swift Stellung.swift StellungRechner.swift StellungDienst.swift StellungAnzeige.swift Prognose.swift PrognoseStand.swift ZahlenLeser.swift PrognoseAnzeige.swift GegnerLeser.swift ListenLeser.swift TafelLeser.swift GegnerSeher.swift Freischalt.swift Serie.swift Bestand.swift Kader.swift FreiLeser.swift Zugplan.swift Zuglehre.swift Platzierung.swift ZugPlaner.swift Mitspieler.swift ZugStil.swift ZugKarte.swift WegKarte.swift ZugBrett.swift ZugVergleich.swift ZugPruefung.swift KaderPruefung.swift Brett.swift Fensterlage.swift Update.swift Akademie.swift Strategie.swift Bauart.swift CoachSitzung.swift Coach.swift BoardOverlay.swift Bildsprache.swift Anweisung.swift FensterStil.swift Fenster.swift KontoBlatt.swift Views.swift Partien.swift Film.swift Mitschnitt.swift Start.swift Rivalen.swift Planbindung.swift BrettPruefung.swift BrettLeserPruefung.swift EnginePruefung.swift EngineAppPruefung.swift StartPruefung.swift StrategiePruefung.swift Analyse.swift PartienViews.swift AnalyseViews.swift Pruefung.swift AnalysePruefung.swift StellungPruefung.swift PrognosePruefung.swift FensterPruefung.swift Spieldaten.swift SpieldatenPruefung.swift Main.swift -o "$A/Contents/MacOS/TFTPlaner"
ID=$(security find-identity -v -p codesigning | awk '/Apple Development/{print $2; exit}')
codesign --force --sign "${ID:--}" "$A"
echo "gebaut: $PWD/$A"
