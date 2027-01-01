import AppKit
import SwiftUI

enum ZugTeil: String { case chancen = "Chancen", augment = "Augment", warten = "Warten", kaufen = "Kaufen", stellen = "Stellen", verkaufen = "Verkaufen", bauen = "Bauen", gold = "Gold", vorschau = "Vorschau", hinweis = "Hinweis", naechster = "Naechster" }

struct ZugLage {
    var chance: Prognose? = nil
    var kampf: PrognoseGegner? = nil
    var augments: [AugmentUrteil] = []
    var gesicht: (PrognoseGegner) -> UnitInfo? = { _ in nil }

    @MainActor static func von(_ z: Zustand) -> ZugLage {
        let chance = z.prognose
        let karte = z.stellung.karte, sichtungen = z.sichtungen
        return ZugLage(chance: chance, kampf: chance.flatMap { $0.runde == z.runde ? $0.kampf : nil }, augments: z.augmentWahl) { g in
            if g.name.isEmpty { return nil }
            func gleich(_ name: String?) -> Bool { name?.caseInsensitiveCompare(g.name) == .orderedSame }
            let rivale = karte?.rivalen.first { gleich($0.name) }
            let unit = (rivale?.traeger ?? rivale?.staerkste.first)?.unit
                ?? sichtungen.last { gleich($0.gegner) }?.units.filter(\.gegner).min { $0.sterne > $1.sterne }?.unit
            return unit.flatMap { Daten.unitOderStart($0) }
        }
    }

    func spieler(_ g: PrognoseGegner) -> Int { chance?.lobby.first { $0.id != 0 && $0.name == g.name }?.id ?? -1 }
}

enum ZugTexte {
    static func teile(_ plan: Zugplan, _ lage: ZugLage) -> [ZugTeil] {
        let kampf = lage.kampf != nil
        var aus: [ZugTeil] = []
        if kampf || lage.chance?.top4 != nil { aus.append(.chancen) }
        if !lage.augments.isEmpty { aus.append(.augment) }
        if plan.warten != nil { aus.append(.warten) }
        if !plan.kaeufe.isEmpty { aus.append(.kaufen) }
        if !kampf && plan.warten == nil && !stellen(plan).isEmpty { aus.append(.stellen) }
        if !plan.verkaeufe.isEmpty { aus.append(.verkaufen) }
        if plan.bau != nil || !kampf && plan.warten == nil && plan.halten != nil { aus.append(.bauen) }
        if plan.warten == nil { aus.append(.gold) }
        if !(plan.naechste ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { aus.append(.vorschau) }
        if !(plan.hinweis ?? "").trimmingCharacters(in: .whitespacesAndNewlines).isEmpty { aus.append(.hinweis) }
        if !kampf && !naechste(lage.chance).isEmpty { aus.append(.naechster) }
        return aus
    }

    static func stellen(_ plan: Zugplan) -> [ZugStellen] { plan.stellen.filter { !$0.ausShop } }

    static func feldplatz(_ plan: Zugplan, _ kauf: ZugKauf) -> ZugStellen? { plan.stellen.first { $0.ausShop && $0.unit.bild == kauf.unit.bild } }

    static func naechste(_ p: Prognose?) -> [PrognoseGegner] {
        guard let p else { return [] }
        if !p.zufall && !p.gegner.isEmpty { return Array(p.gegner.prefix(3)) }
        return p.chance.map { [PrognoseGegner(name: "", chance: $0)] } ?? []
    }

    static func ort(_ row: Int, _ col: Int, _ s: Sprache) -> String {
        let reihe = switch row {
        case 0: L("vorne", "front", s)
        case 1: L("zweite Reihe", "second row", s)
        case 2: L("dritte Reihe", "third row", s)
        default: L("hinten", "back", s)
        }
        let seite = col <= 1 ? L("links", "left", s) : col >= 5 ? L("rechts", "right", s) : L("Mitte", "middle", s)
        return "\(reihe) \(seite)"
    }

    static func gold(_ g: ZugGold, _ s: Sprache) -> (wort: String, zahl: String?) {
        let level = g.level ?? g.zahl
        return switch g.art {
        case .sparen: (L("Sparen", "Save", s), "\(g.zahl)")
        case .xp: (L("XP kaufen", "Buy XP", s), "\(g.zahl)×")
        case .level: ("Level \(level)", nil)
        case .rollen: (L("Rollen bis \(g.zahl)", "Roll to \(g.zahl)", s), nil)
        case .levelRollen: (L("Level \(level), rollen bis \(g.zahl)", "Level \(level), roll to \(g.zahl)", s), nil)
        }
    }

    static func goldMarke(_ g: ZugGold, _ s: Sprache) -> String {
        let (wort, zahl) = gold(g, s)
        return zahl.map { "\(wort) \($0)" } ?? wort
    }

    static func dann(_ g: ZugGold, _ s: Sprache) -> String? {
        guard g.art == .sparen, let d = g.dann else { return nil }
        return L("dann Level \(d.level) bei \(d.bei.text)", "then level \(d.level) at \(d.bei.text)", s)
    }

    static func erloes(_ plan: Zugplan, _ s: Sprache) -> String? {
        let plus = plan.verkaeufe.reduce(0) { $0 + $1.gold }
        guard let danach = plan.nachVerkauf, plus > 0 else { return nil }
        return L("+\(plus) Gold, dann \(danach)", "+\(plus) gold, then \(danach)", s)
    }

    static func rollziel(_ g: ZugGold, _ s: Sprache) -> String? {
        guard g.art == .rollen || g.art == .levelRollen, let u = g.bis else { return nil }
        let name = "\(u.name) \(sterne(g.bisSterne))".trimmingCharacters(in: .whitespaces)
        return L("für \(name)", "for \(name)", s)
    }

    static func sterne(_ n: Int) -> String { n >= 2 ? String(repeating: "★", count: min(n, 3)) : "" }

    static func anzahl(_ k: ZugKauf) -> String? { k.plaetze.count > 1 ? "\(k.plaetze.count)×" : nil }

    static func augment(_ wahl: [AugmentUrteil], _ s: Sprache) -> String {
        wahl.first { $0.punkte >= 1.5 }.map { L("Nimm \($0.karte.info.name)", "Take \($0.karte.info.name)", s) } ?? L("Neu rollen", "Reroll", s)
    }

    static func kaufwort(_ kampf: Bool, _ s: Sprache) -> String { kampf ? L("Dann kaufen", "Buy next", s) : L("Kaufen", "Buy", s) }
    static func stellwort(_ s: Sprache) -> String { L("Stellen", "Place", s) }
    static func fuer(_ s: Sprache) -> String { L("für", "for", s) }
    static func verkaufwort(_ s: Sprache) -> String { L("Verkaufen", "Sell", s) }

    static let verkaufsreihe = 4

    static func verkaufsgruppen(_ plan: Zugplan) -> [(unit: UnitInfo, zahl: Int)] {
        var aus: [(unit: UnitInfo, zahl: Int)] = []
        for v in plan.verkaeufe {
            if let i = aus.firstIndex(where: { $0.unit.bild == v.unit.bild }) { aus[i].zahl += 1 } else { aus.append((v.unit, 1)) }
        }
        return aus
    }

    static func verkaufsname(_ unit: UnitInfo, _ zahl: Int, _ gruppen: Int) -> String { (gruppen <= 3 ? unit.name : "") + (zahl > 1 ? " \(zahl)×" : "") }

    static func bauwort(_ plan: Zugplan, _ s: Sprache) -> String { plan.bau == nil ? L("Aufheben", "Hold", s) : L("Bauen", "Build", s) }
    static func fehlt(_ teil: String, _ s: Sprache) -> String { L("\(teil) fehlt noch", "\(teil) still missing", s) }
    static func vorschauwort(_ s: Sprache) -> String { L("Nächste Runde", "Next round", s) }
    static func erster(_ s: Sprache) -> String { L("Platz 1", "First", s) }
    static func gegen(_ name: String, _ s: Sprache) -> String { L("gegen \(name)", "against \(name)", s) }
    static func naechsterkampf(_ s: Sprache) -> String { L("Nächster Kampf", "Next fight", s) }
    static func andere(_ s: Sprache) -> String { L("Andere Wege", "Other paths", s) }
    static func festlegen(_ fest: Bool, _ s: Sprache) -> String { fest ? L("Klick löst", "Click to release", s) : L("Klick legt fest", "Click to lock", s) }
    static func wegkopf(_ w: GoldenerWeg, _ s: Sprache) -> String { w.offen ? L("Erst stärkstes Board", "Strongest board first", s) : w.comp }

    static func wegart(_ art: GoldArt, _ s: Sprache) -> String {
        switch art {
        case .rollen, .levelRollen: L("Rollen", "Roll", s)
        case .level: L("Leveln", "Level up", s)
        case .xp: "XP"
        case .sparen: L("Sparen", "Save", s)
        }
    }

    static func jetzt(_ schritte: [WegSchritt]) -> Int {
        schritte.firstIndex { $0.stand == .jetzt } ?? schritte.filter { $0.stand == .fertig }.count - 1
    }

    static func mitBildern(_ schritte: [WegSchritt], _ index: Int, senkrecht: Bool) -> Bool { !senkrecht || index >= jetzt(schritte) }

    static func spieler(_ index: Int, _ name: String, _ s: Sprache) -> String {
        index == 0 ? L("Du", "You", s) : !name.isEmpty ? name : L("Spieler \(index + 1)", "Player \(index + 1)", s)
    }
}

@MainActor struct ZugKarte: View {
    static let tafel: CGFloat = 380, balkenbreite: CGFloat = 30, luecke: CGFloat = 14, rand: CGFloat = 24
    static let innen = tafel - 2 * rand

    static func breite(_ lage: ZugLage, _ f: CGFloat) -> CGFloat { (lage.chance?.top4 == nil ? tafel : tafel + balkenbreite + luecke) * f }

    let plan: Zugplan
    let lage: ZugLage
    let breite: CGFloat
    let f: CGFloat
    let schmal: Bool
    let sprache: Sprache
    let stil: OverlayStil

    private var hauptfarbe: Color { stil.hell ? .white : ZugFarben.tinte }
    private var grund: Color { Color.white.opacity(stil.deckkraft) }
    private var kampf: Bool { lage.kampf != nil }
    private var innen: CGFloat { Self.innen * f }

    var body: some View {
        if schmal {
            leiste
        } else {
            Passend(breite) { voll }
        }
    }

    private func wort(_ t: String, _ groesse: CGFloat, _ farbe: Color, _ staerke: ZugStaerke = .fett) -> Text { ZugStil.wort(t, groesse * f, farbe, staerke) }
    private func gross(_ t: String, _ groesse: CGFloat, _ farbe: Color) -> some View { ZugStil.gross(t, groesse * f, farbe).lineLimit(1) }
    private func bild(_ u: UnitInfo, _ groesse: CGFloat) -> some View { ZugStil.portraet(u, groesse * f, 8 * f) }
    private func pfeil(_ farbe: Color) -> some View { ZugStil.zeichen(ZugSymbole.pfeil, 16 * f, farbe).padding(.horizontal, 5 * f) }

    private var voll: some View {
        let teile = ZugTexte.teile(plan, lage)
        let tafel = VStack(spacing: 0) {
            ForEach(Array(teile.enumerated()), id: \.element) { i, teil in
                sektion(teil, ecken(i, teile.count))
            }
        }.frame(width: Self.tafel * f)
        return Group {
            if let top4 = lage.chance?.top4 {
                HStack(alignment: .top, spacing: Self.luecke * f) {
                    balken(top4)
                    tafel
                }.fixedSize(horizontal: false, vertical: true)
            } else {
                tafel
            }
        }
    }

    private func ecken(_ i: Int, _ n: Int) -> UnevenRoundedRectangle {
        let oben = i == 0 ? 12 * f : 0, unten = i == n - 1 ? 12 * f : 0
        return UnevenRoundedRectangle(topLeadingRadius: oben, bottomLeadingRadius: unten, bottomTrailingRadius: unten, topTrailingRadius: oben, style: .circular)
    }

    private func balken(_ top4: Double) -> some View {
        let v = min(max(top4, 0.08), 1)
        return GeometryReader { g in
            VStack(spacing: 0) {
                Spacer(minLength: 0)
                Text(verbatim: "\(PrognoseAuswertung.punkte(top4))").font(ZugStil.normal(17 * f)).foregroundColor(ZugFarben.tinte).monospacedDigit()
                    .padding(.top, 3 * f)
                    .frame(maxWidth: .infinity, alignment: .top)
                    .frame(height: g.size.height * v, alignment: .top)
                    .background(Color.white, in: UnevenRoundedRectangle(bottomLeadingRadius: 6 * f, bottomTrailingRadius: 6 * f))
                    .clipped()
            }
        }
        .padding(2 * f)
        .background(ZugFarben.dunkel, in: RoundedRectangle(cornerRadius: 8 * f))
        .overlay(RoundedRectangle(cornerRadius: 8 * f).strokeBorder(Color.white, lineWidth: 2 * f))
        .frame(width: Self.balkenbreite * f)
    }

    @ViewBuilder private func sektion(_ teil: ZugTeil, _ form: UnevenRoundedRectangle) -> some View {
        switch teil {
        case .chancen: weiss(form, oben: 18, unten: 14) { if kampf { kampfkopf } else { chancenkopf } }
        case .augment: farbig(form, ZugFarben.violett, 56) { augment }
        case .warten: farbig(form, ZugFarben.violett, 70) { warten }
        case .kaufen: farbig(form, ZugFarben.gelb, kampf ? 108 : 138) { kaufen }
        case .stellen: stellen(form)
        case .verkaufen: farbig(form, ZugFarben.pink, 70) { verkaufen }
        case .bauen: farbig(form, ZugFarben.aqua, 70) { zeile(gross(ZugTexte.bauwort(plan, sprache), 28, ZugFarben.tinte), bauweg(40)) }
        case .gold: farbig(form, ZugFarben.violett, 70) { gold }
        case .vorschau: weiss(form, oben: 10, unten: 10) { vorschau.fixedSize(horizontal: false, vertical: true) }
        case .hinweis: weiss(form, oben: 10, unten: 10) { hinweis.fixedSize(horizontal: false, vertical: true) }
        case .naechster: weiss(form, oben: 14, unten: 18) { naechste }
        }
    }

    private func weiss<V: View>(_ form: UnevenRoundedRectangle, oben: CGFloat, unten: CGFloat, @ViewBuilder _ inhalt: () -> V) -> some View {
        inhalt().modifier(Lesbar(stil: stil))
            .frame(width: innen, alignment: .leading)
            .padding(.horizontal, Self.rand * f).padding(.top, oben * f).padding(.bottom, unten * f)
            .background(grund, in: form)
    }

    private func farbig<V: View>(_ form: UnevenRoundedRectangle, _ farbe: Color, _ hoehe: CGFloat, @ViewBuilder _ inhalt: () -> V) -> some View {
        inhalt()
            .frame(width: innen, alignment: .leading)
            .padding(.horizontal, Self.rand * f).padding(.vertical, 8 * f)
            .frame(minHeight: hoehe * f)
            .background(farbe, in: form)
    }

    private func zeile<A: View, B: View>(_ links: A, _ rechts: B, breite: CGFloat? = nil, ausrichtung: VerticalAlignment = .center) -> some View {
        let b = breite ?? innen
        return Passend(b) {
            HStack(alignment: ausrichtung, spacing: 0) {
                links
                Spacer(minLength: 12 * f)
                rechts
            }.frame(minWidth: b)
        }
    }

    private func zahlenzeile(_ zahl: String, _ groesse: CGFloat, _ wort: String) -> Text {
        ZugStil.gross(zahl, groesse * f, hauptfarbe) + self.wort(" " + wort, 19, hauptfarbe, .halb)
    }

    private var chancenkopf: some View {
        let p = lage.chance!
        let links = zahlenzeile(PrognoseTexte.prozent(p.top4!, sprache), 46, "Top 4").lineLimit(1)
        return Group {
            if let sieg = p.sieg {
                zeile(links, zahlenzeile(PrognoseTexte.prozent(sieg, sprache), 27, ZugTexte.erster(sprache)).lineLimit(1), ausrichtung: .firstTextBaseline)
            } else {
                Passend(innen) { links }
            }
        }
    }

    private var kampfkopf: some View {
        let k = lage.kampf!
        let name = ZugTexte.spieler(lage.spieler(k), k.name, sprache)
        return VStack(alignment: .leading, spacing: 0) {
            Passend(innen) { zahlenzeile(PrognoseTexte.prozent(k.chance, sprache), 48, ZugTexte.gegen(name, sprache)).lineLimit(1) }
            if let p = lage.chance, let jetzt = p.top4, let sieg = p.beiSieg, let niederlage = p.beiNiederlage {
                gabel(jetzt, sieg, niederlage)
            }
        }
    }

    private func gabel(_ jetzt: Double, _ sieg: Double, _ niederlage: Double) -> some View {
        Gabelung(jetzt: jetzt, sieg: sieg, niederlage: niederlage, sprache: sprache, farbe: hauptfarbe, ast: stil.hell ? .white : ZugFarben.violett)
            .scaleEffect(f, anchor: .topLeading)
            .frame(width: 332 * f, height: 172 * f, alignment: .topLeading)
    }

    private var augmentstern: some View { ZugStil.zeichen(ZugSymbole.stern, (schmal ? 18 : 22) * f, .white) }

    private var augment: some View {
        HStack(spacing: 10 * f) {
            augmentstern
            wort(ZugTexte.augment(lage.augments, sprache), 22, .white).lineLimit(1).truncationMode(.tail)
        }
    }

    private func kaufbild(_ kauf: ZugKauf, _ groesse: CGFloat) -> some View {
        bild(kauf.unit, groesse).overlay(alignment: .topTrailing) {
            if let anzahl = ZugTexte.anzahl(kauf) {
                wort(anzahl, groesse > 40 ? 15 : 12, .white).fixedSize()
                    .padding(.horizontal, 5 * f)
                    .background(ZugFarben.tinte, in: RoundedRectangle(cornerRadius: 6 * f))
                    .offset(x: 5 * f, y: -5 * f)
            }
        }
    }

    private var kaufen: some View {
        let groesse: CGFloat = kampf ? 56 : plan.kaeufe.count > 3 ? 58 : 76
        let karten = HStack(alignment: .top, spacing: 12 * f) {
            ForEach(plan.kaeufe, id: \.self) { kauf in
                VStack(spacing: 0) {
                    kaufbild(kauf, groesse)
                    wort(kauf.unit.name, 18, ZugFarben.tinte).lineLimit(1)
                    if !ZugTexte.sterne(kauf.sterne).isEmpty { wort(ZugTexte.sterne(kauf.sterne), 14, ZugFarben.tinte) }
                    if !kampf, let feld = ZugTexte.feldplatz(plan, kauf) {
                        wort(ZugTexte.ort(feld.row, feld.col, sprache), 13, ZugFarben.tinte, .halb).lineLimit(1)
                    }
                }.frame(minWidth: groesse * f)
            }
        }
        let schrift: CGFloat = kampf ? (sprache == .en ? 28 : 22) : (sprache == .en ? 44 : 32)
        let titel = gross(ZugTexte.kaufwort(kampf, sprache), schrift, ZugFarben.tinte)
        let rest = innen - ZugStil.mass(titel).width - 12 * f
        return HStack(spacing: 0) {
            titel
            Spacer(minLength: 12 * f)
            Passend(rest) { karten }
        }
    }

    private func stellen(_ form: UnevenRoundedRectangle) -> some View {
        let titel = gross(ZugTexte.stellwort(sprache), sprache == .en ? 28 : 24, hauptfarbe)
        let rest = innen - ZugStil.mass(titel).width - 12 * f
        return HStack(spacing: 0) {
            titel
            Spacer(minLength: 12 * f)
            VStack(alignment: .trailing, spacing: 8 * f) {
                ForEach(ZugTexte.stellen(plan), id: \.self) { s in
                    Passend(rest) {
                        HStack(spacing: 0) {
                            bild(s.unit, 42)
                            VStack(alignment: .leading, spacing: 0) {
                                wort(s.unit.name, 20, hauptfarbe).lineLimit(1)
                                wort(ZugTexte.ort(s.row, s.col, sprache), 15, hauptfarbe, .halb).lineLimit(1)
                            }.padding(.leading, 10 * f)
                            if let weg = s.statt {
                                wort(ZugTexte.fuer(sprache), 15, hauptfarbe, .halb).padding(.leading, 10 * f).padding(.trailing, 6 * f)
                                bild(weg, 30)
                            }
                        }
                    }
                }
            }
        }
        .modifier(Lesbar(stil: stil))
        .frame(width: innen)
        .padding(.horizontal, Self.rand * f).padding(.vertical, 12 * f)
        .background(grund, in: form)
        .overlay(form.strokeBorder(ZugFarben.gelb, lineWidth: 4 * f))
    }

    private var warten: some View {
        zeile(gross(plan.warten!.titel, 28, .white), wort(plan.warten!.text, 18, .white, .halb).lineLimit(1))
    }

    private var verkaufen: some View {
        zeile(VStack(alignment: .leading, spacing: 0) {
            gross(ZugTexte.verkaufwort(sprache), 28, ZugFarben.tinte)
            if let erloes = ZugTexte.erloes(plan, sprache) { wort(erloes, 17, ZugFarben.tinte).lineLimit(1) }
        }, VStack(alignment: .leading, spacing: 6 * f) {
            let gruppen = ZugTexte.verkaufsgruppen(plan)
            ForEach(Array(stride(from: 0, to: gruppen.count, by: ZugTexte.verkaufsreihe)), id: \.self) { von in
                HStack(alignment: .top, spacing: 10 * f) {
                    ForEach(gruppen[von..<min(von + ZugTexte.verkaufsreihe, gruppen.count)], id: \.unit.bild) { g in
                        let name = ZugTexte.verkaufsname(g.unit, g.zahl, gruppen.count)
                        VStack(spacing: 0) {
                            bild(g.unit, gruppen.count > 3 ? 42 : 46)
                            if !name.isEmpty { wort(name, 15, ZugFarben.tinte).lineLimit(1) }
                        }
                    }
                }
            }
        })
    }

    @ViewBuilder private func bauweg(_ groesse: CGFloat) -> some View {
        if let bau = plan.bau {
            HStack(spacing: 0) {
                HStack(spacing: 6 * f) {
                    ForEach(Array(bau.teile.enumerated()), id: \.offset) { _, t in ZugStil.bild(t, groesse * f, 8 * f).help(ItemBuch.name(t)) }
                }
                if !bau.teile.isEmpty { pfeil(ZugFarben.tinte) }
                ZugStil.bild(bau.item.bild, groesse * f, 8 * f).help(bau.item.name)
                pfeil(ZugFarben.tinte)
                bild(bau.traeger, groesse)
            }
        } else if let halten = plan.halten {
            HStack(spacing: 0) {
                ZugStil.bild(halten.habe, groesse * f, 8 * f).help(ItemBuch.name(halten.habe))
                ZugStil.bild(halten.fehlt, groesse * f, 8 * f).opacity(0.38)
                    .overlay { RoundedRectangle(cornerRadius: 8 * f).strokeBorder(ZugFarben.tinte, style: StrokeStyle(lineWidth: 3 * f, dash: [6 * f, 4.5 * f])) }
                    .help(ZugTexte.fehlt(ItemBuch.name(halten.fehlt), sprache))
                    .padding(.leading, 6 * f)
                pfeil(ZugFarben.tinte)
                ZugStil.bild(halten.item.bild, groesse * f, 8 * f).help(halten.item.name)
                pfeil(ZugFarben.tinte)
                bild(halten.traeger, groesse)
            }
        }
    }

    @ViewBuilder private var gold: some View {
        let (w, zahl) = ZugTexte.gold(plan.gold, sprache)
        if let dann = ZugTexte.dann(plan.gold, sprache), let zahl {
            zeile(gross("\(w) \(zahl)", 28, .white), wort(dann, 17, .white, .halb).lineLimit(1))
        } else {
            zeile(gross(w, 28, .white), Group {
                if let zahl {
                    gross(zahl, 36, .white)
                } else if let ziel = ZugTexte.rollziel(plan.gold, sprache), let bis = plan.gold.bis {
                    HStack(spacing: 8 * f) {
                        wort(ziel, 17, .white, .halb).lineLimit(1)
                        bild(bis, 36)
                    }
                }
            })
        }
    }

    private var vorschau: some View {
        VStack(alignment: .leading, spacing: 0) {
            wort(ZugTexte.vorschauwort(sprache), 15, hauptfarbe)
            wort(plan.naechste ?? "", 17, hauptfarbe, .halb)
        }
    }

    private var hinweis: some View {
        wort(plan.hinweis ?? "", 17, hauptfarbe, .halb).help(plan.hinweis ?? "")
    }

    @ViewBuilder private func gesicht(_ g: PrognoseGegner, _ groesse: CGFloat) -> some View {
        let name = ZugTexte.spieler(lage.spieler(g), g.name, sprache)
        if let u = lage.gesicht(g) {
            ZugStil.bild(u.bild, groesse * f, 8 * f).help(name)
        } else {
            wort(g.name.isEmpty ? "\(lage.spieler(g) + 1)" : String(g.name.prefix(1)).uppercased(), groesse * 0.45, .white)
                .frame(width: groesse * f, height: groesse * f)
                .background(ZugFarben.dunkel, in: RoundedRectangle(cornerRadius: 8 * f))
                .help(name)
        }
    }

    private var naechste: some View {
        let gegner = ZugTexte.naechste(lage.chance)
        return VStack(alignment: .leading, spacing: 8 * f) {
            wort(ZugTexte.naechsterkampf(sprache), 18, hauptfarbe)
            Passend(innen) {
                HStack(spacing: 28 * f) {
                    ForEach(Array(gegner.enumerated()), id: \.offset) { _, g in
                        HStack(spacing: 8 * f) {
                            if g.name.isEmpty { wort(PrognoseTexte.zufaellig(sprache), 18, hauptfarbe, .halb) } else { gesicht(g, 42) }
                            wort(PrognoseTexte.prozent(g.chance, sprache), 21, hauptfarbe)
                        }
                    }
                }
            }
        }
    }

    private func stueck<V: View>(_ farbe: Color, rand: Color? = nil, @ViewBuilder _ inhalt: () -> V) -> some View {
        inhalt()
            .padding(.horizontal, (rand == nil ? 10 : 13) * f)
            .frame(height: 46 * f)
            .background(farbe, in: RoundedRectangle(cornerRadius: 8 * f))
            .overlay { if let rand { RoundedRectangle(cornerRadius: 8 * f).strokeBorder(rand, lineWidth: 3 * f) } }
    }

    private var leiste: some View {
        FlowLayout(spacing: 4 * f, lineSpacing: 4 * f) {
            ForEach(ZugTexte.teile(plan, lage), id: \.self) { teil in
                switch teil {
                case .chancen:
                    stueck(grund) {
                        Group {
                            if let k = lage.kampf {
                                zahlenzeile(PrognoseTexte.prozent(k.chance, sprache), 24, ZugTexte.gegen(ZugTexte.spieler(lage.spieler(k), k.name, sprache), sprache))
                            } else {
                                zahlenzeile(PrognoseTexte.prozent(lage.chance?.top4 ?? 0, sprache), 24, "Top 4")
                            }
                        }.lineLimit(1).modifier(Lesbar(stil: stil))
                    }
                case .augment:
                    stueck(ZugFarben.violett) {
                        HStack(spacing: 10 * f) {
                            augmentstern
                            wort(ZugTexte.augment(lage.augments, sprache), 17, .white).lineLimit(1)
                        }
                    }
                case .warten:
                    stueck(ZugFarben.violett) {
                        HStack(spacing: 6 * f) {
                            gross(plan.warten!.titel, 18, .white)
                            wort(plan.warten!.text, 14, .white, .halb).lineLimit(1)
                        }
                    }
                case .kaufen:
                    stueck(ZugFarben.gelb) {
                        HStack(spacing: 6 * f) {
                            gross(ZugTexte.kaufwort(kampf, sprache), 18, ZugFarben.tinte)
                            ForEach(plan.kaeufe, id: \.self) { kaufbild($0, 32) }
                        }
                    }
                case .stellen:
                    stueck(grund, rand: ZugFarben.gelb) {
                        HStack(spacing: 6 * f) {
                            wort(ZugTexte.stellwort(sprache), 16, hauptfarbe)
                            ForEach(ZugTexte.stellen(plan), id: \.self) { s in
                                HStack(spacing: 0) {
                                    bild(s.unit, 30)
                                    wort(" " + ZugTexte.ort(s.row, s.col, sprache), 13, hauptfarbe, .halb)
                                }
                            }
                        }.modifier(Lesbar(stil: stil))
                    }
                case .verkaufen:
                    stueck(ZugFarben.pink) {
                        HStack(spacing: 6 * f) {
                            gross(ZugTexte.verkaufwort(sprache), 18, ZugFarben.tinte)
                            ForEach(plan.verkaeufe, id: \.self) { bild($0.unit, 30) }
                        }
                    }
                case .bauen:
                    stueck(ZugFarben.aqua) {
                        HStack(spacing: 6 * f) {
                            gross(ZugTexte.bauwort(plan, sprache), 18, ZugFarben.tinte)
                            bauweg(28)
                        }
                    }
                case .gold:
                    stueck(ZugFarben.violett) { gross(ZugTexte.goldMarke(plan.gold, sprache), 18, .white) }
                case .vorschau:
                    EmptyView()
                case .hinweis:
                    stueck(grund) { hinweis.lineLimit(1).truncationMode(.tail).frame(maxWidth: 260 * f).modifier(Lesbar(stil: stil)) }
                case .naechster:
                    EmptyView()
                }
            }
        }
        .frame(maxWidth: breite, alignment: .leading)
    }
}

struct Gabelung: View {
    let jetzt, sieg, niederlage: Double
    let sprache: Sprache
    let farbe, ast: Color

    var body: some View {
        ZStack(alignment: .topLeading) {
            Path { p in
                p.move(to: CGPoint(x: 0, y: 90))
                p.addLine(to: CGPoint(x: 92, y: 90))
            }.stroke(farbe, lineWidth: 4)
            Path { p in
                p.move(to: CGPoint(x: 92, y: 90))
                p.addCurve(to: CGPoint(x: 240, y: 36), control1: CGPoint(x: 158, y: 90), control2: CGPoint(x: 162, y: 36))
            }.stroke(ast, lineWidth: 4)
            Path { p in
                p.move(to: CGPoint(x: 92, y: 90))
                p.addCurve(to: CGPoint(x: 240, y: 142), control1: CGPoint(x: 158, y: 90), control2: CGPoint(x: 162, y: 142))
            }.stroke(ZugFarben.pink, lineWidth: 4)
            Circle().fill(farbe).frame(width: 14, height: 14).offset(x: 85, y: 83)
            ZugStil.wort("Top 4  \(PrognoseTexte.prozent(jetzt, sprache))", 18, farbe, .halb).fixedSize().offset(x: 0, y: 58)
            ZugStil.gross(PrognoseTexte.prozent(sieg, sprache), 28, farbe).fixedSize().offset(x: 256, y: 6)
            ZugStil.wort(L("Sieg", "Win", sprache), 18, farbe, .halb).fixedSize().offset(x: 256, y: 46)
            ZugStil.gross(PrognoseTexte.prozent(niederlage, sprache), 28, farbe).fixedSize().offset(x: 256, y: 112)
            ZugStil.wort(L("Niederlage", "Loss", sprache), 18, farbe, .halb).fixedSize().offset(x: 256, y: 152)
        }
        .frame(width: 332, height: 172, alignment: .topLeading)
    }
}
