import SwiftUI

struct SpaltenStapel: Layout {
    let gewichte: [CGFloat]

    private func breiten(_ gesamt: CGFloat) -> [CGFloat] {
        let summe = max(gewichte.reduce(0, +), 1)
        return gewichte.map { gesamt * $0 / summe }
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let gesamt = proposal.width ?? 400, b = breiten(gesamt)
        let hoehe = zip(subviews, b).map { $0.sizeThatFits(ProposedViewSize(width: $1, height: nil)).height }.max() ?? 0
        return CGSize(width: gesamt, height: hoehe)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        var x = bounds.minX
        for (sub, b) in zip(subviews, breiten(bounds.width)) {
            sub.place(at: CGPoint(x: x, y: bounds.minY), proposal: ProposedViewSize(width: b, height: bounds.height))
            x += b
        }
    }
}

struct Zeilenfluss: Layout {
    var mittig = false
    var abstand: CGFloat = 0

    private func reihen(_ groessen: [CGSize], _ breite: CGFloat) -> [[Int]] {
        var aus: [[Int]] = [], x: CGFloat = 0
        for (i, g) in groessen.enumerated() {
            if aus.isEmpty || x + g.width > breite + 0.5 {
                aus.append([])
                x = 0
            }
            aus[aus.count - 1].append(i)
            x += g.width + abstand
        }
        return aus
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let groessen = subviews.map { $0.sizeThatFits(.unspecified) }, breite = proposal.width ?? .infinity
        let r = reihen(groessen, breite)
        let b = r.map { $0.reduce(0) { $0 + groessen[$1].width + abstand } - abstand }.max() ?? 0
        let h = r.map { $0.map { groessen[$0].height }.max() ?? 0 }.reduce(0, +)
        return CGSize(width: mittig && breite.isFinite ? breite : min(b, breite), height: h)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let groessen = subviews.map { $0.sizeThatFits(.unspecified) }
        var y = bounds.minY
        for reihe in reihen(groessen, bounds.width) {
            var x = bounds.minX
            if mittig { x += max(0, bounds.width - reihe.reduce(0) { $0 + groessen[$1].width + abstand } + abstand) / 2 }
            for i in reihe {
                subviews[i].place(at: CGPoint(x: x, y: y), proposal: ProposedViewSize(groessen[i]))
                x += groessen[i].width + abstand
            }
            y += reihe.map { groessen[$0].height }.max() ?? 0
        }
    }
}

@MainActor struct WegKarte: View {
    static let schritte = 5

    let weg: GoldenerWeg
    let breite: CGFloat
    let f: CGFloat
    let senkrecht: Bool
    let sprache: Sprache
    let stil: OverlayStil
    let richtungen: [EngineRichtung]
    var waehle: (Int) -> Void = { _ in }

    private var sichtbar: [WegSchritt] {
        let zuviel = max(0, min(ZugTexte.jetzt(weg.schritte), weg.schritte.count - Self.schritte))
        return Array(weg.schritte.dropFirst(zuviel))
    }
    private var jetzt: Int { ZugTexte.jetzt(sichtbar) }
    private var eigene: EngineRichtung? { richtungen.first { $0.index == weg.compIndex } }
    private var andere: [EngineRichtung] { Array(richtungen.filter { $0.index != weg.compIndex }.prefix(2)) }
    private var hauptfarbe: Color { stil.hell ? .white : ZugFarben.tinte }
    private var linienfarbe: Color { stil.hell ? .white : ZugFarben.linie }
    private var innen: CGFloat { breite - 28 * f }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            kopf
            if senkrecht { untereinander } else { nebeneinander }
            if !andere.isEmpty { anderezeile }
        }
        .frame(width: innen, alignment: .leading)
        .padding(.horizontal, 14 * f).padding(.top, 12 * f).padding(.bottom, 14 * f)
    }

    private func wort(_ t: String, _ groesse: CGFloat, _ farbe: Color, _ staerke: ZugStaerke = .fett) -> Text { ZugStil.wort(t, groesse * f, farbe, staerke) }

    private func klickbar<V: View>(_ r: EngineRichtung, _ tipp: String, @ViewBuilder _ inhalt: () -> V) -> some View {
        Button { waehle(r.index) } label: { inhalt().contentShape(Rectangle()) }
            .buttonStyle(.plain)
            .help(tipp)
            .accessibilityLabel(r.name)
            .background(GeometryReader { g in Color.clear.preference(key: KlickFlaechen.self, value: [g.frame(in: .global)]) })
    }

    private var kopf: some View {
        HStack(spacing: 0) {
            if let carry = weg.carry {
                Group {
                    if let eigene {
                        klickbar(eigene, ZugTexte.festlegen(eigene.fest, sprache)) {
                            ZugStil.portraet(carry, 44 * f, 8 * f)
                                .padding(3 * f)
                                .overlay(RoundedRectangle(cornerRadius: 11 * f).strokeBorder(eigene.fest ? ZugFarben.gelb : .clear, lineWidth: 3 * f))
                        }
                    } else {
                        ZugStil.portraet(carry, 44 * f, 8 * f)
                    }
                }.padding(.trailing, 10 * f)
            }
            ZugStil.gross(ZugTexte.wegkopf(weg, sprache), (senkrecht ? 16 : 20) * f, hauptfarbe)
                .lineLimit(senkrecht ? nil : 1).truncationMode(.tail)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
            ZugStil.gross("\(weg.da)/\(weg.von)", 26 * f, hauptfarbe).fixedSize().padding(.leading, 10 * f)
        }
        .modifier(Lesbar(stil: stil))
        .padding(.bottom, 10 * f)
    }

    private var anderezeile: some View {
        Zeilenfluss {
            wort(ZugTexte.andere(sprache), 14, hauptfarbe, .halb).padding(.top, 4 * f).padding(.trailing, 12 * f).frame(height: 32 * f)
            ForEach(andere, id: \.self) { r in
                klickbar(r, ZugTexte.festlegen(false, sprache)) {
                    HStack(spacing: 6 * f) {
                        if let carry = r.carry { ZugStil.portraet(carry, 28 * f, 6 * f) }
                        let titel = wort(r.anteil >= 0.1 ? "\(r.name)  \(PrognoseTexte.prozent(r.anteil, sprache))" : r.name, 14, hauptfarbe).lineLimit(1)
                        if ZugStil.mass(titel).width > 220 * f {
                            titel.truncationMode(.tail).frame(width: 220 * f, alignment: .leading)
                        } else {
                            titel.fixedSize()
                        }
                    }
                }
                .padding(.top, 4 * f).padding(.trailing, 16 * f)
            }
        }
        .modifier(Lesbar(stil: stil))
        .padding(.top, 8 * f)
    }

    private func knoten(_ i: Int) -> some View {
        let l = sichtbar
        let erreicht = i <= jetzt, letzter = i == l.count - 1, hier = i == jetzt
        let g: CGFloat = (letzter ? 28 : hier ? 24 : 20) * f
        return Circle().fill(erreicht ? ZugFarben.gelb : .white)
            .overlay(Circle().strokeBorder(hier ? ZugFarben.tinte : erreicht ? ZugFarben.gelb : ZugFarben.linie, lineWidth: (hier ? 3 : 2) * f))
            .frame(width: g, height: g)
            .overlay {
                if letzter { ZugStil.zeichen(ZugSymbole.krone, 16 * f, ZugFarben.tinte) }
                else if l[i].stand == .fertig { ZugStil.zeichen(ZugSymbole.haken, 11 * f, ZugFarben.tinte) }
            }
    }

    private func strich(_ golden: Bool, _ da: Bool) -> Color { !da ? .clear : golden ? ZugFarben.gelb : linienfarbe }

    private func art(_ a: GoldArt) -> some View {
        let zeichen = a == .rollen || a == .levelRollen ? ZugSymbole.rollen : a == .level || a == .xp ? ZugSymbole.hoch : ZugSymbole.muenzen
        return HStack(spacing: 4 * f) {
            ZugStil.zeichen(zeichen, 11 * f, .white)
            wort(ZugTexte.wegart(a, sprache), 13, .white).lineLimit(1)
        }
        .padding(.horizontal, 6 * f).padding(.top, 1 * f).padding(.bottom, 2 * f)
        .background(ZugFarben.violett, in: RoundedRectangle(cornerRadius: 6 * f))
    }

    private func bildchen(_ u: WegUnit, _ groesse: CGFloat, _ farbe: Color) -> some View {
        ZugStil.portraet(u.unit, groesse * f, 6 * f)
            .opacity(u.da ? 1 : 0.35)
            .overlay {
                if !u.da {
                    RoundedRectangle(cornerRadius: 6 * f).strokeBorder(farbe, style: StrokeStyle(lineWidth: 1.5 * f, dash: [3.75 * f, 3 * f])).allowsHitTesting(false)
                }
            }
            .padding(2 * f)
    }

    private func bilder(_ s: WegSchritt, _ groesse: CGFloat, _ farbe: Color) -> some View {
        Zeilenfluss(mittig: !senkrecht) {
            ForEach(Array(s.units.enumerated()), id: \.offset) { _, u in bildchen(u, groesse, farbe) }
        }
    }

    private func kasten<V: View>(_ i: Int, _ inhalt: V) -> some View {
        let s = sichtbar[i].stand, hier = i == jetzt
        let grund: Color = hier ? ZugFarben.gelb : s == .kommt ? ZugFarben.grau.opacity(stil.hell ? stil.deckkraft : 1) : .clear
        return inhalt
            .modifier(Lesbar(stil: hier ? OverlayStil(deckkraft: 1) : stil))
            .opacity(s == .fertig && !hier ? 0.75 : 1)
            .padding(.horizontal, 4 * f).padding(.vertical, 6 * f)
            .frame(maxWidth: .infinity, maxHeight: senkrecht ? nil : .infinity, alignment: .top)
            .background(grund, in: RoundedRectangle(cornerRadius: 10 * f))
    }

    private var nebeneinander: some View {
        let l = sichtbar, gewichte = l.indices.map { $0 == jetzt ? CGFloat(1.9) : 1 }
        let summe = max(gewichte.reduce(0, +), 1)
        return SpaltenStapel(gewichte: gewichte) {
            ForEach(Array(l.enumerated()), id: \.offset) { i, s in
                let hier = i == jetzt
                let farbe = hier ? ZugFarben.tinte : hauptfarbe
                let spalte = innen * gewichte[i] / summe - 12 * f
                VStack(spacing: 0) {
                    ZStack {
                        HStack(spacing: 0) {
                            strich(i <= jetzt, i > 0).frame(height: 4 * f)
                            strich(i < jetzt, i < l.count - 1).frame(height: 4 * f)
                        }
                        knoten(i)
                    }.frame(height: 32 * f)
                    kasten(i, VStack(spacing: 0) {
                        wort(s.runde, hier ? 20 : 16, farbe).lineLimit(1)
                        wort("Level \(s.level)", hier ? 15 : 14, farbe, .halb).lineLimit(1)
                        Passend(spalte) { art(s.art) }.padding(.top, 3 * f).padding(.bottom, 4 * f)
                        bilder(s, hier ? 34 : 28, farbe)
                    })
                    .padding(.horizontal, 2 * f).padding(.top, 4 * f)
                }
            }
        }
        .frame(width: innen)
    }

    private var untereinander: some View {
        let l = sichtbar
        return VStack(spacing: 0) {
            ForEach(Array(l.enumerated()), id: \.offset) { i, s in
                let hier = i == jetzt
                let farbe = hier ? ZugFarben.tinte : hauptfarbe
                HStack(spacing: 0) {
                    ZStack {
                        VStack(spacing: 0) {
                            strich(i <= jetzt, i > 0).frame(width: 4 * f)
                            strich(i < jetzt, i < l.count - 1).frame(width: 4 * f)
                        }
                        knoten(i)
                    }.frame(width: 32 * f)
                    kasten(i, VStack(alignment: .leading, spacing: 0) {
                        HStack(spacing: 0) {
                            wort(s.runde, 16, farbe).lineLimit(1)
                            wort("Level \(s.level)", 13, farbe, .halb).lineLimit(1).padding(.leading, 8 * f)
                            Spacer(minLength: 4 * f)
                            art(s.art)
                        }
                        if ZugTexte.mitBildern(l, i, senkrecht: true) && !s.units.isEmpty {
                            bilder(s, 28, farbe).padding(.top, 4 * f)
                        }
                    }.frame(maxWidth: .infinity, alignment: .leading))
                    .padding(.leading, 4 * f).padding(.vertical, 1 * f)
                }
                .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}
