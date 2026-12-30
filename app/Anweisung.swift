import SwiftUI

let schriftBereich: ClosedRange<Double> = 0.75...2.0

struct OverlayStil {
    var deckkraft = 0.95
    var hell: Bool { deckkraft < 0.6 }
    var text: Color { hell ? .white : tinte }
    var zweit: Color { hell ? .white : Color(red: 0.36, green: 0.41, blue: 0.48) }
    let grau = Color(red: 0.36, green: 0.41, blue: 0.48)
    let gruen = Color(red: 0.10, green: 0.48, blue: 0.26)
    let rot = Color(red: 0.80, green: 0.05, blue: 0.10)
    let blau = Color(red: 0.11, green: 0.37, blue: 0.82)
    let orange = Color(red: 0.72, green: 0.29, blue: 0)
    let violett = Color(red: 0.29, green: 0.09, blue: 0.77)
    func schrift(_ farbe: Color) -> Color { hell ? .white : farbe }
}

private struct OverlayStilKey: EnvironmentKey { static let defaultValue = OverlayStil() }

extension EnvironmentValues {
    var overlayStil: OverlayStil {
        get { self[OverlayStilKey.self] }
        set { self[OverlayStilKey.self] = newValue }
    }
}

struct Lesbar: ViewModifier {
    let stil: OverlayStil
    func body(content: Content) -> some View {
        if stil.hell {
            content.shadow(color: .black.opacity(0.95), radius: 1.2).shadow(color: .black.opacity(0.7), radius: 3)
        } else { content }
    }
}

extension LiveAktion {
    var symbol: String {
        switch self {
        case .kaufen: "cart.fill"
        case .rollen: "arrow.triangle.2.circlepath"
        case .leveln: "arrow.up"
        case .halten: "hand.raised.fill"
        case .pivot: "arrow.triangle.branch"
        }
    }
}

struct Punkt<Inhalt: View>: View {
    let symbol: String
    let titel: String
    let farbe: Color
    let f: CGFloat
    @ViewBuilder let inhalt: Inhalt
    @Environment(\.overlayStil) private var stil

    var body: some View {
        VStack(alignment: .leading, spacing: 4 * f) {
            HStack(spacing: 5 * f) {
                Image(systemName: symbol).font(.system(size: 12 * f, weight: .bold))
                Text(titel).font(.system(size: 13 * f, weight: .bold))
            }
            .foregroundStyle(stil.schrift(farbe))
            .padding(.horizontal, stil.hell ? 7 * f : 0).padding(.vertical, stil.hell ? 2 * f : 0)
            .background(stil.hell ? farbe : .clear).clipShape(RoundedRectangle(cornerRadius: 5))
            inhalt
        }
    }
}

struct UnitMarke: View {
    let unit: UnitInfo
    var zusatz: String? = nil
    var rand: Color? = nil
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        HStack(spacing: 6 * f) {
            UnitBild(unit: unit, groesse: 34 * f)
                .overlay { if let rand { RoundedRectangle(cornerRadius: 7).strokeBorder(rand, lineWidth: 3) } }
            VStack(alignment: .leading, spacing: 0) {
                Text(unit.name).font(.system(size: 14.5 * f, weight: .bold)).lineLimit(1)
                if let zusatz { Text(zusatz).font(.system(size: 12 * f, weight: .medium)).foregroundStyle(stil.zweit).lineLimit(1) }
            }.modifier(Lesbar(stil: stil))
        }
    }
}

struct LiveFeedbackZeile: View {
    let comp: Comp
    let rat: LiveRat?
    let shopTreffer: [UnitInfo]
    let ocrStand: HudStand?
    let laedt: Bool
    let fehler: String?
    let modell: CoachModell
    let autoBeiRunde: Bool
    let schmal: Bool
    var sprache: Sprache = .de
    var fontSkala: CGFloat = 1.0
    var verfuegbareBreite: CGFloat = 650
    var sofortTipp: String? = nil
    var verkauf: [Verkauf] = []
    var gewechselt = false
    var itemRat: ItemRat? = nil
    var werkzeuge: [WerkzeugTipp] = []
    var itemLage: ItemLage? = nil
    var fehlt: [UnitInfo] = []
    var gesperrt: [FreischaltTipp] = []
    var serie: Serie? = nil
    var start: StartLage? = nil
    var rivalen: RivalenWarnung? = nil
    var liste: Einkaufsliste? = nil
    var augmentWahl: [AugmentUrteil] = []
    var augment: GewaehltesAugment? = nil
    var brett: BrettLage? = nil
    @Environment(\.overlayStil) private var stil

    private var itemsTipp: String? {
        guard let t = rat?.itemsTipp else { return nil }
        if let itemRat, let itemLage, ItemPlaner.ueberholt(t, rat: itemRat, lage: itemLage) { return nil }
        return t
    }

    private var pivotTaste: String { gewechselt ? L("⌃⌥P zurück", "⌃⌥P undo", sprache) : "⌃⌥P" }

    private var augmentSchritt: String? { AugmentPlaner.schritt(augmentWahl, sprache) }

    private var kopfFarbe: Color {
        if augmentSchritt != nil { return stil.violett }
        if let rat { return rat.aktion.farbe }
        return shopTreffer.isEmpty ? LiveAktion.halten.farbe : LiveAktion.kaufen.farbe
    }

    private var symbol: String {
        if augmentSchritt != nil { return "star.fill" }
        if laedt { return "sparkle" }
        return rat?.aktion.symbol ?? (shopTreffer.isEmpty ? "eye.fill" : LiveAktion.kaufen.symbol)
    }

    private var titel: String {
        if let augmentSchritt { return augmentSchritt }
        if laedt, rat == nil || sofortTipp != nil { return L("Prüfe…", "Checking…", sprache) }
        if let rat { return rat.schritt ?? rat.aktion.titel(fuer: sprache) }
        return shopTreffer.isEmpty ? "Live-Coach" : L("Im Shop", "In shop", sprache)
    }

    private var stand: String? {
        var t: [String] = []
        if let l = ocrStand?.level ?? rat?.level { t.append("Lv \(l)") }
        if let g = ocrStand?.gold ?? rat?.gold { t.append("\(g) \(L("Gold", "gold", sprache))") }
        if let h = rat?.hp { t.append("\(h) HP") }
        return t.isEmpty ? nil : t.joined(separator: " · ")
    }

    private var einkauf: Einkaufsliste { liste ?? Einkaufsliste.bilde(rat, shop: [], treffer: shopTreffer) }
    private var kaeufe: [UnitInfo] { einkauf.units }
    private var optionen: [StartOption] { StartPlaner.optionen(start, rat, ohne: kaeufe, comps: Daten.plan.comps) }
    private var freieKaeufe: [String] { einkauf.vomCoach ? Array((rat?.unzugeordneteKaeufe ?? []).prefix(3)) : [] }
    private var offen: [UnitInfo] { fehlt.filter { u in !gesperrt.contains { $0.unit.bild == u.bild } && !kaeufe.contains { $0.bild == u.bild } && !ablauf.contains { $0.art == .suchen && $0.unit?.bild == u.bild } } }
    private var ablauf: [AblaufSchritt] { rat.flatMap { laedt && sofortTipp != nil ? nil : Bildsprache.offen(Freischalt.saeubere($0, gesperrt), level: ocrStand?.level) } ?? [] }
    private var istFehler: Bool { fehler != nil && rat == nil }

    private var haupttext: String {
        if laedt, let sofortTipp { return sofortTipp }
        if let rat { return rat.empfehlung }
        if let fehler { return fehler }
        if !shopTreffer.isEmpty {
            return L("Passende Units im Shop. ⌃⌥F prüft Board und Pivot.", "Matching units in shop. ⌃⌥F checks board and pivot.", sprache)
        }
        return autoBeiRunde
            ? L("Coach (\(modell.titel)) bereit. Er prüft bei jedem Rundenwechsel und mit ⌃⌥F.", "Coach (\(modell.titel)) ready. It checks on every round change and with ⌃⌥F.", sprache)
            : L("Coach (\(modell.titel)) bereit. ⌃⌥F holt eine Empfehlung.", "Coach (\(modell.titel)) ready. Press ⌃⌥F for advice.", sprache)
    }

    private var grund: Color {
        rat?.pivot.empfohlen == true ? Color(red: 1.0, green: 0.96, blue: 0.96) : .white
    }

    var body: some View {
        let f = min(max(fontSkala, schriftBereich.lowerBound), schriftBereich.upperBound)
        Group {
            if schmal { zeile(f) } else {
                VStack(alignment: .leading, spacing: 0) {
                    kopf(f)
                    inhalt(f).padding(.horizontal, 12 * f).padding(.vertical, 9 * f).frame(maxWidth: .infinity, alignment: .leading)
                }
            }
        }
        .foregroundStyle(stil.text)
        .frame(maxWidth: .infinity, alignment: .topLeading)
        .background(grund.opacity(stil.deckkraft))
        .clipShape(RoundedRectangle(cornerRadius: 11))
        .environment(\.colorScheme, stil.hell ? .dark : .light)
    }

    private func kopf(_ f: CGFloat) -> some View {
        HStack(alignment: .center, spacing: 9 * f) {
            Image(systemName: symbol).font(.system(size: 19 * f, weight: .bold)).frame(width: 25 * f)
            Text(titel).font(.system(size: 21 * f, weight: .bold)).lineLimit(2).minimumScaleFactor(0.75)
                .fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 4)
            if let stand {
                Text(stand).font(.system(size: 12.5 * f, weight: .semibold).monospacedDigit()).lineLimit(1).fixedSize()
            }
            if let serie { SerieMarke(serie: serie, sprache: sprache, f: f) }
        }
        .foregroundStyle(.white)
        .padding(.horizontal, 12 * f).padding(.vertical, 8 * f)
        .background(kopfFarbe)
    }

    private func zeile(_ f: CGFloat) -> some View {
        HStack(spacing: 8 * f) {
            HStack(spacing: 5 * f) {
                Image(systemName: symbol).font(.system(size: 13 * f, weight: .bold))
                Text(augmentSchritt != nil ? "Augment" : laedt && rat == nil ? L("Prüfe…", "Checking…", sprache) : rat?.aktion.titel(fuer: sprache) ?? titel).font(.system(size: 13.5 * f, weight: .bold)).lineLimit(1)
            }
            .foregroundStyle(.white).padding(.horizontal, 9 * f).frame(maxHeight: .infinity).background(kopfFarbe)
            ForEach(kaeufe.prefix(2), id: \.self) { UnitBild(unit: $0, groesse: 28 * f) }
            Text(augmentSchritt ?? rat?.schritt.map { laedt && sofortTipp != nil ? haupttext : $0 } ?? haupttext)
                .font(.system(size: 13.5 * f, weight: .semibold))
                .foregroundStyle(istFehler ? stil.schrift(stil.rot) : stil.text)
                .lineLimit(2).minimumScaleFactor(0.8).modifier(Lesbar(stil: stil))
            Spacer(minLength: 2)
            if rivalen != nil { Image(systemName: "exclamationmark.triangle.fill").font(.system(size: 17 * f, weight: .bold)).foregroundStyle(stil.rot).accessibilityLabel(rivalen!.titel(sprache)) }
            if let rat, rat.pivot.empfohlen { pivotTafel(rat, f, kurz: true).padding(.trailing, 6) }
        }.frame(height: 46 * f)
    }

    @ViewBuilder private func inhalt(_ f: CGFloat) -> some View {
        VStack(alignment: .leading, spacing: 10 * f) {
            if let rat, rat.pivot.empfohlen { pivotTafel(rat, f, kurz: false) }
            if let rivalen { RivalenPunkt(warnung: rivalen, sprache: sprache, f: f) }
            if !augmentWahl.isEmpty { AugmentPunkt(wahl: augmentWahl, sprache: sprache, f: f) } else if let augment {
                hinweis("Augment", "\(augment.info.name). \(augment.info.text.fuer(sprache))" + (augment.sicher ? "" : L(" Falsch erkannt? ⌃⌥A", " Wrong one? ⌃⌥A", sprache)), stil.violett, f)
            }
            if let start { StartPunkt(lage: start, tempo: rat?.start?.tempo, gewaehlt: rat?.start?.comp, sprache: sprache, f: f) }
            if !kaeufe.isEmpty || !freieKaeufe.isEmpty {
                Punkt(symbol: "cart.fill", titel: einkauf.vomCoach ? L("Kaufen", "Buy", sprache) : L("Im Shop", "In shop", sprache), farbe: stil.gruen, f: f) {
                    FlowLayout(spacing: 12 * f, lineSpacing: 6 * f) {
                        ForEach(kaeufe, id: \.self) { u in UnitMarke(unit: u, zusatz: start == nil ? brett?.statt(u.bild).map { L("statt \($0.name)", "instead of \($0.name)", sprache) } : nil, f: f) }
                        ForEach(freieKaeufe, id: \.self) { Text($0).font(.system(size: 14.5 * f, weight: .bold)).modifier(Lesbar(stil: stil)) }
                    }
                }
            }
            if let e = start?.eroeffnung, e.da.count >= 2 { EroeffnungsPunkt(rat: e, sprache: sprache, f: f) }
            if !optionen.isEmpty {
                Punkt(symbol: "cart", titel: L("Hält Comps offen", "Keeps comps open", sprache), farbe: stil.blau, f: f) {
                    FlowLayout(spacing: 12 * f, lineSpacing: 6 * f) {
                        ForEach(optionen, id: \.self) { UnitMarke(unit: $0.unit, zusatz: $0.text(Daten.plan.comps, sprache), f: f) }
                    }
                }
            }
            if let brett, brett.zeigtBoard(offen: start != nil) { BrettPunkt(lage: brett, sprache: sprache, f: f) }
            if !gesperrt.isEmpty { FreischaltPunkt(tipps: gesperrt, sprache: sprache, f: f) }
            if !ablauf.isEmpty { AblaufZeile(schritte: ablauf, sprache: sprache, f: f) }
            Text(haupttext.isEmpty ? " " : haupttext)
                .font(.system(size: (ablauf.isEmpty ? 16 : 14) * f, weight: ablauf.isEmpty ? .semibold : .medium)).lineSpacing(2 * f)
                .foregroundStyle(istFehler ? stil.schrift(stil.rot) : stil.text)
                .fixedSize(horizontal: false, vertical: true).modifier(Lesbar(stil: stil))
            if verfuegbareBreite >= 560 * f, !offen.isEmpty, !verkauf.isEmpty {
                HStack(alignment: .top, spacing: 16 * f) {
                    fehltPunkt(f).frame(maxWidth: .infinity, alignment: .leading)
                    verkaufPunkt(f).frame(maxWidth: .infinity, alignment: .leading)
                }
                ersatzPunkt(f)
            } else {
                fehltPunkt(f)
                ersatzPunkt(f)
                verkaufPunkt(f)
            }
            ForEach(werkzeuge, id: \.self) { w in
                HStack(alignment: .top, spacing: 7 * f) {
                    Image(nsImage: Daten.bild(w.bild)).resizable().frame(width: 28 * f, height: 28 * f).clipShape(RoundedRectangle(cornerRadius: 5))
                    hinweis(ItemBuch.name(w.bild), w.text, stil.blau, f)
                }
            }
            if let rat, !(laedt && sofortTipp != nil) {
                VStack(alignment: .leading, spacing: 5 * f) {
                    if let bilder = Bildsprache.items(itemsTipp) { ItemBilder(zeichen: bilder, sprache: sprache, f: f).padding(.bottom, 4 * f) } else if let itemsTipp { hinweis("Items", itemsTipp, stil.blau, f) }
                    if let board = rat.boardTipp { hinweis("Board", board, stil.orange, f) }
                    if rat.pivot.empfohlen, !rat.pivot.grund.isEmpty { hinweis("Pivot", rat.pivot.grund, stil.rot, f) }
                }
            }
            if !laedt {
                Text(rat?.dauerMs.map { String(format: "%.1f s · ⌃⌥F", Double($0) / 1000) } ?? "⌃⌥F")
                    .font(.system(size: 11 * f).monospacedDigit()).foregroundStyle(stil.zweit).modifier(Lesbar(stil: stil))
            }
        }
    }

    @ViewBuilder private func fehltPunkt(_ f: CGFloat) -> some View {
        if !offen.isEmpty {
            Punkt(symbol: "magnifyingglass", titel: L("Fehlt noch", "Still missing", sprache), farbe: stil.violett, f: f) {
                FlowLayout(spacing: 12 * f, lineSpacing: 6 * f) {
                    ForEach(offen, id: \.self) { UnitMarke(unit: $0, zusatz: "\($0.kosten) \(L("Gold", "gold", sprache))", f: f) }
                }
            }
        }
    }

    @ViewBuilder private func ersatzPunkt(_ f: CGFloat) -> some View {
        if start == nil, let brett, !brett.ersatz.isEmpty { ErsatzPunkt(lage: brett, sprache: sprache, f: f) }
    }

    @ViewBuilder private func verkaufPunkt(_ f: CGFloat) -> some View {
        if !verkauf.isEmpty {
            Punkt(symbol: "minus.circle.fill", titel: L("Verkaufen", "Sell", sprache), farbe: stil.rot, f: f) {
                VStack(alignment: .leading, spacing: 5 * f) {
                    ForEach(verkauf, id: \.self) { v in
                        HStack(spacing: 7 * f) {
                            Text("\(v.platz)").font(.system(size: 14 * f, weight: .bold).monospacedDigit()).foregroundStyle(.white)
                                .frame(width: 24 * f, height: 24 * f).background(Color(red: 0.80, green: 0.05, blue: 0.10)).clipShape(Circle())
                            if let u = Daten.unitOderStart(v.unit) { UnitBild(unit: u, groesse: 28 * f) }
                            Text(v.unit.isEmpty ? L("Bankplatz", "Bench slot", sprache) + " \(v.platz)" : v.unit).font(.system(size: 14.5 * f, weight: .bold)).fixedSize()
                            Text(v.grund).font(.system(size: 13 * f)).foregroundStyle(stil.zweit).fixedSize(horizontal: false, vertical: true)
                        }.modifier(Lesbar(stil: stil))
                    }
                }
            }
        }
    }

    private func hinweis(_ titel: String, _ text: String, _ farbe: Color, _ f: CGFloat) -> some View {
        (Text("\(titel): ").font(.system(size: 13.5 * f, weight: .bold)).foregroundStyle(stil.schrift(farbe)) + Text(text).font(.system(size: 13.5 * f)))
            .fixedSize(horizontal: false, vertical: true).modifier(Lesbar(stil: stil))
    }

    private func pivotZiel(_ rat: LiveRat) -> String {
        if let i = rat.pivotCompIndex, Daten.plan.comps.indices.contains(i) { return Daten.plan.comps[i].fuer(sprache).name }
        return rat.pivot.comp ?? comp.pivotKurz
    }

    private func pivotTafel(_ rat: LiveRat, _ f: CGFloat, kurz: Bool) -> some View {
        HStack(spacing: 6 * f) {
            Text(kurz ? "Pivot" : "Pivot → \(pivotZiel(rat))").font(.system(size: 14 * f, weight: .bold)).lineLimit(kurz ? 1 : 2)
            Text(pivotTaste).font(.system(size: 12 * f, weight: .semibold)).lineLimit(1).fixedSize()
        }
        .foregroundStyle(.white).padding(.horizontal, 9 * f).padding(.vertical, 5 * f)
        .background(LiveAktion.pivot.farbe).clipShape(RoundedRectangle(cornerRadius: 6))
    }
}
