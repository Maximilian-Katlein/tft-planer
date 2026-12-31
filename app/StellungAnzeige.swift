import SwiftUI

struct StellungPfeile: View {
    let pfeile: [StellungPfeil]
    let trapez: BoardTrapez
    let size: CGSize

    static let gold = Color(red: 1.0, green: 190 / 255, blue: 11 / 255)
    private static let dunkel = Color(red: 23 / 255, green: 32 / 255, blue: 43 / 255)

    private struct Weg {
        let anfang, ende, richtung: CGPoint
        var mitte: CGPoint { CGPoint(x: (anfang.x + ende.x) / 2, y: (anfang.y + ende.y) / 2) }
    }

    private func weg(_ p: StellungPfeil) -> Weg? {
        let a = trapez.hexMitte(row: p.row, col: p.col, in: size), b = trapez.hexMitte(row: p.zielRow, col: p.zielCol, in: size)
        let lang = hypot(b.x - a.x, b.y - a.y)
        guard lang >= 1 else { return nil }
        let r = CGPoint(x: (b.x - a.x) / lang, y: (b.y - a.y) / lang), rand = min(18, lang * 0.18)
        return Weg(anfang: CGPoint(x: a.x + r.x * rand, y: a.y + r.y * rand), ende: CGPoint(x: b.x - r.x * rand, y: b.y - r.y * rand), richtung: r)
    }

    private func spitze(_ an: CGPoint, _ r: CGPoint) -> Path {
        let g: CGFloat = 20, quer = CGPoint(x: -r.y, y: r.x)
        var p = Path()
        p.move(to: an)
        p.addLine(to: CGPoint(x: an.x - r.x * g + quer.x * g * 0.6, y: an.y - r.y * g + quer.y * g * 0.6))
        p.addLine(to: CGPoint(x: an.x - r.x * g - quer.x * g * 0.6, y: an.y - r.y * g - quer.y * g * 0.6))
        p.closeSubpath()
        return p
    }

    var body: some View {
        ZStack(alignment: .topLeading) {
            Canvas { ctx, _ in
                for p in pfeile {
                    var hex = Path()
                    hex.addLines(trapez.hexPolygon(row: p.zielRow, col: p.zielCol, in: size, schrumpf: 0.94))
                    hex.closeSubpath()
                    ctx.drawLayer { l in
                        l.addFilter(.shadow(color: Self.gold, radius: 13))
                        l.fill(hex, with: .color(Self.gold.opacity(0.25)))
                        l.stroke(hex, with: .color(Self.gold), lineWidth: 4)
                    }
                }
                for p in pfeile {
                    guard let w = weg(p) else { continue }
                    let kurz: CGFloat = 14
                    var strich = Path()
                    strich.move(to: p.tausch ? CGPoint(x: w.anfang.x + w.richtung.x * kurz, y: w.anfang.y + w.richtung.y * kurz) : w.anfang)
                    strich.addLine(to: CGPoint(x: w.ende.x - w.richtung.x * kurz, y: w.ende.y - w.richtung.y * kurz))
                    var koepfe = spitze(w.ende, w.richtung)
                    if p.tausch { koepfe.addPath(spitze(w.anfang, CGPoint(x: -w.richtung.x, y: -w.richtung.y))) }
                    for (breite, farbe) in [(CGFloat(11), Color.white), (6, Self.gold)] {
                        ctx.stroke(strich, with: .color(farbe), style: StrokeStyle(lineWidth: breite, lineCap: .round))
                        ctx.stroke(koepfe, with: .color(farbe), style: StrokeStyle(lineWidth: breite - 5, lineJoin: .round))
                        ctx.fill(koepfe, with: .color(farbe))
                    }
                }
            }
            ForEach(pfeile, id: \.nr) { p in
                if let w = weg(p) {
                    Text("\(p.nr)")
                        .font(.system(size: 16, weight: .heavy))
                        .foregroundStyle(Self.dunkel)
                        .frame(width: 30, height: 30)
                        .background(Circle().fill(Self.gold))
                        .overlay(Circle().strokeBorder(.white, lineWidth: 3))
                        .position(w.mitte)
                }
            }
        }
        .allowsHitTesting(false)
    }
}

struct GegnerBrettchen: View {
    let rivale: StellungRivale
    let kante: CGFloat

    private static let feld = Color(red: 0.44, green: 0.51, blue: 0.62)
    static let traeger = Color(red: 0.87, green: 0.16, blue: 0.16)

    private var hoehe: CGFloat { kante * 1.1547 }

    private func mitte(_ x: Double, _ y: Int) -> CGPoint { CGPoint(x: (x + 0.5) * kante, y: hoehe * (0.5 + 0.75 * CGFloat(y))) }

    private func hex(_ m: CGPoint, _ anteil: CGFloat = 0.92) -> Path {
        var p = Path()
        p.addLines((0..<6).map { n in
            let w = (Double(n) * 60 - 90) * .pi / 180
            return CGPoint(x: m.x + cos(w) * hoehe / 2 * anteil, y: m.y + sin(w) * hoehe / 2 * anteil)
        })
        p.closeSubpath()
        return p
    }

    var body: some View {
        ZStack(alignment: .topLeading) {
            Canvas { ctx, _ in
                for y in 0..<4 { for x in 0..<7 {
                    ctx.fill(hex(mitte(Double(x) + (y % 2 == 0 ? 0 : 0.5), y)), with: .color(Self.feld.opacity(0.22)))
                } }
                for u in rivale.units {
                    let p = StellungRivale.platz(u), m = mitte(p.x, p.y)
                    guard let info = Daten.unitOderStart(u.unit) else {
                        ctx.fill(hex(m), with: .color(Self.feld.opacity(0.7)))
                        ctx.draw(Text("?").font(.system(size: kante * 0.6, weight: .bold)).foregroundStyle(.white), at: m)
                        continue
                    }
                    ctx.fill(hex(m, 1.04), with: .color(u == rivale.traeger ? Self.traeger : kostenfarbe(info.kosten)))
                    ctx.drawLayer { l in
                        l.clip(to: hex(m, u == rivale.traeger ? 0.8 : 0.88))
                        l.draw(Image(nsImage: Daten.bild(info.bild)), in: CGRect(x: m.x - hoehe / 2, y: m.y - hoehe / 2, width: hoehe, height: hoehe))
                    }
                }
            }
        }
        .frame(width: kante * 7.5, height: hoehe * 3.25)
    }
}

struct GegnerMarke: View {
    let karte: StellungKarte
    let sprache: Sprache
    let f: CGFloat

    var body: some View {
        HStack(spacing: 3 * f) {
            ForEach(Array(karte.rivalen.compactMap { $0.traeger ?? $0.staerkste.first }.compactMap { Daten.unitOderStart($0.unit) }.prefix(3).enumerated()), id: \.offset) { _, u in
                UnitBild(unit: u, groesse: 26 * f)
            }
        }
        .padding(.trailing, 6 * f)
        .accessibilityLabel(StellungTexte.titel(karte, sprache))
        .help(StellungTexte.titel(karte, sprache))
    }
}

struct GegnerPunkt: View {
    let karte: StellungKarte
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    private var kante: CGFloat { (karte.rivalen.filter(\.bekannt).count > 1 ? 23 : 28) * f }

    var body: some View {
        Punkt(symbol: "binoculars.fill", titel: StellungTexte.titel(karte, sprache), farbe: stil.blau, f: f) {
            VStack(alignment: .leading, spacing: 10 * f) {
                ForEach(karte.rivalen.filter(\.bekannt), id: \.self) { r in
                    HStack(alignment: .top, spacing: 10 * f) {
                        GegnerBrettchen(rivale: r, kante: kante)
                        VStack(alignment: .leading, spacing: 3 * f) {
                            Text(r.name).font(.system(size: 14 * f, weight: .bold)).lineLimit(1)
                            Text(StellungTexte.alter(r, sprache)).font(.system(size: 12 * f, weight: .medium)).foregroundStyle(stil.zweit)
                            ForEach(Array(r.staerkste.prefix(2).enumerated()), id: \.offset) { _, u in
                                HStack(spacing: 2 * f) {
                                    if let info = Daten.unitOderStart(u.unit) { UnitBild(unit: info, groesse: 24 * f) }
                                    ForEach(Array(u.items.prefix(3).enumerated()), id: \.offset) { _, i in
                                        Image(nsImage: Daten.bild(i)).resizable().frame(width: 18 * f, height: 18 * f).clipShape(RoundedRectangle(cornerRadius: 3 * f))
                                    }
                                }
                            }
                        }
                    }
                }
                let offen = karte.rivalen.filter { !$0.bekannt }
                if !offen.isEmpty {
                    Text("\(offen.map(\.name).joined(separator: ", ")): \(StellungTexte.alter(offen[0], sprache))")
                        .font(.system(size: 12 * f, weight: .medium)).foregroundStyle(stil.zweit).fixedSize(horizontal: false, vertical: true)
                }
            }
            .modifier(Lesbar(stil: stil))
        }
    }
}
