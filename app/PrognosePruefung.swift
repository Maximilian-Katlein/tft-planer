import CoreGraphics
import ImageIO
import SwiftUI

private typealias Soll = (Bool, String) -> Void

private let erfunden = ["Nordlicht", "Kupferkessel", "Wolke", "Birke", "Falter", "Kiesel", "Laterne"]

@MainActor private func warte(_ sek: Double = 20, _ bedingung: () -> Bool) {
    let ende = Date(timeIntervalSinceNow: sek)
    while !bedingung(), Date() < ende { RunLoop.main.run(mode: .default, before: Date(timeIntervalSinceNow: 0.005)) }
}

@MainActor private func schritt(_ d: StellungDienst, _ jetzt: Date = Date()) {
    var fertig = false
    Task {
        await d.schritt(jetzt: jetzt)
        await d.prognoseFertig()
        fertig = true
    }
    warte { fertig }
}

private func ladeBild(_ pfad: String) -> CGImage? {
    CGImageSourceCreateWithURL(URL(filePath: pfad) as CFURL, nil).flatMap { CGImageSourceCreateImageAtIndex($0, 0, nil) }
}

private func z(_ name: String, _ hp: Int?, _ marke: Bool = false, _ eigen: Bool = false, _ level: Int? = nil) -> ListenZeile {
    ListenZeile(name: name, hp: hp, marke: marke, eigen: eigen, level: level)
}

private func liste(_ hp: [Int], marken: Set<Int> = [], reihe: [Int] = Array(0..<8), ohneName: Set<Int> = [], level: Int = 6) -> [ListenZeile] {
    reihe.map { i in z(ohneName.contains(i) ? "" : i == 0 ? "Ahorn" : erfunden[i - 1], hp[i], marken.contains(i), i == 0, level) }
}

private struct Verlaufsprobe {
    static let runden: [(Runde, [Int])] = [
        ("2-1", [100, 100, 100, 100, 100, 100, 100, 100]),
        ("2-2", [100, 92, 100, 93, 100, 91, 100, 94]),
        ("2-3", [100, 86, 93, 93, 90, 91, 92, 94]),
        ("2-5", [93, 86, 93, 85, 90, 82, 92, 85]),
        ("2-6", [93, 76, 85, 85, 80, 82, 82, 85]),
        ("3-1", [86, 76, 85, 74, 80, 70, 82, 73]),
        ("3-2", [86, 64, 74, 74, 68, 70, 71, 73]),
        ("3-3", [86, 52, 74, 60, 68, 57, 71, 60]),
        ("3-5", [86, 52, 61, 60, 55, 57, 56, 60]),
        ("3-6", [70, 40, 61, 46, 55, 41, 56, 60]),
        ("4-1", [70, 28, 47, 46, 40, 41, 43, 45]),
        ("4-2", [70, 16, 47, 30, 40, 24, 43, 45]),
        ("4-3", [55, 16, 33, 30, 25, 24, 43, 45]),
        ("4-5", [55, 0, 33, 14, 25, 9, 27, 45])
    ].map { (Runde.lesen($0.0)!, $0.1) }

    static func stand(bis: String, marken: Set<Int> = [2, 6]) -> PrognoseStand {
        let s = PrognoseStand()
        let ziel = Runde.lesen(bis)!
        for (r, hp) in runden where r <= ziel {
            let level = r.stage == 2 ? 4 : r.stage == 3 ? 6 : 7
            s.lies(liste(hp, marken: marken, level: level), r)
            rechne(s)
        }
        return s
    }

    static func rechne(_ s: PrognoseStand) {
        guard let m = PrognoseModell.mitgeliefert, let a = s.auftrag() else { return }
        s.uebernimm(m.rechne(a.0, vorher: a.1))
    }
}

private struct Goldlage: Decodable {
    let runde: String
    let hp, level: [[String: Int]]
    let moeglich: Int
    let samen: UInt64
    let anzahl: Int
    let zustand: [[Double]]
    let staerke: [Double]
    let plaetze: [[Double]]
    let sieg, niederlage: [Int]
    let tod: [Double]
    let weiche: [Double?]
}

private func pruefeGolden(_ soll: Soll, _ modell: PrognoseModell) {
    let pfad = URL(filePath: #filePath).deletingLastPathComponent().deletingLastPathComponent().appending(path: "prognose/golden.json")
    guard let roh = try? Data(contentsOf: pfad), let lagen = try? JSONDecoder().decode([Goldlage].self, from: roh) else {
        soll(false, "golden.json gelesen")
        return
    }
    var abweichung = (zustand: 0.0, staerke: 0.0, plaetze: 0.0, zaehler: 0, tod: 0.0, weiche: 0.0), dauer = 0.0, leer = (falsch: 0, gesamt: 0)
    for l in lagen {
        let r = Runde.lesen(l.runde)!, n = Rundenfolge.index(r)
        func tafel(_ d: [String: Int]) -> [Int: Int] { Dictionary(uniqueKeysWithValues: d.map { (Rundenfolge.index(Runde.lesen($0.key)!), $0.value) }) }
        let lage = (0..<8).map { PrognoseModell.zustand(tafel(l.hp[$0]), tafel(l.level[$0]), n).werte }
        for i in 0..<8 {
            for k in 0..<12 { abweichung.zustand = max(abweichung.zustand, abs(lage[i][k] - l.zustand[i][k])) }
            abweichung.staerke = max(abweichung.staerke, abs(modell.staerke(lage[i], stage: r.stage) - l.staerke[i]))
        }
        let start = Date()
        let eingabe = Spieleingabe(lage: lage, stage: r.stage, runde: r.round, moeglich: l.moeglich)
        let a = modell.spiele(eingabe, samen: l.samen, anzahl: l.anzahl)
        dauer += -start.timeIntervalSinceNow
        let w = PrognoseModell.weiche(a.top4(0), modell.spiele(eingabe, samen: l.samen, anzahl: l.anzahl, ohneZufall: true))
        for (ist, sollwert) in zip([w?.sieg, w?.niederlage], l.weiche) {
            if let ist, let sollwert { abweichung.weiche = max(abweichung.weiche, abs(ist - sollwert)) }
            if ist == nil || sollwert == nil {
                leer.gesamt += 1
                if (ist == nil) != (sollwert == nil) { leer.falsch += 1 }
            }
        }
        for i in 0..<8 {
            for k in 0..<8 { abweichung.plaetze = max(abweichung.plaetze, abs(a.plaetze[i][k] - l.plaetze[i][k])) }
            abweichung.tod = max(abweichung.tod, abs(a.tod[i] - l.tod[i]))
        }
        for k in 0..<9 { abweichung.zaehler = max(abweichung.zaehler, abs(a.sieg[k] - l.sieg[k]), abs(a.niederlage[k] - l.niederlage[k])) }
    }
    print("      Golden: \(lagen.count) Lagen, größte Abweichung Zustand \(abweichung.zustand), Stärke \(abweichung.staerke), Plätze \(abweichung.plaetze), Zähler \(abweichung.zaehler), Tod \(abweichung.tod), Weiche \(abweichung.weiche) (ohne Wert \(leer.gesamt)), Simulation \(Int(dauer * 1000)) ms")
    soll(lagen.count > 0 && abweichung.zustand <= 1e-5 && abweichung.staerke <= 1e-5, "Golden: Zustand und Stärke auf 1e-5")
    soll(abweichung.plaetze <= 0.002 && abweichung.tod <= 0.002 && abweichung.zaehler <= 8, "Golden: Plätze, Sieg, Niederlage und Ausscheiden")
    soll(abweichung.weiche <= 0.003 && leer.falsch == 0, "Golden: Top 4 nach Sieg und Niederlage auf 0,003")
    let e = Verlaufsprobe.stand(bis: "3-1").eingabe()!
    let lage = (0..<8).map { PrognoseModell.zustand(e.hp[$0], e.level[$0], Rundenfolge.index(e.runde)).werte }
    let zeiten = (0..<5).map { n -> Double in
        let start = Date()
        _ = modell.spiele(Spieleingabe(lage: lage, stage: 3, runde: 1, moeglich: 0), samen: UInt64(n + 1))
        return -start.timeIntervalSinceNow * 1000
    }.sorted()
    var last = [0.0]
    getloadavg(&last, 1)
    soll(zeiten[2] < 400, "20.000 Partien ab 3-1: Median \(Int(zeiten[2])) ms, schnellste \(Int(zeiten[0])) ms, Systemlast \(Int(last[0]))")
    let ganz = (0..<5).map { _ -> Double in
        let start = Date()
        _ = modell.rechne(e)
        return -start.timeIntervalSinceNow * 1000
    }.sorted()
    soll(ganz[2] < 800, "Ganze Rechnung in einer Kampfrunde mit beiden Läufen: Median \(Int(ganz[2])) ms")
}

private enum Zeichnung {
    static let gold: (UInt8, UInt8, UInt8) = (180, 140, 60), hell: (UInt8, UInt8, UInt8) = (236, 236, 236)

    struct Flaeche {
        var roh: [UInt8] = {
            var p = [UInt8](repeating: 255, count: 1920 * 1080 * 4)
            for i in stride(from: 0, to: p.count, by: 4) { (p[i], p[i + 1], p[i + 2]) = (18, 22, 30) }
            return p
        }()

        mutating func punkt(_ x: Int, _ y: Int, _ farbe: (UInt8, UInt8, UInt8)) {
            let i = (y * 1920 + x) * 4
            (roh[i], roh[i + 1], roh[i + 2]) = farbe
        }

        mutating func kasten(_ xs: Range<Int>, _ ys: Range<Int>, _ farbe: (UInt8, UInt8, UInt8)) {
            for y in ys { for x in xs { punkt(x, y, farbe) } }
        }

        mutating func ziffer(_ vorlage: [Double], rechts: Int, mitte: Int, hoehe: Int) -> Int {
            let tief = vorlage.min()!, hoch = vorlage.max()!
            func wert(_ sx: Int, _ sy: Int) -> Double { (0..<8).contains(sx) && (0..<12).contains(sy) ? (vorlage[sy * 8 + sx] - tief) / (hoch - tief) : 0 }
            let breite = Int((Double(hoehe) * 8 / 12).rounded()), mass = 12 / Double(hoehe)
            var bild = [Double](repeating: 0, count: breite * hoehe)
            for y in 0..<hoehe {
                for x in 0..<breite {
                    let sx = (Double(x) + 0.5) * mass - 0.5, sy = (Double(y) + 0.5) * mass - 0.5
                    let x0 = Int(sx.rounded(.down)), y0 = Int(sy.rounded(.down)), ax = sx - Double(x0), ay = sy - Double(y0)
                    let v = wert(x0, y0) * (1 - ax) * (1 - ay) + wert(x0 + 1, y0) * ax * (1 - ay) + wert(x0, y0 + 1) * (1 - ax) * ay + wert(x0 + 1, y0 + 1) * ax * ay
                    bild[y * breite + x] = v > 0.34 ? min(1, (v - 0.34) * 2.4 + 0.45) : 0
                }
            }
            let belegt = (0..<breite).filter { x in (0..<hoehe).contains { bild[$0 * breite + x] > 0 } }
            let erste = belegt.first ?? 0, letzte = belegt.last ?? 0, oben = mitte - hoehe / 2, links = rechts - (letzte - erste + 1)
            for y in 0..<hoehe {
                for x in erste...letzte where bild[y * breite + x] > 0 {
                    let g = UInt8(18 + bild[y * breite + x] * 218)
                    punkt(links + x - erste, oben + y, (g, g, g))
                }
            }
            return links
        }

        mutating func zahl(_ vorlagen: [[Double]], _ n: Int, rechts: Int, mitte: Int, hoehe: Int) {
            var x = rechts
            for c in String(abs(n)).reversed() { x = ziffer(vorlagen[c.wholeNumberValue!], rechts: x, mitte: mitte, hoehe: hoehe) - (hoehe > 12 ? 2 : 1) }
            if n < 0 { kasten(x - 4..<x, mitte - 1..<mitte + 1, Zeichnung.hell) }
        }

        func bild() -> CGImage {
            CGImage(width: 1920, height: 1080, bitsPerComponent: 8, bitsPerPixel: 32, bytesPerRow: 1920 * 4, space: CGColorSpaceCreateDeviceRGB(),
                    bitmapInfo: CGBitmapInfo(rawValue: CGImageAlphaInfo.noneSkipLast.rawValue), provider: CGDataProvider(data: Data(roh) as CFData)!, decode: nil, shouldInterpolate: false, intent: .defaultIntent)!
        }
    }
}

private func pruefeZahlen(_ soll: Soll, _ modell: PrognoseModell) {
    let lage = ListenLeser.Lage(basis: 197, eigen: 3), werte = [1, 7, 10, 38, 100, -7, 56, 0], stufen = [3, 4, 5, 6, 7, 8, 9, 10]
    for (eigen, eigenerWert) in [(3, 38), (0, 100), (6, -7), (7, 1)] {
        let l = ListenLeser.Lage(basis: lage.basis, eigen: eigen)
        var f = Zeichnung.Flaeche()
        var soWerte = werte
        soWerte[eigen] = eigenerWert
        for k in 0..<8 {
            let y = l.mitte(k)
            if k == eigen {
                f.zahl(modell.ziffern, soWerte[k], rechts: 1816, mitte: y, hoehe: 15)
                f.zahl(modell.ziffern, stufen[k], rechts: 1908, mitte: y + 35, hoehe: 9)
                f.kasten(1796..<1806, y + 30..<y + 36, (40, 200, 90))
            } else {
                f.kasten(1826..<1846, y - 11..<y - 10, Zeichnung.gold)
                f.kasten(1826..<1846, y + 10..<y + 11, Zeichnung.gold)
                f.zahl(modell.ziffern, soWerte[k], rechts: 1848, mitte: y, hoehe: 9)
                f.zahl(modell.ziffern, stufen[k], rechts: 1908, mitte: y + 27, hoehe: 9)
                if k % 3 == 1 { f.kasten(1833..<1842, y + 17..<y + 22, (225, 60, 60)) }
                if k % 3 == 2 { f.kasten(1833..<1842, y + 17..<y + 22, (60, 200, 90)) }
            }
        }
        guard let px = ItemLeser.Pixel(f.bild(), breite: 1920, hoehe: 1080), let gefunden = ListenLeser.lage(px) else {
            soll(false, "Gezeichnete Liste: Lage gefunden, eigene Zeile \(eigen)")
            continue
        }
        let zeilen = ListenLeser.lies(f.bild(), px)
        let hp = zeilen.map { $0.hp }, stufe = zeilen.map { $0.level }
        let roh = (0..<8).map { ZahlenLeser.mitgeliefert?.hp(px, gefunden.mitte($0), eigen: $0 == gefunden.eigen) }
        soll(gefunden.eigen == l.eigen && abs(gefunden.basis - l.basis) <= 2 && roh == soWerte.map { Optional($0) } && hp == soWerte.map { Optional(max(0, $0)) },
             "Gezeichnete Ziffern, eigene Zeile \(eigen): HP \(roh.map { $0.map(String.init) ?? "?" }.joined(separator: " "))")
        soll(stufe == stufen.map { Optional($0) }, "Gezeichnete Ziffern, eigene Zeile \(eigen): Level \(stufe.map { $0.map(String.init) ?? "?" }.joined(separator: " "))")
        let zeichen = (0..<8).map { $0 == eigen ? Optional(true) : $0 % 3 == 1 ? false : $0 % 3 == 2 ? true : nil }
        soll(zeilen.map(\.sieg) == zeichen && zeilen.map(\.eigen) == (0..<8).map { $0 == eigen }, "Haken und Kreuz je Zeile, eigene Zeile \(eigen)")
    }
    var leer = Zeichnung.Flaeche()
    leer.kasten(1822..<1853, 300..<320, (90, 90, 90))
    soll(ItemLeser.Pixel(leer.bild(), breite: 1920, hoehe: 1080).map { ZahlenLeser.mitgeliefert?.hp($0, 310, eigen: false) == nil } == true, "Ohne Kontrast keine Zahl")
}

private func pruefeBuch(_ soll: Soll) {
    let r21 = 4, r22 = 5, r23 = 6
    var b = Lobbybuch()
    b.lies(liste([100, 100, 100, 100, 100, 100, 100, 100]), r21)
    soll(b.spieler.count == 8 && (0..<8).allSatisfy { b.hp($0)[r21] == 100 }, "Erste Lesung legt acht Spieler an")
    b.lies(liste([93, 86, 100, 90, 100, 80, 100, 94], reihe: [2, 4, 6, 7, 0, 3, 1, 5]), r22)
    soll((0..<8).map { b.hp($0)[r22] } == [93, 86, 100, 90, 100, 80, 100, 94], "Umsortierte Liste: Zuordnung über Namen")
    b.lies(liste([93, 76, 100, 90, 100, 80, 100, 94], ohneName: [1]), r23)
    soll(b.hp(1)[r23] == 76, "Ein fehlender Name: die übrige Zeile gehört zum übrigen Spieler")
    var c = b
    c.lies(liste([93, 70, 92, 90, 100, 80, 100, 94], ohneName: [1, 2]), 8)
    soll(c.hp(1)[8] == 70 && c.hp(2)[8] == 92, "Zwei fehlende Namen: eindeutiger HP-Abfall")
    var d = b
    d.lies(liste([93, 76, 100, 90, 100, 80, 100, 94], ohneName: [2, 4]), 8)
    soll(d.hp(2)[8] == nil && d.hp(4)[8] == nil, "Zwei gleiche Stände ohne Namen: nichts geraten")
    for hp in [76, 16, 76] { b.lies(liste([93, hp, 100, 90, 100, 80, 100, 94]), r23) }
    soll(b.hp(1)[r23] == 76, "Lesefehler: der häufigste Wert gilt")
    soll(Lobbybuch.modus([40: 2, 46: 2]) == 40 && Lobbybuch.modus([:]) == nil, "Gleichstand: der niedrigere Wert")
    var e = Lobbybuch()
    var erste = liste([100, 100, 100, 100, 100, 100, 100, 100])
    erste[3].name = "Xq7 Zzr"
    e.lies(erste, r21)
    e.lies(liste([100, 92, 100, 100, 100, 100, 100, 100]), r22)
    soll(e.spieler.count == 8 && e.finde("Wolke") != nil && e.finde("Xq7 Zzr") == nil, "Verlesener Name wird durch den richtigen ersetzt")
    soll(e.finde("N0rdlicht") == e.finde("Nordlicht") && e.finde("Ahorn") == nil, "Gegnersuche: ähnlicher Name, nie die eigene Zeile")
    func eigene(_ ich: Int?, _ andere: [Int?], platz: Int, davor: Int? = nil) -> Int? {
        var buch = Lobbybuch()
        if let davor { buch.lies(liste([davor, 100, 100, 100, 100, 100, 100, 100]), r21) }
        var l = zip(["Nordlicht", "Kiesel", "Wolke", "Birke", "Kupferkessel", "Funke", "Moos"], andere).map { n, h in ListenZeile(name: n, hp: h, marke: false, eigen: false) }
        l.insert(ListenZeile(name: "", hp: ich, marke: false, eigen: true), at: platz)
        buch.lies(l, r22)
        return buch.hp(0)[r22]
    }
    let volle = [Int?](repeating: 100, count: 7)
    soll(eigene(10, volle, platz: 0) == 100 && eigene(10, volle, platz: 7) == 100 && eigene(10, [100, 100, nil, 94, 88, 80, 71], platz: 3) == 100, "Eigene 100 wird als 10 gelesen und zählt als 100")
    soll(eigene(10, [93, 80, 71, 60, 44, 20, 6], platz: 6) == 10 && eigene(10, [100, 60, 44, 30, 20, 12, 11], platz: 7) == 10, "Echte 10 eigene HP bleiben 10")
    soll(eigene(10, [8, 4, 0, 0, 0, 0, 0], platz: 0) == 10 && eigene(10, [100, 0, 0, 0, 0, 0, 0], platz: 1, davor: 25) == 10, "Echte 10 am Ende der Partie bleiben 10")
    var voll = b
    var fremd = liste([93, 76, 100, 90, 100, 80, 100, 94])
    fremd.append(z("Zehnter", 50))
    voll.lies(fremd, 8)
    soll(voll.spieler.count == 8, "Höchstens sieben Gegner")
    b.lies(liste([93, 0, 100, 90, 100, 80, 100, 94], marken: [1, 3]), 8)
    soll(b.hp(1)[8] == 0 && b.markiert == [1, 3], "Ausgeschiedene und markierte Spieler")

    let s = PrognoseStand()
    s.lies(liste([93, 76, 85, 85, 80, 82, 82, 85]), Runde(stage: 4, round: 2))
    Verlaufsprobe.rechne(s)
    soll(s.ergebnis?.top4 != nil && s.ergebnis?.gegner.isEmpty == true && s.ergebnis?.chance == nil, "Einstieg mitten in der Partie: Partiechancen sofort, Kampfchancen erst nach zwei Kämpfen")
    s.lies(liste([83, 76, 73, 85, 68, 82, 70, 85]), Runde(stage: 4, round: 3))
    Verlaufsprobe.rechne(s)
    s.lies(liste([83, 62, 73, 71, 68, 69, 70, 72]), Runde(stage: 4, round: 5))
    Verlaufsprobe.rechne(s)
    soll(s.ergebnis?.gegner.count == 7 && s.ergebnis?.zufall == true && s.verlauf.map(\.runde) == ["4-2", "4-3", "4-5"], "Nach zwei Kämpfen: alle lebenden Gegner")
    s.lies(liste([83, 0, 73, 71, 68, 69, 70, 72]), Runde(stage: 4, round: 6))
    Verlaufsprobe.rechne(s)
    soll(s.ergebnis?.gegner.count == 6 && s.ergebnis?.lobby.first { $0.name == "Nordlicht" }.map { !$0.lebt && $0.top4 == nil } == true, "Ausgeschieden: nicht mehr unter den Gegnern")
    s.lies(liste([100, 100, 100, 100, 100, 100, 100, 100]), Runde(stage: 1, round: 2))
    soll(s.verlauf.isEmpty && s.ergebnis == nil && s.buch.hp(1).count == 1 && s.runde == Runde(stage: 1, round: 2), "Kleinere Runde: neue Partie, leeres Buch")

    let k = PrognoseStand(), r33 = Runde(stage: 3, round: 3), i = Rundenfolge.index(r33)
    k.kampf(r33, zeichen: nil)
    k.lies(liste([86, 52, 74, 60, 68, 57, 71, 60]), r33)
    soll(k.buch.hp(1)[i] == 52, "Kampfreste vor der ersten Lesung sperren die Runde nicht")
    k.kampf(r33, zeichen: nil)
    k.lies(liste([86, 40, 74, 60, 68, 57, 71, 60]), r33)
    k.lies(liste([86, 40, 74, 60, 68, 57, 71, 60]), r33)
    soll(k.buch.hp(1)[i] == 52, "Lesungen nach dem Kampf derselben Runde zählen nicht")
    k.lies(liste([86, 40, 74, 60, 68, 57, 71, 60]), Runde(stage: 3, round: 5))
    soll(k.buch.hp(1)[Rundenfolge.index(Runde(stage: 3, round: 5))] == 40, "Nächste Runde liest wieder")
}

private func pruefeSchwellen(_ soll: Soll) {
    func bei(_ r: String) -> Prognose? { Verlaufsprobe.stand(bis: r).ergebnis }
    soll(bei("2-2")?.gegner.isEmpty == true && bei("2-2")?.top4 == nil, "Ein Kampf: noch keine Chancen")
    let zwei = bei("2-3")
    soll(zwei?.gegner.map(\.name).sorted() == ["Kiesel", "Kupferkessel"] && zwei?.top4 == nil && zwei?.zufall == false && zwei?.hpVerlust != nil, "Ab zwei Kämpfen Kampfchancen gegen die markierten, in Stage 2 keine Partiechancen")
    soll(zwei.map { $0.gegner[0].chance <= $0.gegner[1].chance && $0.gegner.allSatisfy { (0.03...0.97).contains($0.chance) } } == true, "Schwerster Gegner zuerst, Chancen begrenzt")
    let drei = bei("3-1")
    soll(drei?.top4 != nil && drei?.sieg != nil && drei?.platz != nil && drei?.tod != nil && drei.map { (1.0...8.0).contains($0.platz!) && $0.sieg! <= $0.top4! } == true, "Ab 3-1 Partiechancen")
    soll(drei?.beiSieg.map { a in drei?.beiNiederlage.map { a > $0 } == true } == true, "Top 4 bei Sieg höher als bei Niederlage")
    if let m = PrognoseModell.mitgeliefert, let e = Verlaufsprobe.stand(bis: "3-1").eingabe() {
        let r = m.rechne(e)
        let w = r.fest.flatMap { PrognoseModell.weiche(r.prognose.top4 ?? 0, $0) }
        soll(w?.sieg == r.prognose.beiSieg && w?.niederlage == r.prognose.beiNiederlage && r.fest != r.ausgang, "Sieg und Niederlage kommen aus dem zweiten Lauf ohne Zufall")
        var spaeter = e
        spaeter.runde = Runde(stage: 3, round: 4)
        let ohne = m.rechne(spaeter)
        soll(ohne.ausgang != nil && ohne.fest == nil, "3-4: kein zweiter Lauf")
    } else {
        soll(false, "Zweiter Lauf")
    }
    soll(drei?.lobby.count == 8 && abs((drei?.lobby.compactMap(\.top4).reduce(0, +) ?? 0) - 4) < 0.01 && abs((drei?.lobby.compactMap(\.sieg).reduce(0, +) ?? 0) - 1) < 0.01, "Lobbytafel: vier Plätze in den Top 4, ein Sieger")
    for r in ["3-4", "3-7"] {
        let s = Verlaufsprobe.stand(bis: "3-3")
        s.lies(liste([86, 52, 74, 60, 68, 57, 71, 60], marken: [2]), Runde.lesen(r)!)
        s.kampf(Runde.lesen(r)!, zeichen: nil)
        Verlaufsprobe.rechne(s)
        let p = s.ergebnis
        soll(p?.runde.text == r && p?.gegner.isEmpty == true && p?.kampf == nil && p?.beiSieg == nil && p?.chance == nil && p?.top4 != nil, "\(r): nur Partiechancen")
    }
    let luecke = PrognoseStand()
    for (r, hp) in [("2-5", [93, 86, 93, 85, 90, 82, 92, 85]), ("2-6", [93, 76, 85, 85, 80, 82, 82, 85]), ("3-1", [86, 76, 85, 74, 80, 70, 82, 73])] {
        var l = liste(hp)
        l[7].hp = nil
        luecke.lies(l, Runde.lesen(r)!)
        Verlaufsprobe.rechne(luecke)
    }
    soll(luecke.ergebnis?.top4 == nil && luecke.ergebnis?.gegner.isEmpty == false, "Ein lebender Spieler ohne HP: keine Partiechancen")
    let tot = Verlaufsprobe.stand(bis: "4-5")
    tot.lies(liste([0, 0, 33, 14, 25, 9, 27, 45]), Runde(stage: 4, round: 6))
    Verlaufsprobe.rechne(tot)
    soll(tot.ergebnis?.top4 == nil && tot.ergebnis?.gegner.isEmpty == true && tot.verlauf.first { $0.runde == "4-5" }?.gewonnen == false, "Selbst ausgeschieden: keine Chancen mehr, letzter Kampf verloren")
    let verlauf = Verlaufsprobe.stand(bis: "4-5").verlauf
    soll(verlauf.first { $0.runde == "2-5" }?.gewonnen == true && verlauf.first { $0.runde == "3-5" }?.gewonnen == false && verlauf.first { $0.runde == "3-6" }?.gewonnen == true && verlauf.first { $0.runde == "4-5" }?.gewonnen == nil,
         "Ergebnis je Kampf aus dem eigenen HP-Verlauf")
    let haken = Verlaufsprobe.stand(bis: "4-5")
    haken.kampf(Runde(stage: 4, round: 5), zeichen: true)
    soll(haken.verlauf.first { $0.runde == "4-5" }?.gewonnen == true, "Ohne nächste Planung zählt der Haken der eigenen Zeile")
}

private final class ChancenLeser: GegnerLeserArt, @unchecked Sendable {
    private let sperre = NSLock()
    private var szene = (blick: GegnerBlick(phase: .unklar, roteBalken: 0), bild: GegnerBild(phase: .unklar))
    private var zaehler = (blicke: 0, listen: 0)
    private var gelesen: [(eigene: Bool, gegner: Bool)] = []

    var listen: Int { sperre.withLock { zaehler.listen } }
    var lesungen: [(eigene: Bool, gegner: Bool)] { sperre.withLock { gelesen } }

    func planung(_ zeilen: [ListenZeile], eigene: [LeserFigur] = []) {
        sperre.withLock { szene = (GegnerBlick(phase: .planung, roteBalken: 0), GegnerBild(phase: .planung, eigene: eigene, liste: zeilen)) }
    }

    func kampf(_ zeilen: [ListenZeile], name: String?, eigene: [LeserFigur], gegner: [LeserFigur], sieg: Bool? = nil, versatz: Int = 0) {
        let rote = (0..<5).map { BildPunkt(x: 400 + $0 * 120 + versatz, y: 200) }
        sperre.withLock { szene = (GegnerBlick(phase: .kampf, roteBalken: 5, start: true, rote: rote, sieg: sieg), GegnerBild(phase: .kampf, eigene: eigene, gegner: gegner, liste: zeilen, gegnername: name)) }
    }

    func blick(_ bild: CGImage, inhalt: CGRect) -> GegnerBlick {
        sperre.withLock {
            zaehler.blicke += 1
            return szene.blick
        }
    }

    func lies(_ bild: CGImage, inhalt: CGRect, eigene: Bool, gegner: Bool) -> GegnerBild? {
        sperre.withLock {
            gelesen.append((eigene, gegner))
            var b = szene.bild
            if !eigene { b.eigene = [] }
            if !gegner { (b.gegner, b.liste, b.gegnername) = ([], [], nil) }
            return b
        }
    }

    func name(_ bild: CGImage, inhalt: CGRect, liste: [ListenZeile]) -> String? { sperre.withLock { szene.bild.gegnername } }

    func liste(_ bild: CGImage, inhalt: CGRect) -> [ListenZeile] {
        sperre.withLock {
            zaehler.listen += 1
            return szene.bild.liste
        }
    }
}

private func figuren(_ anzahl: Int, _ sterne: Int) -> [LeserFigur] {
    (0..<anzahl).map { LeserFigur(unit: ["ahri", "gragas", "ekko", "jax", "braum", "kennen", "graves", "lulu"][$0 % 8], sterne: sterne, row: $0 / 7, col: $0 % 7) }
}

@MainActor private final class Buehne {
    let dienst: StellungDienst
    let leser = ChancenLeser()
    var runde = Runde(stage: 2, round: 1)
    private(set) var aufnahmen = 0
    var zeit = Date(timeIntervalSinceReferenceDate: 1000)

    init(merken: Bool, chancen: Bool, dienst: StellungDienst? = nil) {
        self.dienst = dienst ?? StellungDienst()
        let dienst = self.dienst
        dienst.vonSelbst = false
        dienst.an = false
        dienst.merken = merken
        dienst.chancen = chancen
        dienst.leser = leser
        let bild = CGContext(data: nil, width: 4, height: 4, bitsPerComponent: 8, bytesPerRow: 16, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.noneSkipLast.rawValue)!.makeImage()!
        dienst.aufnahme = { [unowned self] in
            aufnahmen += 1
            return (bild, CGRect(x: 0, y: 0, width: 1, height: 1))
        }
        dienst.spiel = { [unowned self] in StellungSpiel(runde: runde) }
        dienst.partie(true)
    }

    func neue(_ r: String) {
        runde = Runde.lesen(r)!
        dienst.runde(runde)
    }

    func weiter(_ mal: Int = 1, abstand: Double = 3) {
        for _ in 0..<mal {
            zeit = zeit.addingTimeInterval(abstand)
            schritt(dienst, zeit)
        }
    }

    func kampfstart(_ zeilen: [ListenZeile], name: String?, eigene: [LeserFigur], gegner: [LeserFigur]) {
        leser.kampf(zeilen, name: name, eigene: eigene, gegner: gegner)
        weiter(3, abstand: 0.2)
        leser.kampf(zeilen, name: name, eigene: eigene, gegner: gegner, versatz: 40)
        weiter(2, abstand: 0.2)
    }
}

@MainActor private func pruefeDienst(_ soll: Soll) {
    let runden = [("2-1", [100, 100, 100, 100, 100, 100, 100, 100]), ("2-2", [100, 92, 100, 93, 100, 91, 100, 94]), ("2-3", [100, 86, 93, 93, 90, 91, 92, 94])]

    let aus = Buehne(merken: false, chancen: false)
    aus.leser.planung(liste(runden[0].1))
    aus.weiter(3)
    soll(aus.aufnahmen == 0 && aus.leser.listen == 0 && aus.leser.lesungen.isEmpty && aus.dienst.chance == nil, "Alles aus: keine Aufnahme, nichts gelesen")

    let karte = Buehne(merken: true, chancen: false)
    for (r, hp) in runden {
        karte.neue(r)
        karte.leser.planung(liste(hp, marken: [1]))
        karte.weiter(2)
        karte.kampfstart(liste(hp, marken: [1]), name: "Nordlicht", eigene: figuren(5, 2), gegner: figuren(4, 1))
    }
    soll(karte.leser.listen == 0 && !karte.leser.lesungen.contains { $0.eigene } && karte.dienst.chance == nil && karte.dienst.prognose.buch.spieler.isEmpty && karte.dienst.prognose.verlauf.isEmpty,
         "Gewinnchancen aus: nichts davon liest, rechnet oder zeigt")

    let nur = Buehne(merken: false, chancen: true)
    var gemeldet: [PrognosePunkt] = []
    nur.dienst.beiPrognose = { gemeldet = $0 }
    var jeRunde: [Int] = []
    for (r, hp) in runden {
        nur.neue(r)
        nur.leser.planung(liste(hp, marken: [1]))
        let vorher = nur.leser.listen
        nur.weiter(8)
        jeRunde.append(nur.leser.listen - vorher)
    }
    soll(jeRunde == [3, 3, 3] && nur.leser.lesungen.isEmpty, "Nur Gewinnchancen: drei Listenlesungen je Planung, keine Bretter")
    soll(nur.dienst.chance?.gegner.map(\.name) == ["Nordlicht"] && nur.dienst.chance?.kampf == nil, "Nur Gewinnchancen: Chance gegen den markierten Gegner")
    nur.leser.kampf(liste(runden[2].1, marken: [1]), name: nil, eigene: [], gegner: [], sieg: true)
    nur.weiter(3, abstand: 0.5)
    let lobby = nur.dienst.chance?.kampf
    soll(lobby?.name == "Nordlicht" && lobby?.chance == nur.dienst.chance?.gegner.first?.chance && nur.leser.lesungen.isEmpty, "Im Kampf: ein markierter Spieler gilt als Gegner")
    soll(gemeldet.last.map { $0.runde == "2-3" && $0.gewonnen == true && $0.chance == lobby?.chance } == true, "Haken der eigenen Zeile und Chance werden gemeldet")
    let stand = nur.dienst.prognose.buch.hp(1)
    nur.leser.planung(liste([100, 40, 93, 93, 90, 91, 92, 94], marken: [1]))
    nur.weiter(3)
    soll(nur.dienst.prognose.buch.hp(1) == stand, "Nach dem Kampf derselben Runde zählt keine Lesung mehr")
    nur.neue("2-5")
    soll(nur.dienst.chance?.kampf == nil && nur.dienst.chance?.gegner.isEmpty == true, "Neue Runde: Kampfzeile weg")
    nur.dienst.neuePartie()
    soll(nur.dienst.chance == nil && nur.dienst.prognose.buch.spieler.isEmpty, "Neue Partie: leeres Buch")

    let beide = Buehne(merken: true, chancen: true)
    for (r, hp) in runden {
        beide.neue(r)
        beide.leser.planung(liste(hp, marken: [1, 3]))
        beide.weiter(2)
    }
    soll(beide.leser.listen == 0 && beide.dienst.chance?.gegner.count == 2, "Mit Gegnerbrettern: keine zusätzliche Listenlesung")
    beide.kampfstart(liste(runden[2].1, marken: [1, 3]), name: "Nordlicht", eigene: figuren(6, 2), gegner: figuren(4, 1))
    let live = beide.dienst.chance?.kampf
    let ohne = beide.dienst.chance?.gegner.first { $0.name == "Nordlicht" }
    soll(beide.leser.lesungen.contains { $0.eigene && $0.gegner }, "Auswertung liest die eigenen Figuren mit")
    soll(live?.name == "Nordlicht" && live != nil && ohne != nil && live!.chance > ohne!.chance, "Live-Chance aus beiden Brettern: \(PrognoseTexte.prozent(live?.chance ?? 0, .de)) statt \(PrognoseTexte.prozent(ohne?.chance ?? 0, .de))")
    if let m = PrognoseModell.mitgeliefert, let e = beide.dienst.prognose.eingabe(), let j = e.gegner {
        let n = Rundenfolge.index(e.runde)
        let za = m.staerke(PrognoseModell.zustand(e.hp[0], e.level[0], n).werte, stage: 2), zb = m.staerke(PrognoseModell.zustand(e.hp[j], e.level[j], n).werte, stage: 2)
        let logit = m.brett.lobby * (za - zb) + m.brett.anzahl * 2 + m.brett.sterne * 1
        soll(abs((live?.chance ?? 0) - PrognoseModell.begrenzt(1 / (1 + exp(-logit)))) < 1e-9, "Live-Chance nach Formel")
    } else {
        soll(false, "Live-Chance nach Formel")
    }
    beide.leser.planung(liste(runden[2].1))
    beide.leser.kampf(liste(runden[2].1), name: nil, eigene: [], gegner: [])
    beide.weiter(3)
    soll(beide.dienst.chance?.kampf == live, "Die Kampfzeile bleibt im Kampf stehen")
    beide.dienst.live = false
    soll(beide.dienst.chance == nil, "Live-Coach aus: keine Anzeige")
    beide.dienst.live = true
    soll(beide.dienst.chance?.kampf == live, "Live-Coach an: wieder da")
    beide.dienst.chancen = false
    soll(beide.dienst.chance == nil && beide.dienst.prognose.buch.spieler.isEmpty, "Schalter aus: sofort weg")
}

private func pruefeSpeicher(_ soll: Soll, _ ordner: String) {
    let platz = URL(filePath: ordner).standardizedFileURL.appending(path: "speicher")
    try? FileManager.default.removeItem(at: platz)
    try? FileManager.default.createDirectory(at: platz, withIntermediateDirectories: true)
    let alt = #"[{"id":"alt","beginn":700000000,"ende":700000900,"patch":"19.2","stage":4,"round":2,"comps":[],"platzVonHand":false,"aufnahmen":[]}]"#
    try? alt.write(to: platz.appending(path: "partien.json"), atomically: true, encoding: .utf8)
    MainActor.assumeIsolated {
        let s = PartienSpeicher(ordner: platz)
        soll(s.partien.map(\.id) == ["alt"] && s.partien[0].prognose == nil, "Alte partien.json ohne Prognose lädt")
        let punkte = Verlaufsprobe.stand(bis: "3-3").verlauf
        s.merkePrognose(punkte)
        soll(s.partien[0].prognose == nil, "Ohne laufende Partie wird nichts gemerkt")
        let comp = Daten.plan.comps[0]
        s.neueRunde(Runde(stage: 3, round: 3), comp: comp, patch: "19.2", level: 6, hp: 86, jetzt: Date(timeIntervalSinceReferenceDate: 800_000_000))
        s.merkePrognose(punkte)
        s.merkePrognose([PrognosePunkt(runde: "3-3", gewonnen: false)])
        let neu = PartienSpeicher(ordner: platz)
        let gemerkt = neu.partien.first { $0.id != "alt" }?.prognose
        soll(gemerkt?.map(\.runde) == punkte.map(\.runde) && gemerkt?.last?.top4 == punkte.last?.top4 && gemerkt?.last?.gewonnen == false, "Prognose je Runde gespeichert und ergänzt")
        let text = (try? String(contentsOf: platz.appending(path: "partien.json"), encoding: .utf8)) ?? ""
        soll(!(erfunden + ["Ahorn"]).contains { text.contains($0) }, "Keine Gegnernamen in partien.json")
    }
    try? FileManager.default.removeItem(at: platz)
}

private func pruefeTexte(_ soll: Soll) {
    soll(PrognoseTexte.prozent(0.72, .de) == "72 %" && PrognoseTexte.prozent(0.72, .en) == "72%", "Prozent: Deutsch mit Leerzeichen")
    soll(PrognoseTexte.prozent(0.004, .de) == "<1 %" && PrognoseTexte.prozent(0.996, .en) == ">99%" && PrognoseTexte.prozent(0, .en) == "<1%" && PrognoseTexte.prozent(1, .de) == ">99 %", "Laufende Partie nie 0 oder 100")
    soll(PrognoseTexte.prozent(1, .de, laeuft: false) == "100 %" && PrognoseTexte.prozent(0, .en, laeuft: false) == "0%", "Nach der Partie auch 0 und 100")
    soll(PrognoseTexte.kampf(PrognoseGegner(name: "Nordlicht", chance: 0.72), .de) == "Kampf gegen Nordlicht: 72 %" && PrognoseTexte.kampf(PrognoseGegner(name: "Nordlicht", chance: 0.72), .en) == "Fight against Nordlicht: 72%", "Kampfzeile")
    soll(PrognoseTexte.platz1(0.14, .de) == "Platz 1: 14 %" && PrognoseTexte.platz1(0.14, .en) == "1st: 14%" && PrognoseTexte.raus(0.34, .de) == "34 % Gefahr, jetzt auszuscheiden" && PrognoseTexte.raus(0.34, .en) == "34% risk of going out now", "Platz 1 und Ausscheiden")
    soll(PrognoseTexte.nachSieg(0.69, .de) == "Nach Sieg: 69 % Top 4" && PrognoseTexte.nachSieg(0.69, .en) == "After a win: 69% top 4", "Nach Sieg")
    soll(PrognoseTexte.nachNiederlage(0.32, 9, .de) == "Nach Niederlage: 32 % Top 4, etwa 9 HP weniger" && PrognoseTexte.nachNiederlage(0.32, 9, .en) == "After a loss: 32% top 4, about 9 HP less"
         && PrognoseTexte.nachNiederlage(0.32, nil, .de) == "Nach Niederlage: 32 % Top 4", "Nach Niederlage, mit und ohne HP")
    soll(PrognoseTexte.verlust(9, .de) == "Niederlage kostet etwa 9 HP" && PrognoseTexte.verlust(9, .en) == "A loss costs about 9 HP", "Nur HP-Verlust")
    soll(PrognoseTexte.treffer(14, 20, .de) == "Trefferquote in deinen Partien: 14 von 20 Kämpfen" && PrognoseTexte.treffer(14, 20, .en) == "Called right in your matches: 14 of 20 fights", "Trefferquote")
    let w = Wendepunkt(runde: "4-2", gewonnen: false, von: 0.61, nach: 0.44)
    soll(PrognoseTexte.wendepunkt(w, .de) == "4-2: Niederlage, Top 4 von 61 % auf 44 %" && PrognoseTexte.wendepunkt(w, .en) == "4-2: loss, top 4 from 61% to 44%", "Wendepunkt")
    soll(PrognoseTexte.hinweis(158, .de) == "Gelernt aus 158 Partien sehr starker Spieler. In deiner Lobby kann es abweichen." && PrognoseTexte.hinweis(158, .en) == "Learned from 158 games of very strong players. Your lobby may differ.", "Hinweis am Schalter")
    let l = [("3-1", 0.50, true), ("3-2", 0.57, false), ("3-3", 0.37, true), ("3-5", 0.70, true), ("3-6", 0.75, false), ("4-1", 0.55, true), ("4-2", 0.85, false), ("4-3", 0.60, true)].map { PrognosePunkt(runde: $0.0, top4: $0.1, gewonnen: $0.2) }
    soll(PrognoseAuswertung.wendepunkte(l).map(\.runde) == ["3-3", "4-1", "4-2"], "Die drei größten Wendepunkte in Rundenfolge")
    soll(PrognoseAuswertung.wendepunkte([PrognosePunkt(runde: "3-1", top4: 0.5), PrognosePunkt(runde: "3-2", top4: 0.57)]).isEmpty, "Unter 8 Punkten kein Wendepunkt")
    let t = PrognoseAuswertung.treffer([[PrognosePunkt(runde: "3-1", chance: 0.7, gewonnen: true), PrognosePunkt(runde: "3-2", chance: 0.3, gewonnen: false), PrognosePunkt(runde: "3-3", chance: 0.7, gewonnen: false)],
                                        [PrognosePunkt(runde: "3-5", chance: 0.5, gewonnen: true), PrognosePunkt(runde: "3-6", chance: 0.6), PrognosePunkt(runde: "4-1", gewonnen: true)]])
    soll(t.richtig == 2 && t.gesamt == 3, "Trefferquote zählt nur Kämpfe mit Ansage und Ergebnis")
    soll((0..<60).allSatisfy { Rundenfolge.index(Rundenfolge.runde($0)) == $0 }, "Rundenfolge hin und zurück")
}

@MainActor private func pruefeZustand(_ soll: Soll, _ ordner: String) {
    let suite = URL(filePath: ordner).standardizedFileURL.appending(path: "pruefung-prognose").path
    let d = UserDefaults(suiteName: suite)!
    d.removePersistentDomain(forName: suite)
    defer { d.removePersistentDomain(forName: suite) }
    let z = Zustand(d: d, schluesselbund: nil)
    defer { try? FileManager.default.removeItem(at: z.partien.ordner) }
    soll(z.chancenAn && z.stellung.chancen && z.prognose == nil, "Gewinnchancen ab Werk an")
    z.seite = .chancen
    z.chancenAn = false
    soll(!z.stellung.chancen && z.seite == .comps && d.object(forKey: "chancen") as? Bool == false && !Zustand(d: d, schluesselbund: nil).chancenAn, "Schalter aus bleibt gespeichert, Reiter weg")
}

@MainActor private func fensterbild(_ z: Zustand, _ pfad: String, _ groesse: NSSize = Hauptfenster.groesse) {
    let h = NSHostingView(rootView: Hauptfenster(z: z))
    h.frame = NSRect(origin: .zero, size: groesse)
    let w = NSWindow(contentRect: h.frame, styleMask: [.borderless], backing: .buffered, defer: false)
    w.isReleasedWhenClosed = false
    w.contentView = h
    h.layoutSubtreeIfNeeded()
    RunLoop.main.run(until: Date().addingTimeInterval(0.3))
    let rep = h.bitmapImageRepForCachingDisplay(in: h.bounds)!
    h.cacheDisplay(in: h.bounds, to: rep)
    try? rep.representation(using: .png, properties: [:])?.write(to: URL(filePath: pfad))
}

@MainActor private func ansicht<V: View>(_ v: V, _ groesse: CGSize, _ pfad: String) {
    let h = NSHostingView(rootView: v)
    h.frame = NSRect(origin: .zero, size: groesse)
    let w = NSWindow(contentRect: h.frame, styleMask: [.borderless], backing: .buffered, defer: false)
    w.isReleasedWhenClosed = false
    w.contentView = h
    h.layoutSubtreeIfNeeded()
    RunLoop.main.run(until: Date().addingTimeInterval(0.3))
    let rep = h.bitmapImageRepForCachingDisplay(in: h.bounds)!
    h.cacheDisplay(in: h.bounds, to: rep)
    try? rep.representation(using: .png, properties: [:])?.write(to: URL(filePath: pfad))
}

@MainActor private func bilder(_ ordner: String) {
    let comp = Daten.plan.comps[0]
    let planung = Verlaufsprobe.stand(bis: "4-2").ergebnis!
    let ohneMarke = Verlaufsprobe.stand(bis: "4-2", marken: []).ergebnis!
    let frueh = Verlaufsprobe.stand(bis: "2-3").ergebnis!
    let knapp = PrognoseStand()
    for (r, hp) in Verlaufsprobe.runden where r <= Runde(stage: 4, round: 2) {
        var mein = hp
        if r >= Runde(stage: 3, round: 2) { mein[0] = max(5, hp[0] - 58) }
        knapp.lies(liste(mein, marken: [2, 4, 6], level: 7), r)
        Verlaufsprobe.rechne(knapp)
    }
    let live = Verlaufsprobe.stand(bis: "4-2")
    live.merke(Paarung(runde: Runde(stage: 4, round: 2), name: "Kupferkessel", eigen: (0..<7).map { StellungUnit(unit: "jax", sterne: 2, items: [], row: 0, col: $0) }, gegner: (0..<7).map { StellungUnit(unit: "jax", sterne: 1, items: [], row: 0, col: $0) }))
    live.kampf(Runde(stage: 4, round: 2), zeichen: nil)
    Verlaufsprobe.rechne(live)
    let grund = Color(red: 0.25, green: 0.36, blue: 0.38)
    func karte(_ p: Prognose, _ s: Sprache, _ breite: CGFloat, schmal: Bool = false, deckkraft: Double = 0.95, f: CGFloat = 1.1) -> some View {
        LiveFeedbackZeile(comp: comp.fuer(s), rat: nil, shopTreffer: [], ocrStand: HudStand(level: 7, gold: 32, shopNamen: []), laedt: false, fehler: nil, modell: .sonnet, autoBeiRunde: true, schmal: schmal, sprache: s, fontSkala: f, verfuegbareBreite: breite, prognose: p)
            .frame(width: breite).environment(\.overlayStil, OverlayStil(deckkraft: deckkraft))
    }
    for s in Sprache.allCases {
        speichere(HStack(alignment: .top, spacing: 16) {
            karte(planung, s, 427)
            karte(live.ergebnis!, s, 427)
            karte(knapp.ergebnis!, s, 427)
        }.padding(16).background(grund), ordner + "/prognose-karte-\(s.rawValue).png", skala: 2)
        speichere(HStack(alignment: .top, spacing: 16) {
            karte(ohneMarke, s, 340, f: 1)
            karte(frueh, s, 427, deckkraft: 0.45)
            karte(Verlaufsprobe.stand(bis: "2-1").ergebnis ?? Prognose(runde: Runde(stage: 2, round: 1)), s, 340, f: 1)
        }.padding(16).background(grund), ordner + "/prognose-karte-rand-\(s.rawValue).png", skala: 2)
        speichere(VStack(spacing: 10) {
            karte(planung, s, 650, schmal: true)
            karte(live.ergebnis!, s, 650, schmal: true)
            karte(ohneMarke, s, 480, schmal: true)
        }.padding(16).background(grund), ordner + "/prognose-leiste-\(s.rawValue).png", skala: 2)
    }

    let suite = URL(filePath: ordner).standardizedFileURL.appending(path: "pruefung-prognose-bild").path
    let d = UserDefaults(suiteName: suite)!
    d.removePersistentDomain(forName: suite)
    defer { d.removePersistentDomain(forName: suite) }
    let z = Zustand(d: d, schluesselbund: nil)
    defer { try? FileManager.default.removeItem(at: z.partien.ordner) }
    for s in Sprache.allCases {
        z.sprache = s
        z.seite = .einstellungen
        fensterbild(z, ordner + "/prognose-schalter-\(s.rawValue).png")
    }
    z.coachStil = .engine
    z.sprache = .de
    fensterbild(z, ordner + "/prognose-schalter-engine.png")
    z.coachStil = .normal
    z.seite = .chancen
    fensterbild(z, ordner + "/prognose-reiter-leer.png")
    let punkte = Verlaufsprobe.stand(bis: "4-5").verlauf
    let start = Date(timeIntervalSinceReferenceDate: 800_000_000)
    for i in 0..<2 {
        z.partien.neueRunde(Runde(stage: 4, round: 5), comp: comp, patch: "19.2", level: 7, hp: 55, jetzt: start.addingTimeInterval(Double(i) * 7200))
        z.partien.merkePrognose(punkte)
        if i == 0 { z.partien.setzePlatz(3, fuer: z.partien.aktive!.id) }
    }
    z.partien.beenden()
    for s in Sprache.allCases {
        z.sprache = s
        z.seite = .chancen
        fensterbild(z, ordner + "/prognose-reiter-\(s.rawValue).png")
        z.seite = .partien
        fensterbild(z, ordner + "/prognose-verlauf-\(s.rawValue).png")
        ansicht(PartieAnsicht(z: z, speicher: z.partien, analysen: z.analysen, partie: z.partien.partien[0]), CGSize(width: 1080, height: 760), ordner + "/prognose-detail-\(s.rawValue).png")
    }
    z.seite = .chancen
    let buehne = Buehne(merken: false, chancen: true)
    for (r, hp) in Verlaufsprobe.runden where r <= Runde(stage: 4, round: 2) {
        buehne.neue(r.text)
        buehne.leser.planung(liste(hp, marken: [2, 6], level: r.stage + 3))
        buehne.weiter(2)
    }
    for s in Sprache.allCases {
        let spieler = buehne.dienst.chance?.lobby ?? []
        let verlauf = buehne.dienst.chance?.verlauf ?? []
        ansicht(VStack(alignment: .leading, spacing: 18) {
            Text(PrognoseTexte.reiter(s)).font(.system(size: 26, weight: .bold))
            PrognoseKurve(punkte: verlauf, sprache: s).frame(height: 230)
            LobbyTafel(spieler: spieler, sprache: s)
            Text(PrognoseTexte.treffer(14, 20, s)).font(.system(size: 14, weight: .semibold))
        }.padding(24).frame(width: 1060, height: 700, alignment: .topLeading).foregroundStyle(tinte).background(Color.white).environment(\.colorScheme, .light),
                CGSize(width: 1060, height: 700), ordner + "/prognose-lobby-\(s.rawValue).png")
    }
    let laufend = Buehne(merken: false, chancen: true, dienst: z.stellung)
    for (r, hp) in Verlaufsprobe.runden where r <= Runde(stage: 3, round: 2) {
        laufend.neue(r.text)
        laufend.leser.planung(liste(hp, marken: [2, 6], level: r.stage + 3))
        laufend.weiter(2)
    }
    for (gegner, unit) in zip(["Kupferkessel", "Kiesel"], Daten.alleUnits) {
        z.gesichtet(Sichtung(gegner: gegner, runde: Runde(stage: 3, round: 2), units: [GeseheneUnit(unit: unit.name, gegner: true, sterne: 2, sicher: 1)]))
    }
    for s in Sprache.allCases {
        z.sprache = s
        z.seite = .chancen
        fensterbild(z, ordner + "/fenster-chancen-live-\(s.rawValue).png")
        fensterbild(z, ordner + "/fenster-chancen-live-\(s.rawValue)-klein.png", Hauptfenster.mindest)
    }
}

@MainActor func pruefePrognose(_ soll: (Bool, String) -> Void, _ ordner: String) {
    guard let modell = PrognoseModell.mitgeliefert else {
        soll(false, "prognose.json geladen")
        return
    }
    soll(modell.partien == 158 && modell.brett.lobby > 0, "prognose.json geladen")
    pruefeGolden(soll, modell)
    pruefeZahlen(soll, modell)
    pruefeBuch(soll)
    pruefeSchwellen(soll)
    pruefeTexte(soll)
    pruefeDienst(soll)
    pruefeSpeicher(soll, ordner)
    pruefeZustand(soll, ordner)
    bilder(ordner)
}

@MainActor func prognosePruefen(_ ordner: String) {
    setvbuf(stdout, nil, _IOLBF, 0)
    var fehler = 0
    pruefePrognose({ ok, name in
        if !ok { fehler += 1 }
        print(ok ? "ok    " : "FEHLER", name)
    }, ordner)
    print(fehler == 0 ? "ALLES OK" : "\(fehler) FEHLER")
    exit(fehler == 0 ? 0 : 1)
}

private struct Leserprobe: Decodable {
    let bild: String
    let basis, eigen: Int?
    let hp, level: [Int?]?
    let marke: [String]?
}

func prognoseLeser(_ pfad: String) -> Never {
    setvbuf(stdout, nil, _IOLBF, 0)
    guard let text = try? String(contentsOfFile: pfad, encoding: .utf8), let leser = ZahlenLeser.mitgeliefert else {
        print("FEHLER: Proben oder Vorlagen fehlen")
        exit(1)
    }
    var bilder = 0, lagen = 0, hp = (0, 0), level = (0, 0), marke = (0, 0), zahlen = (0, 0), zeit = 0.0, abweichend: [String] = []
    for zeile in text.split(separator: "\n") {
        guard let p = try? JSONDecoder().decode(Leserprobe.self, from: Data(zeile.utf8)), let bild = ladeBild(p.bild),
              let px = ItemLeser.Pixel(bild, breite: 1920, hoehe: 1080) else { continue }
        bilder += 1
        let lage = ListenLeser.lage(px)
        if lage?.basis == p.basis && lage?.eigen == p.eigen { lagen += 1 } else { abweichend.append("\(p.bild): Lage \(lage.map { "\($0.basis) \($0.eigen)" } ?? "keine") statt \(p.basis.map(String.init) ?? "keine") \(p.eigen.map(String.init) ?? "")") }
        guard let soll = p.hp, let stufen = p.level, let zeichen = p.marke else { continue }
        let start = Date()
        let ist = (0..<8).map { k -> (Int?, Int?, String) in
            guard let l = lage else { return (nil, nil, "") }
            let y = l.mitte(k), e = k == l.eigen
            return (leser.hp(px, y, eigen: e), leser.level(px, y, eigen: e), ZahlenLeser.zeichen(px, y, eigen: e).rawValue)
        }
        zeit += -start.timeIntervalSinceNow
        for k in 0..<8 {
            hp = (hp.0 + (ist[k].0 == soll[k] ? 1 : 0), hp.1 + 1)
            level = (level.0 + (ist[k].1 == stufen[k] ? 1 : 0), level.1 + 1)
            marke = (marke.0 + (ist[k].2 == zeichen[k] ? 1 : 0), marke.1 + 1)
            for (a, b) in [(ist[k].0, soll[k]), (ist[k].1, stufen[k])] where b != nil { zahlen = (zahlen.0 + (a == b ? 1 : 0), zahlen.1 + 1) }
            if ist[k].0 != soll[k] { abweichend.append("\(p.bild) Zeile \(k): HP \(ist[k].0.map(String.init) ?? "nichts") statt \(soll[k].map(String.init) ?? "nichts")") }
            if ist[k].1 != stufen[k] { abweichend.append("\(p.bild) Zeile \(k): Level \(ist[k].1.map(String.init) ?? "nichts") statt \(stufen[k].map(String.init) ?? "nichts")") }
        }
    }
    func anteil(_ w: (Int, Int)) -> String { "\(w.0) von \(w.1) (\(String(format: "%.2f", Double(w.0) / Double(max(1, w.1)) * 100)) %)" }
    for a in abweichend.prefix(40) { print("   ", a) }
    print("\(bilder) Bilder, Lage gleich \(lagen), HP \(anteil(hp)), Level \(anteil(level)), Zeichen \(anteil(marke)), nur gelesene Sollwerte \(anteil(zahlen)), Zahlen je Bild \(String(format: "%.1f", zeit / Double(max(1, bilder)) * 1000)) ms")
    let gut = bilder > 0 && Double(hp.0) >= 0.99 * Double(hp.1) && Double(level.0) >= 0.99 * Double(level.1)
    print(gut ? "ALLES OK" : "FEHLER: unter 99 %")
    exit(gut ? 0 : 1)
}

private func zeile(_ satz: [String: Any]) -> String {
    (try? JSONSerialization.data(withJSONObject: satz, options: [.sortedKeys, .withoutEscapingSlashes])).map { String(decoding: $0, as: UTF8.self) } ?? "{}"
}

private func frei<T>(_ wert: T?) -> Any { wert.map { $0 as Any } ?? NSNull() }

@MainActor func prognoseFilm(_ ordner: String, _ datei: String, _ ausgabe: String?, merken: Bool) -> Never {
    setvbuf(stdout, nil, _IOLBF, 0)
    let namen = (Daten.alleUnits + Daten.alteUnits).map(\.name)
    guard let leser = GegnerSeher(unitnamen: namen), let text = try? String(contentsOfFile: datei, encoding: .utf8) else {
        print("FEHLER: Leser oder Liste fehlt")
        exit(1)
    }
    let folge = text.split(separator: "\n").compactMap { z -> (Runde, Int)? in
        let t = z.split(separator: " ")
        guard t.count == 2, let r = Runde.lesen(String(t[0])), let s = Int(t[1]) else { return nil }
        return (r, s)
    }
    let d = StellungDienst()
    d.vonSelbst = false
    d.an = false
    d.merken = merken
    d.chancen = true
    d.leser = leser
    var bild: CGImage?
    var runde = folge.first?.0 ?? Runde(stage: 1, round: 1)
    var laengste = 0.0
    var saetze: [String] = []
    d.spiel = { StellungSpiel(runde: runde) }
    d.aufnahme = { bild.map { ($0, CGRect(x: 0, y: 0, width: 1, height: 1)) } }
    d.partie(true)

    func ausgeben() {
        let p = d.chance, buch = d.prognose.buch, j = Rundenfolge.index(runde)
        let spieler = (0..<8).map { i -> [String: Any] in
            ["name": frei(buch.spieler[i]?.name), "ich": i == 0, "hp": frei(buch.hp(i)[j]), "level": frei(buch.level(i)[j])]
        }
        saetze.append(zeile(["art": "runde", "runde": runde.text, "spieler": spieler, "top4": frei(p?.top4), "sieg": frei(p?.sieg), "platz": frei(p?.platz),
                             "beiSieg": frei(p?.beiSieg), "beiNiederlage": frei(p?.beiNiederlage), "tod": frei(p?.tod), "hpVerlust": frei(p?.hpVerlust),
                             "chance": frei(p?.chance), "zufall": p?.zufall ?? false, "gegner": (p?.gegner ?? []).map { ["name": $0.name, "chance": $0.chance] },
                             "kampf": frei(p?.kampf.map { ["name": $0.name, "chance": $0.chance] as [String: Any] }),
                             "gewonnen": frei(d.prognose.verlauf.first { $0.runde == runde.text }?.gewonnen)]))
        let hp = (0..<8).compactMap { i in buch.spieler[i].map { "\($0.name) \(buch.hp(i)[j].map(String.init) ?? "?")" } }.joined(separator: ", ")
        let gegner = (p?.gegner ?? []).map { "\($0.name) \(PrognoseTexte.prozent($0.chance, .de))" }.joined(separator: ", ")
        print("\(runde.text)  Top 4 \(p?.top4.map { PrognoseTexte.prozent($0, .de) } ?? "?")  \(p?.zufall == true ? "alle" : "markiert"): \(gegner)  HP: \(hp)")
    }

    var fehlend = 0
    for (r, sekunde) in folge {
        if r != runde {
            ausgeben()
            runde = r
            d.runde(r)
        }
        bild = ladeBild("\(ordner)/\(sekunde).jpg")
        if bild == nil {
            fehlend += 1
            continue
        }
        let gelesen = leser.liste(bild!, inhalt: CGRect(x: 0, y: 0, width: 1, height: 1))
        saetze.append(zeile(["art": "bild", "runde": r.text, "sekunde": sekunde, "zeilen": gelesen.map { z in
            ["name": z.name, "hp": frei(z.hp), "marke": z.marke, "eigen": z.eigen, "level": frei(z.level), "sieg": frei(z.sieg)] as [String: Any]
        }]))
        var fertig = false
        let start = Date()
        Task {
            await d.schritt(jetzt: Date(timeIntervalSinceReferenceDate: Double(sekunde)))
            await d.prognoseFertig()
            fertig = true
        }
        warte(30) { fertig }
        laengste = max(laengste, -start.timeIntervalSinceNow)
    }
    ausgeben()
    saetze.append(zeile(["art": "verlauf", "punkte": d.prognose.verlauf.map { p in
        ["runde": p.runde, "top4": frei(p.top4), "sieg": frei(p.sieg), "platz": frei(p.platz), "chance": frei(p.chance), "gewonnen": frei(p.gewonnen)] as [String: Any]
    }]))
    if let ausgabe { try? (saetze.joined(separator: "\n") + "\n").write(toFile: ausgabe, atomically: true, encoding: .utf8) }
    let t = PrognoseAuswertung.treffer([d.prognose.verlauf])
    print("Trefferquote \(t.richtig) von \(t.gesamt)")
    print("\(folge.count) Bilder, \(fehlend) fehlen, längster Schritt \(Int(laengste * 1000)) ms")
    exit(0)
}
