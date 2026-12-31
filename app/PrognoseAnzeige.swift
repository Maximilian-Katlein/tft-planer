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
            let links: CGFloat = 40, rechts: CGFloat = 12, oben: CGFloat = 8, unten: CGFloat = 20
            let von = erster.index, bis = max(letzter.index, von + 6)
            func x(_ i: Int) -> CGFloat { links + CGFloat(i - von) / CGFloat(bis - von) * (g.width - links - rechts) }
            func y(_ p: Double) -> CGFloat { oben + CGFloat(1 - p) * (g.height - oben - unten) }
            for wert in [0.0, 0.5, 1.0] {
                var linie = Path()
                linie.move(to: CGPoint(x: links, y: y(wert)))
                linie.addLine(to: CGPoint(x: g.width - rechts, y: y(wert)))
                ctx.stroke(linie, with: .color(wert == 0.5 ? Color(white: 0.55) : Color(white: 0.85)), style: StrokeStyle(lineWidth: 1, dash: wert == 0.5 ? [5, 4] : []))
                ctx.draw(Text("\(Int(wert * 100))").font(.system(size: 11)).foregroundColor(Color(white: 0.4)), at: CGPoint(x: links - 8, y: y(wert)), anchor: .trailing)
            }
            var letzteMarke = -CGFloat.infinity
            for i in von...bis where i == von || Rundenfolge.runde(i).round == 1 {
                guard x(i) - letzteMarke > 34 else { continue }
                letzteMarke = x(i)
                ctx.draw(Text(Rundenfolge.runde(i).text).font(.system(size: 11)).foregroundColor(Color(white: 0.4)), at: CGPoint(x: x(i), y: g.height - 6), anchor: .center)
            }
            var weg = Path()
            for (n, p) in l.enumerated() {
                let punkt = CGPoint(x: x(p.index), y: y(p.top4!))
                if n == 0 { weg.move(to: punkt) } else { weg.addLine(to: punkt) }
            }
            ctx.stroke(weg, with: .color(OverlayStil().blau), style: StrokeStyle(lineWidth: 3, lineCap: .round, lineJoin: .round))
            for p in l {
                let r: CGFloat = p.gewonnen == nil ? 3 : 6
                let kreis = Path(ellipseIn: CGRect(x: x(p.index) - r, y: y(p.top4!) - r, width: 2 * r, height: 2 * r))
                ctx.fill(kreis, with: .color(p.gewonnen.map { $0 ? OverlayStil().gruen : OverlayStil().rot } ?? OverlayStil().blau))
                if p.gewonnen != nil { ctx.stroke(kreis, with: .color(.white), lineWidth: 1.5) }
            }
        }
        .accessibilityLabel("Top 4")
        .accessibilityValue(punkte.compactMap { p in p.top4.map { "\(p.runde) \(PrognoseTexte.prozent($0, sprache))" } }.joined(separator: ", "))
    }
}

struct PartieChancen: View {
    let punkte: [PrognosePunkt]
    let sprache: Sprache
    var hoehe: CGFloat = 170

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("Top 4").font(.system(size: 15, weight: .bold))
            PrognoseKurve(punkte: punkte, sprache: sprache).frame(height: hoehe)
            ForEach(Array(PrognoseAuswertung.wendepunkte(punkte).enumerated()), id: \.offset) { _, w in
                HStack(spacing: 7) {
                    Image(systemName: w.nach > w.von ? "arrow.up" : "arrow.down").font(.system(size: 12, weight: .heavy))
                        .foregroundStyle(w.nach > w.von ? OverlayStil().gruen : OverlayStil().rot).frame(width: 14)
                    Text(PrognoseTexte.wendepunkt(w, sprache)).font(.system(size: 14, weight: .medium)).fixedSize(horizontal: false, vertical: true)
                }
            }
        }
    }
}

struct LobbyTafel: View {
    let spieler: [PrognoseSpieler]
    let sprache: Sprache

    private static let breiten: [CGFloat] = [220, 56, 56, 170, 76, 76, 180]

    private var gereiht: [PrognoseSpieler] {
        spieler.sorted { a, b in (a.hp ?? -1) != (b.hp ?? -1) ? (a.hp ?? -1) > (b.hp ?? -1) : a.id < b.id }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            zeile([L("Spieler", "Player", sprache), "HP", "Level"], L("Stärke", "Strength", sprache), ["Top 4", L("Platz 1", "1st", sprache), L("Raus im nächsten Kampf", "Out next fight", sprache)])
                .font(.system(size: 12, weight: .semibold)).foregroundStyle(.secondary)
            ForEach(gereiht) { p in
                HStack(spacing: 0) {
                    spalte(0) { Text(p.ich ? L("Du", "You", sprache) : p.name).lineLimit(1) }
                    spalte(1) { Text(p.hp.map(String.init) ?? "").monospacedDigit() }
                    spalte(2) { Text(p.level.map(String.init) ?? "").monospacedDigit() }
                    spalte(3) {
                        if p.lebt {
                            let anteil = 1 / (1 + exp(-p.staerke))
                            ChancenBalken(anteil: anteil, farbe: chancenFarbe(anteil), hoehe: 9).padding(.trailing, 24)
                        }
                    }
                    spalte(4) { Text(p.top4.map { PrognoseTexte.prozent($0, sprache) } ?? "").monospacedDigit() }
                    spalte(5) { Text(p.sieg.map { PrognoseTexte.prozent($0, sprache) } ?? "").monospacedDigit() }
                    spalte(6) { Text(p.tod.map { PrognoseTexte.prozent($0, sprache) } ?? "").monospacedDigit() }
                }
                .font(.system(size: 14, weight: p.ich ? .bold : .medium))
                .foregroundStyle(p.lebt ? tinte : Color(white: 0.55))
                .frame(height: 30)
                .background(p.ich ? Color(red: 0.87, green: 0.92, blue: 1) : .clear, in: RoundedRectangle(cornerRadius: 7))
            }
        }
    }

    private func spalte<V: View>(_ i: Int, @ViewBuilder _ inhalt: () -> V) -> some View {
        inhalt().padding(.leading, i == 0 ? 10 : 0).frame(width: Self.breiten[i], alignment: .leading)
    }

    private func zeile(_ links: [String], _ staerke: String, _ rechts: [String]) -> some View {
        HStack(spacing: 0) {
            ForEach(Array((links + [staerke] + rechts).enumerated()), id: \.offset) { i, t in
                spalte(i) { Text(t).lineLimit(1) }
            }
        }
        .frame(height: 24)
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
        VStack(alignment: .leading, spacing: 18) {
            Text(PrognoseTexte.reiter(s)).font(.system(size: 26, weight: .bold))
            if PrognoseKurve.hat(punkte) {
                VStack(alignment: .leading, spacing: 8) {
                    Text(laufend ? L("Top 4 in dieser Partie", "Top 4 in this match", s) : L("Top 4 in der letzten Partie", "Top 4 in your last match", s))
                        .font(.system(size: 15, weight: .bold))
                    PrognoseKurve(punkte: punkte ?? [], sprache: s).frame(height: 230)
                }
            } else {
                Text(PrognoseTexte.leer(s)).font(.system(size: 15)).foregroundStyle(.secondary)
            }
            if laufend, let lobby = z.prognose?.lobby, !lobby.isEmpty { LobbyTafel(spieler: lobby, sprache: s) }
            if treffer.gesamt >= PrognoseAuswertung.trefferAb {
                Text(PrognoseTexte.treffer(treffer.richtig, treffer.gesamt, s)).font(.system(size: 14, weight: .semibold))
            }
            Spacer(minLength: 0)
        }
        .padding(24)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
    }
}
