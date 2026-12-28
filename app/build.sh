#!/bin/zsh
set -e
cd "$(dirname "$0")"
A=build/TFT-Planer.app
rm -rf "$A"
mkdir -p "$A/Contents/MacOS"
cp Info.plist "$A/Contents/"
cp -R Resources "$A/Contents/Resources"
cp AppIcon.icns "$A/Contents/Resources/"
swiftc -O -wmo -num-threads 4 -swift-version 5 -enable-bare-slash-regex -parse-as-library -target arm64-apple-macosx14.0 Model.swift Rang.swift Wechsel.swift Bank.swift ItemLeser.swift ItemRat.swift Wissen.swift Schluesselbund.swift SpielFenster.swift Sparsam.swift Zielboard.swift Fensterlage.swift CoachSitzung.swift Coach.swift BoardOverlay.swift Anweisung.swift Views.swift Partien.swift Film.swift Mitschnitt.swift Analyse.swift PartienViews.swift AnalyseViews.swift Pruefung.swift AnalysePruefung.swift Main.swift -o "$A/Contents/MacOS/TFTPlaner"
ID=$(security find-identity -v -p codesigning | awk '/Apple Development/{print $2; exit}')
codesign --force --sign "${ID:--}" "$A"
echo "gebaut: $PWD/$A"
