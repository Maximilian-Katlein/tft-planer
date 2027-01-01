import SwiftUI

enum PrognoseTexte {
    static func prozent(_ p: Double, _ s: Sprache, laeuft: Bool = true) -> String {
        let z = s == .de ? " %" : "%"
        let v = PrognoseAuswertung.punkte(p)
        if laeuft && v < 1 { return "<1\(z)" }
        if laeuft && v > 99 { return ">99\(z)" }
        return "\(v)\(z)"
    }

    static func titel(_ s: Sprache) -> String { L("Gewinnchance", "Win chance", s) }
    static func reiter(_ s: Sprache) -> String { L("Chancen", "Odds", s) }
    static func schalter(_ s: Sprache) -> String { L("Gewinnchancen", "Win chances", s) }

    static func hinweis(_ partien: Int, _ s: Sprache) -> String {
        L("Gelernt aus \(partien) Partien sehr starker Spieler. In deiner Lobby kann es abweichen.",
          "Learned from \(partien) games of very strong players. Your lobby may differ.", s)
    }

    static func ab31(_ s: Sprache) -> String { L("Partiechancen ab 3-1", "Match odds from 3-1", s) }
    static func zufaellig(_ s: Sprache) -> String { L("Zufälliger Gegner", "Random opponent", s) }
    static func platz1(_ p: Double, _ s: Sprache) -> String { L("Platz 1: ", "1st: ", s) + prozent(p, s) }
    static func nachSieg(_ p: Double, _ s: Sprache) -> String { L("Nach Sieg: ", "After a win: ", s) + prozent(p, s) + L(" Top 4", " top 4", s) }

    static func nachNiederlage(_ p: Double, _ hp: Int?, _ s: Sprache) -> String {
        let verlust = hp.map { L(", etwa \($0) HP weniger", ", about \($0) HP less", s) } ?? ""
        return L("Nach Niederlage: ", "After a loss: ", s) + prozent(p, s) + L(" Top 4", " top 4", s) + verlust
    }

    static func verlust(_ hp: Int, _ s: Sprache) -> String { L("Niederlage kostet etwa \(hp) HP", "A loss costs about \(hp) HP", s) }

    static func raus(_ p: Double, _ s: Sprache) -> String {
        prozent(p, s) + L(" Gefahr, jetzt auszuscheiden", " risk of going out now", s)
    }

    static func kampf(_ g: PrognoseGegner, _ s: Sprache) -> String {
        L("Kampf gegen \(g.name): ", "Fight against \(g.name): ", s) + prozent(g.chance, s)
    }

    static func treffer(_ richtig: Int, _ gesamt: Int, _ s: Sprache) -> String {
        L("Trefferquote in deinen Partien: \(richtig) von \(gesamt) Kämpfen", "Called right in your matches: \(richtig) of \(gesamt) fights", s)
    }

    static func wendepunkt(_ w: Wendepunkt, _ s: Sprache, laeuft: Bool = false) -> String {
        let ausgang = w.gewonnen.map { $0 ? L("Sieg, ", "win, ", s) : L("Niederlage, ", "loss, ", s) } ?? ""
        let von = prozent(w.von, s, laeuft: laeuft), nach = prozent(w.nach, s, laeuft: laeuft)
        return "\(w.runde): \(ausgang)" + L("Top 4 von \(von) auf \(nach)", "top 4 from \(von) to \(nach)", s)
    }

    static func leer(_ s: Sprache) -> String {
        L("Hier steht etwas, sobald deine Partie bei laufender Leiste 3-1 erreicht.", "This fills up once your match reaches 3-1 with the overlay running.", s)
    }
}

private let chancenGrau = Color(red: 0.86, green: 0.88, blue: 0.91)

func chancenFarbe(_ p: Double, _ stil: OverlayStil = OverlayStil()) -> Color {
    let v = PrognoseAuswertung.punkte(p)
    return v >= 60 ? stil.gruen : v >= 40 ? stil.blau : v >= 20 ? stil.orange : stil.rot
}

struct ChancenBalken: View {
    let anteil: Double
    let farbe: Color
    let hoehe: CGFloat

    var body: some View {
        GeometryReader { g in
            ZStack(alignment: .leading) {
                chancenGrau
                farbe.frame(width: g.size.width * min(1, max(0, anteil)))
            }
        }
        .frame(height: hoehe)
        .clipShape(RoundedRectangle(cornerRadius: hoehe * 0.4))
    }
}

struct PrognosePunktAnsicht: View {
    let prognose: Prognose
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        Punkt(symbol: "chart.bar.fill", titel: PrognoseTexte.titel(sprache), farbe: stil.blau, f: f) {
            VStack(alignment: .leading, spacing: 6 * f) {
                if let top4 = prognose.top4 { partie(top4) } else {
                    Text(PrognoseTexte.ab31(sprache)).font(.system(size: 13 * f, weight: .semibold)).foregroundStyle(stil.zweit)
                }
                if let k = prognose.kampf {
                    Text(PrognoseTexte.kampf(k, sprache)).font(.system(size: 15 * f, weight: .bold)).fixedSize(horizontal: false, vertical: true)
                } else if prognose.zufall, let c = prognose.chance {
                    zeile(PrognoseTexte.zufaellig(sprache), c)
                } else {
                    ForEach(Array(prognose.zeilen.enumerated()), id: \.offset) { _, g in zeile(g.name, g.chance) }
                }
                if let a = prognose.beiSieg, let b = prognose.beiNiederlage, abs(PrognoseAuswertung.punkte(a) - PrognoseAuswertung.punkte(b)) >= 4 {
                    VStack(alignment: .leading, spacing: 3 * f) {
                        ausgang("checkmark", stil.gruen, PrognoseTexte.nachSieg(a, sprache))
                        ausgang("xmark", stil.rot, PrognoseTexte.nachNiederlage(b, prognose.hpVerlust, sprache))
                    }
                } else if let hp = prognose.hpVerlust {
                    ausgang("xmark", stil.rot, PrognoseTexte.verlust(hp, sprache))
                }
                if let t = prognose.tod, PrognoseAuswertung.punkte(t) >= 5 {
                    Text(PrognoseTexte.raus(t, sprache)).font(.system(size: 14 * f, weight: .bold))
                        .foregroundStyle(stil.hell ? .white : stil.rot)
                        .padding(.horizontal, stil.hell ? 7 * f : 0).padding(.vertical, stil.hell ? 2 * f : 0)
                        .background(stil.hell ? stil.rot : .clear, in: RoundedRectangle(cornerRadius: 5))
                        .fixedSize(horizontal: false, vertical: true)
                }
            }
            .modifier(Lesbar(stil: stil))
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    @ViewBuilder private func partie(_ top4: Double) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 6 * f) {
            Text("Top 4").font(.system(size: 14 * f, weight: .bold))
            Text(PrognoseTexte.prozent(top4, sprache)).font(.system(size: 24 * f, weight: .heavy).monospacedDigit())
            if let d = prognose.veraenderung, abs(d) >= 3 {
                HStack(spacing: 1 * f) {
                    Image(systemName: d > 0 ? "arrow.up" : "arrow.down").font(.system(size: 12 * f, weight: .heavy))
                    Text("\(abs(d))").font(.system(size: 13 * f, weight: .bold).monospacedDigit())
                }
                .foregroundStyle(stil.schrift(d > 0 ? stil.gruen : stil.rot))
            }
            Spacer(minLength: 6)
            if let s = prognose.sieg {
                Text(PrognoseTexte.platz1(s, sprache)).font(.system(size: 13 * f, weight: .semibold).monospacedDigit()).foregroundStyle(stil.zweit)
            }
        }
        .lineLimit(1)
        ChancenBalken(anteil: top4, farbe: chancenFarbe(top4, stil), hoehe: 14 * f)
    }

    private func ausgang(_ zeichen: String, _ farbe: Color, _ text: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 5 * f) {
            Image(systemName: zeichen).foregroundStyle(stil.schrift(farbe)).frame(width: 14 * f)
            Text(text).fixedSize(horizontal: false, vertical: true)
        }
        .font(.system(size: 13 * f, weight: .semibold))
    }

    private func zeile(_ name: String, _ chance: Double) -> some View {
        HStack(spacing: 8 * f) {
            Text(name).font(.system(size: 13.5 * f, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.8).frame(width: 132 * f, alignment: .leading)
            ChancenBalken(anteil: chance, farbe: chancenFarbe(chance, stil), hoehe: 7 * f)
            Text(PrognoseTexte.prozent(chance, sprache)).font(.system(size: 13.5 * f, weight: .bold).monospacedDigit()).frame(width: 46 * f, alignment: .trailing)
        }
    }
}

struct PrognoseKurz: View {
    let prognose: Prognose
    let sprache: Sprache
    let f: CGFloat

    var body: some View {
        VStack(alignment: .trailing, spacing: 0) {
            if let top4 = prognose.top4 {
                Text("Top 4 \(PrognoseTexte.prozent(top4, sprache))").font(.system(size: 13 * f, weight: .heavy).monospacedDigit())
            }
            if let g = prognose.schwerster {
                Text("\(prognose.zufall && prognose.kampf == nil ? PrognoseTexte.zufaellig(sprache) : g.name) \(PrognoseTexte.prozent(prognose.zufall && prognose.kampf == nil ? prognose.chance ?? g.chance : g.chance, sprache))")
                    .font(.system(size: 11.5 * f, weight: .semibold).monospacedDigit()).lineLimit(1)
            }
        }
        .fixedSize()
    }
}

struct PrognoseKurve: View {
    let punkte: [PrognosePunkt]
    let sprache: Sprache

    static func hat(_ punkte: [PrognosePunkt]?) -> Bool { punkte?.contains { $0.top4 != nil } == true }

    var body: some View {
        Canvas { ctx, g in
            let l = punkte.filter { $0.top4 != nil }.sorted { $0.index < $1.index }
            guard let erster = l.first, let letzter = l.last else { return }
            let links: CGFloat = 30, rechts: CGFloat = 8, oben: CGFloat = 8, unten: CGFloat = 22
            let flaeche = max(1, g.width - links - rechts), hoehe = max(1, g.height - oben - unten)
            let von = erster.index, bis = letzter.index
            func x(_ i: Int) -> CGFloat { bis == von ? links + flaeche / 2 : links + 6 + CGFloat(i - von) / CGFloat(bis - von) * (flaeche - 12) }
            func y(_ p: Double) -> CGFloat { oben + CGFloat(1 - min(1, max(0, p))) * hoehe }
            for wert in [0.0, 0.5, 1.0] {
                var linie = Path()
                linie.move(to: CGPoint(x: links, y: y(wert)))
                linie.addLine(to: CGPoint(x: g.width - rechts, y: y(wert)))
                ctx.stroke(linie, with: .color(wert == 0.5 ? FensterFarben.haken : FensterFarben.linie), lineWidth: wert == 0.5 ? 1.4 : 1)
                ctx.draw(Text("\(Int(wert * 100))").font(ZugStil.normal(13, .medium)).foregroundColor(FensterFarben.leise), at: CGPoint(x: links - 6, y: y(wert)), anchor: .trailing)
            }
            var weg = Path()
            for (n, p) in l.enumerated() {
                let punkt = CGPoint(x: x(p.index), y: y(p.top4!))
                if n == 0 { weg.move(to: punkt) } else { weg.addLine(to: punkt) }
            }
            ctx.stroke(weg, with: .color(ZugFarben.violett), style: StrokeStyle(lineWidth: 2.5, lineCap: .round, lineJoin: .round))
            var stufe = 0
            var belegt = -CGFloat.infinity
            for p in l {
                let ort = CGPoint(x: x(p.index), y: y(p.top4!))
                let r: CGFloat = p.gewonnen == nil ? 3 : 5
                let kreis = Path(ellipseIn: CGRect(x: ort.x - r, y: ort.y - r, width: 2 * r, height: 2 * r))
                ctx.fill(kreis, with: .color(p.gewonnen.map { $0 ? FensterFarben.gruen : FensterFarben.rot } ?? ZugFarben.violett))
                ctx.stroke(kreis, with: .color(.white), lineWidth: 1.2)
                let runde = Rundenfolge.runde(p.index)
                if runde.stage != stufe && ort.x - belegt > 34 {
                    ctx.draw(Text(runde.text).font(ZugStil.normal(13, .halb)).foregroundColor(ZugFarben.tinte), at: CGPoint(x: min(max(ort.x, 12), g.width - 12), y: g.height - 8), anchor: .center)
                    belegt = ort.x
                    stufe = runde.stage
                }
            }
        }
        .accessibilityLabel(L("Top 4 im Verlauf der Partie", "Top 4 over the game", sprache))
        .accessibilityValue(punkte.compactMap { p in p.top4.map { "\(p.runde) \(PrognoseTexte.prozent($0, sprache))" } }.joined(separator: ", "))
    }
}

struct PartieChancen: View {
    let punkte: [PrognosePunkt]
    let sprache: Sprache
    var hoehe: CGFloat = 150

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Top 4").font(ZugStil.normal(14)).foregroundStyle(ZugFarben.violett)
            PrognoseKurve(punkte: punkte, sprache: sprache).frame(height: hoehe)
            ForEach(Array(PrognoseAuswertung.wendepunkte(punkte).enumerated()), id: \.offset) { _, w in
                Text(PrognoseTexte.wendepunkt(w, sprache)).font(ZugStil.normal(14, .halb))
                    .foregroundStyle(w.gewonnen.map { $0 ? FensterFarben.gruen : FensterFarben.rot } ?? ZugFarben.tinte)
                    .fixedSize(horizontal: false, vertical: true)
            }
        }
    }
}

private struct Spalten: Layout {
    static let gewichte: [CGFloat] = [2.2, 0.8, 0.8, 1.8, 1, 1, 2.2]

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        CGSize(width: proposal.width ?? 700, height: subviews.map { $0.sizeThatFits(.unspecified).height }.max() ?? 0)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let summe = Self.gewichte.reduce(0, +)
        var x = bounds.minX
        for (i, sub) in subviews.enumerated() where i < Self.gewichte.count {
            let w = bounds.width * Self.gewichte[i] / summe
            sub.place(at: CGPoint(x: x, y: bounds.midY), anchor: .leading, proposal: ProposedViewSize(width: w, height: bounds.height))
            x += w
        }
    }
}

struct LobbyTafel: View {
    let spieler: [PrognoseSpieler]
    let sprache: Sprache

    private var gereiht: [PrognoseSpieler] {
        spieler.sorted { a, b in (a.hp ?? -1) != (b.hp ?? -1) ? (a.hp ?? -1) > (b.hp ?? -1) : a.id < b.id }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Spalten {
                ForEach(Array([L("Spieler", "Player", sprache), "HP", "Level", L("Stärke", "Strength", sprache), "Top 4", L("Platz 1", "1st", sprache), L("Raus im nächsten Kampf", "Out next fight", sprache)].enumerated()), id: \.offset) { _, t in
                    zelle(t, .halb, FensterFarben.leise, 14)
                }
            }
            .padding(.bottom, 4)
            ForEach(gereiht) { p in
                let farbe: Color = p.ich ? .white : p.lebt ? ZugFarben.tinte : FensterFarben.leise
                Spalten {
                    zelle(p.ich ? L("Du", "You", sprache) : p.name, p.ich ? .fett : .halb, farbe)
                    zelle(p.hp.map(String.init) ?? "", .medium, farbe)
                    zelle(p.level.map(String.init) ?? "", .medium, farbe)
                    Group {
                        if p.lebt {
                            GeometryReader { g in
                                ZStack(alignment: .leading) {
                                    Capsule().fill(FensterFarben.linie)
                                    Capsule().fill(p.ich ? ZugFarben.gelb : ZugFarben.violett).frame(width: g.size.width / (1 + exp(-p.staerke)))
                                }
                            }
                            .frame(height: 8).padding(.leading, 8).padding(.trailing, 16)
                        } else {
                            Color.clear.frame(height: 8)
                        }
                    }
                    zelle(p.lebt ? p.top4.map { PrognoseTexte.prozent($0, sprache) } ?? "" : "", .halb, farbe)
                    zelle(p.lebt ? p.sieg.map { PrognoseTexte.prozent($0, sprache) } ?? "" : "", .medium, farbe)
                    zelle(p.lebt ? p.tod.map { PrognoseTexte.prozent($0, sprache) } ?? "" : "", .medium, (p.tod ?? 0) >= 0.05 && !p.ich ? FensterFarben.rot : farbe)
                }
                .frame(height: 42)
                .background(p.ich ? ZugFarben.violett : .clear, in: RoundedRectangle(cornerRadius: 9))
            }
        }
    }

    private func zelle(_ t: String, _ staerke: ZugStaerke, _ farbe: Color, _ groesse: CGFloat = 16) -> some View {
        Text(t).font(ZugStil.normal(groesse, staerke)).monospacedDigit().foregroundStyle(farbe).lineLimit(1).minimumScaleFactor(0.8)
            .padding(.horizontal, 8).frame(maxWidth: .infinity, alignment: .leading)
    }
}

struct ChancenSeite: View {
    @ObservedObject var z: Zustand
    @ObservedObject var speicher: PartienSpeicher

    var body: some View {
        let s = z.sprache
        let laufend = speicher.aktive != nil || z.prognose != nil
        let punkte = laufend ? speicher.aktive?.prognose ?? z.prognose?.verlauf : speicher.partien.first { PrognoseKurve.hat($0.prognose) }?.prognose
        let treffer = PrognoseAuswertung.treffer(speicher.partien.compactMap(\.prognose))
        let lage = laufend ? z.prognose : nil
        let lobby = lage?.lobby ?? []
        let kurve = PrognoseKurve.hat(punkte)
        ScrollView {
            VStack(alignment: .leading, spacing: 0) {
                if let lage, let top4 = lage.top4 {
                    oben(lage, top4, s)
                } else {
                    Text(PrognoseTexte.reiter(s)).font(ZugStil.breit(30))
                }
                if !kurve && lobby.isEmpty { satz(PrognoseTexte.leer(s)) }
                if !lobby.isEmpty {
                    if lobby.first(where: \.ich)?.top4 == nil { satz(PrognoseTexte.ab31(s)) }
                    LobbyTafel(spieler: lobby, sprache: s).padding(.top, 22)
                }
                if kurve {
                    Text(L("Top 4 im Verlauf", "Top 4 over the match", s)).font(ZugStil.normal(20)).padding(.top, 26).padding(.bottom, 12)
                    PrognoseKurve(punkte: punkte ?? [], sprache: s).frame(height: 230)
                    HStack(spacing: 20) {
                        legende(FensterFarben.gruen, L("Kampf gewonnen", "Fight won", s))
                        legende(FensterFarben.rot, L("Kampf verloren", "Fight lost", s))
                    }
                    .padding(.top, 8)
                }
                if treffer.gesamt >= PrognoseAuswertung.trefferAb {
                    Text(PrognoseTexte.treffer(treffer.richtig, treffer.gesamt, s)).font(ZugStil.normal(16, .halb)).padding(.top, 22)
                }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(.trailing, 8).padding(.bottom, 24)
            .padding(.top, 22).padding(.leading, 26).padding(.trailing, 18)
        }
    }

    private func satz(_ t: String) -> some View {
        Text(t).font(ZugStil.normal(16)).fixedSize(horizontal: false, vertical: true).padding(.top, 10)
    }

    private func legende(_ farbe: Color, _ wort: String) -> some View {
        HStack(spacing: 7) {
            Circle().fill(farbe).frame(width: 10, height: 10)
            Text(wort).font(ZugStil.normal(14.5, .medium))
        }
    }

    private func zahl(_ wert: Double, _ groesse: CGFloat, _ wort: String, _ s: Sprache) -> some View {
        (Text(PrognoseTexte.prozent(wert, s)).font(ZugStil.breit(groesse)).monospacedDigit() + Text(" " + wort).font(ZugStil.normal(18, .halb)))
            .lineLimit(1)
    }

    private func oben(_ lage: Prognose, _ top4: Double, _ s: Sprache) -> some View {
        let zug = ZugLage.von(z)
        let gegner = zug.kampf.map { [$0] } ?? ZugTexte.naechste(lage).filter { !$0.name.isEmpty }
        return HStack(alignment: .top, spacing: 0) {
            VStack(alignment: .leading, spacing: 0) {
                zahl(top4, 66, "Top 4", s)
                if let sieg = lage.sieg { zahl(sieg, 36, ZugTexte.erster(s), s) }
                if let a = lage.beiSieg, let b = lage.beiNiederlage {
                    Gabelung(jetzt: top4, sieg: a, niederlage: b, sprache: s, farbe: ZugFarben.tinte, ast: ZugFarben.violett)
                        .scaleEffect(0.92, anchor: .topLeading)
                        .frame(width: 332 * 0.92, height: 172 * 0.92, alignment: .topLeading)
                        .padding(.top, 6)
                }
            }
            .frame(width: 340, alignment: .leading)
            if !gegner.isEmpty {
                VStack(alignment: .leading, spacing: 0) {
                    Text(zug.kampf == nil ? ZugTexte.naechsterkampf(s) : L("Dieser Kampf", "This fight", s)).font(ZugStil.normal(20)).padding(.top, 4).padding(.bottom, 12)
                    HStack(alignment: .top, spacing: 0) {
                        ForEach(0..<3, id: \.self) { i in
                            Group {
                                if i < gegner.count { karte(gegner[i], zug, s).padding(.trailing, 12) } else { Color.clear.frame(height: 1) }
                            }
                            .frame(maxWidth: .infinity, alignment: .topLeading)
                        }
                    }
                }
            }
        }
    }

    private func karte(_ g: PrognoseGegner, _ zug: ZugLage, _ s: Sprache) -> some View {
        let name = ZugTexte.spieler(zug.spieler(g), g.name, s)
        return VStack(alignment: .leading, spacing: 0) {
            ZStack {
                FensterFarben.hell
                if let u = zug.gesicht(g) {
                    Ausschnitt(u.bild, 0, 0, 1, 0.9)
                } else {
                    Text(g.name.isEmpty ? "\(zug.spieler(g) + 1)" : String(g.name.prefix(1)).uppercased()).font(ZugStil.breit(60)).foregroundStyle(ZugFarben.violett)
                }
            }
            .frame(height: 176)
            .clipShape(RoundedRectangle(cornerRadius: 12))
            Text(name).font(ZugStil.normal(16, .halb)).lineLimit(1).padding(.top, 9)
            Text(PrognoseTexte.prozent(g.chance, s)).font(ZugStil.breit(32)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.6)
        }
    }
}
