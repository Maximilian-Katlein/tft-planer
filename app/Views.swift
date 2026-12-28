import SwiftUI

let tinte = Color(red: 0.09, green: 0.125, blue: 0.17)

/// Responsive wrapping flow layout for unit portraits, item kits, and buy chips at any overlay width.
struct FlowLayout: Layout {
    var spacing: CGFloat = 6
    var lineSpacing: CGFloat = 5

    func lage(_ groessen: [CGSize], breite: CGFloat) -> (punkte: [CGPoint], groesse: CGSize) {
        var punkte: [CGPoint] = []
        var x: CGFloat = 0, y: CGFloat = 0, lineH: CGFloat = 0, usedW: CGFloat = 0
        for sz in groessen {
            if x > 0 && x + sz.width > breite + 1 {
                x = 0
                y += lineH + lineSpacing
                lineH = 0
            }
            punkte.append(CGPoint(x: x, y: y))
            usedW = max(usedW, x + sz.width)
            lineH = max(lineH, sz.height)
            x += sz.width + spacing
        }
        return (punkte, CGSize(width: usedW, height: y + lineH))
    }

    func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize {
        let maxW = proposal.width ?? .infinity
        let g = lage(subviews.map { $0.sizeThatFits(.unspecified) }, breite: maxW).groesse
        return CGSize(width: min(g.width, maxW), height: g.height)
    }

    func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
        let groessen = subviews.map { $0.sizeThatFits(.unspecified) }
        let punkte = lage(groessen, breite: bounds.width).punkte
        for (i, sub) in subviews.enumerated() {
            sub.place(at: CGPoint(x: bounds.minX + punkte[i].x, y: bounds.minY + punkte[i].y), proposal: ProposedViewSize(groessen[i]))
        }
    }
}

struct UnitBild: View {
    let unit: UnitInfo; var groesse: CGFloat = 38
    private var radius: CGFloat { groesse < 28 ? 5 : (groesse < 40 ? 6 : 8) }
    private var rahmenBreite: CGFloat { groesse < 28 ? 1.8 : (groesse < 40 ? 2.2 : 3) }
    var body: some View {
        Image(nsImage: Daten.bild(unit.bild)).resizable().frame(width: groesse, height: groesse)
            .clipShape(RoundedRectangle(cornerRadius: radius))
            .overlay(RoundedRectangle(cornerRadius: radius).strokeBorder(kostenfarbe(unit.kosten), lineWidth: rahmenBreite))
    }
}

struct KitZeile: View {
    let kit: Kit
    var kompakt: Bool = false
    var skala: CGFloat = 1.0
    var status: [ItemStatus]? = nil
    var body: some View {
        let uSize = (kompakt ? 24.0 : 42.0) * skala
        let iSize = (kompakt ? 22.0 : 42.0) * skala
        HStack(spacing: (kompakt ? 3 : 5) * skala) {
            UnitBild(unit: kit.unit, groesse: uSize).padding(.trailing, (kompakt ? 2 : 5) * skala)
            ForEach(Array(kit.items.enumerated()), id: \.offset) { n, i in
                let s = status.flatMap { $0.indices.contains(n) ? $0[n] : nil }
                Image(nsImage: Daten.bild(i.bild)).resizable()
                    .frame(width: iSize, height: iSize)
                    .clipShape(RoundedRectangle(cornerRadius: kompakt ? 4 : 7)).help(i.name)
                    .opacity(s.map { $0.erledigt || $0.jetzt ? 1 : 0.38 } ?? 1)
                    .overlay { if s?.jetzt == true { RoundedRectangle(cornerRadius: kompakt ? 4 : 7).strokeBorder(bauFarbe, lineWidth: 2.2 * skala) } }
                    .overlay(alignment: .bottomTrailing) {
                        if s?.erledigt == true {
                            Image(systemName: "checkmark.circle.fill").font(.system(size: iSize * 0.5, weight: .bold))
                                .symbolRenderingMode(.palette).foregroundStyle(.white, hakenFarbe)
                                .offset(x: iSize * 0.14, y: iSize * 0.14)
                        }
                    }
            }
        }
    }
}

let bauFarbe = Color(red: 0.95, green: 0.42, blue: 0.0)
let hakenFarbe = Color(red: 0.08, green: 0.55, blue: 0.27)

struct BauZeile: View {
    let rat: ItemRat
    var sprache: Sprache = .de
    var skala: CGFloat = 1

    private func bild(_ n: String, _ g: CGFloat = 22) -> some View {
        Image(nsImage: Daten.bild(n)).resizable().frame(width: g * skala, height: g * skala)
            .clipShape(RoundedRectangle(cornerRadius: 4)).help(ItemBuch.name(n))
    }

    private func wort(_ t: String, _ farbe: Color = tinte) -> some View {
        Text(t).font(.system(size: 11.5 * skala, weight: .bold)).foregroundStyle(farbe).fixedSize()
    }

    private func ziel(_ s: ItemSchritt) -> some View {
        HStack(spacing: 4 * skala) {
            bild(s.item.bild)
            Image(systemName: "arrow.right").font(.system(size: 9 * skala, weight: .bold)).foregroundStyle(.secondary)
            UnitBild(unit: s.unit, groesse: 22 * skala)
        }
    }

    @ViewBuilder private func schritt(_ s: ItemSchritt) -> some View {
        HStack(spacing: 4 * skala) {
            if case .bauen(let a, let b) = s.status {
                wort(L("Bauen", "Build", sprache), bauFarbe)
                bild(a, 18); wort("+"); bild(b, 18); wort("=")
            } else {
                wort(L("Anlegen", "Equip", sprache), bauFarbe)
            }
            ziel(s)
        }
    }

    var body: some View {
        FlowLayout(spacing: 14, lineSpacing: 4) {
            if !rat.schritte.isEmpty {
                ForEach(Array(rat.schritte.prefix(3).enumerated()), id: \.offset) { _, s in schritt(s) }
            } else if let n = rat.naechstes, case .fehlt(let f) = n.status {
                HStack(spacing: 4 * skala) {
                    wort(L("Als Nächstes", "Next", sprache))
                    ziel(n)
                    wort(L("fehlt", "needs", sprache)).padding(.leading, 6 * skala)
                    ForEach(Array(f.enumerated()), id: \.offset) { _, k in bild(k, 18) }
                }
            } else {
                wort(L("Alle Items dieser Phase sitzen.", "All items for this phase are done.", sprache), hakenFarbe)
            }
        }
    }
}

struct KaufChip: View {
    let unit: UnitInfo
    var skala: CGFloat = 1.0
    var body: some View {
        HStack(spacing: 4) {
            UnitBild(unit: unit, groesse: 19 * skala)
            Text(unit.name).font(.system(size: 11.5 * skala, weight: .semibold)).lineLimit(1)
        }
        .padding(.leading, 2).padding(.trailing, 6).padding(.vertical, 2)
        .background(Color(red: 0.90, green: 0.96, blue: 0.92))
        .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Color(red: 0.10, green: 0.48, blue: 0.26).opacity(0.35), lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}

struct TextKaufChip: View {
    let name: String
    var skala: CGFloat = 1.0
    var body: some View {
        Text(name)
            .font(.system(size: 11.5 * skala, weight: .semibold)).lineLimit(1)
            .padding(.horizontal, 6).padding(.vertical, 2)
            .background(Color(red: 0.90, green: 0.96, blue: 0.92))
            .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Color(red: 0.10, green: 0.48, blue: 0.26).opacity(0.35), lineWidth: 1))
            .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}

struct ItemReihe: View {
    let titel: String
    let items: [ItemInfo]
    var groesse: CGFloat = 26
    var pfeile = true
    var body: some View {
        HStack(spacing: 4) {
            Text(titel).font(.system(size: 13, weight: .semibold)).padding(.trailing, 3)
            ForEach(Array(items.enumerated()), id: \.offset) { i, it in
                if i > 0 && pfeile { Image(systemName: "chevron.right").font(.system(size: 8, weight: .bold)).foregroundStyle(.secondary) }
                Image(nsImage: Daten.bild(it.bild)).resizable().frame(width: groesse, height: groesse)
                    .clipShape(RoundedRectangle(cornerRadius: 5)).help(it.name)
            }
        }
    }
}

struct Leiste: View {
    let comp: Comp
    let index: Int
    let runde: String?
    let schmal: Bool
    var sprache: Sprache = .de
    var fontSkala: CGFloat = 1.0
    var verfuegbareBreite: CGFloat = 650
    var wechselText: String? = nil
    var itemRat: ItemRat? = nil

    private func status(_ k: Kit) -> [ItemStatus]? {
        guard let itemRat, let i = itemRat.kits.firstIndex(where: { $0.unit.bild == k.unit.bild && $0.items.map(\.bild) == k.items.map(\.bild) }) else { return nil }
        return itemRat.status[i]
    }

    var phase: Phase { comp.phasen[min(index, comp.phasen.count - 1)] }
    var danach: String {
        guard index + 1 < comp.phasen.count else { return L("Endboard", "Final board", sprache) }
        let n = comp.phasen[index + 1]
        return "\(n.ab) \(n.kurz)"
    }

    private var vertikalModus: Bool { verfuegbareBreite < 470 && !schmal }

    @ViewBuilder private func itemHinweis(_ f: CGFloat) -> some View {
        if let itemRat {
            BauZeile(rat: itemRat, sprache: sprache, skala: f)
        } else if let t = phase.itemText {
            Text(t.text(sprache)).font(.system(size: 11.5 * f)).fixedSize(horizontal: false, vertical: true)
        }
    }

    var body: some View {
        let f = min(max(fontSkala, 0.75), 1.35)
        Group {
            if vertikalModus {
                // Tall / narrow sidebar mode: colored top header bar + wrapping units & kits below
                VStack(alignment: .leading, spacing: 0) {
                    HStack(spacing: 8) {
                        Text(runde ?? phase.ab).font(.system(size: 19 * f, weight: .bold).monospacedDigit())
                        Text(uebersetzeAktion(phase.aktion, sprache)).font(.system(size: 13 * f, weight: .semibold))
                        Spacer()
                        Text("→ \(danach)").font(.system(size: 11 * f, weight: .medium)).opacity(0.92).lineLimit(1)
                    }
                    .foregroundStyle(.white)
                    .padding(.horizontal, 12).padding(.vertical, 7)
                    .background(aktionsfarbe(phase.aktion))

                    VStack(alignment: .leading, spacing: 7) {
                        Text(phase.ziel)
                            .font(.system(size: 13.5 * f, weight: .semibold))
                            .fixedSize(horizontal: false, vertical: true)
                        FlowLayout(spacing: 5, lineSpacing: 5) {
                            ForEach(phase.board, id: \.self) { u in
                                VStack(spacing: 1.5) {
                                    UnitBild(unit: u, groesse: 33 * f)
                                    Text(u.name).font(.system(size: 10 * f)).lineLimit(1).minimumScaleFactor(0.7)
                                }.frame(width: 46 * f)
                            }
                        }
                        FlowLayout(spacing: 10, lineSpacing: 4) {
                            ForEach(phase.halter ?? comp.items, id: \.self) { KitZeile(kit: $0, kompakt: true, skala: f, status: status($0)) }
                        }
                        itemHinweis(f)
                        Text(wechselText ?? "Pivot: \(comp.pivotKurz)")
                            .font(.system(size: 11 * f)).foregroundStyle(.secondary)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 8)
                }
            } else {
                // Horizontal mode: colored left badge + fluid wrapping body
                HStack(spacing: 0) {
                    VStack(spacing: 1) {
                        Text(runde ?? phase.ab).font(.system(size: (schmal ? 19 : 25) * f, weight: .bold).monospacedDigit())
                        if !schmal {
                            Text(uebersetzeAktion(phase.aktion, sprache)).font(.system(size: 12.5 * f, weight: .semibold))
                            Text(comp.items.first?.unit.name ?? "").font(.system(size: 11 * f)).opacity(0.92).lineLimit(1).minimumScaleFactor(0.8)
                        }
                    }
                    .foregroundStyle(.white).frame(width: (schmal ? 64 : 82) * f).frame(maxHeight: .infinity)
                    .background(aktionsfarbe(phase.aktion))

                    if schmal {
                        Text(phase.ziel)
                            .font(.system(size: 13 * f, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.75)
                            .padding(.horizontal, 12).padding(.vertical, 10)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    } else {
                        VStack(alignment: .leading, spacing: 6) {
                            HStack(alignment: .firstTextBaseline, spacing: 8) {
                                Text(phase.ziel)
                                    .font(.system(size: 14 * f, weight: .semibold))
                                    .fixedSize(horizontal: false, vertical: true)
                                Spacer(minLength: 4)
                                Text("→ \(danach)")
                                    .font(.system(size: 11 * f, weight: .medium))
                                    .foregroundStyle(.secondary).lineLimit(1)
                            }
                            FlowLayout(spacing: 6, lineSpacing: 4) {
                                ForEach(phase.board, id: \.self) { u in
                                    VStack(spacing: 1.5) {
                                        UnitBild(unit: u, groesse: 35 * f)
                                        Text(u.name).font(.system(size: 10.5 * f)).lineLimit(1).minimumScaleFactor(0.7)
                                    }.frame(width: 49 * f)
                                }
                            }
                            HStack(spacing: 10) {
                                FlowLayout(spacing: 10, lineSpacing: 4) {
                                    ForEach(phase.halter ?? comp.items, id: \.self) { KitZeile(kit: $0, kompakt: true, skala: f, status: status($0)) }
                                }
                                Spacer(minLength: 4)
                                Text(wechselText ?? "Pivot: \(comp.pivotKurz)")
                                    .font(.system(size: 11 * f)).foregroundStyle(.secondary)
                                    .lineLimit(1).minimumScaleFactor(0.75)
                            }
                            itemHinweis(f)
                        }
                        .padding(.horizontal, 12).padding(.vertical, 8)
                        .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
                .fixedSize(horizontal: false, vertical: true)
            }
        }
        .foregroundStyle(tinte)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color.white.opacity(0.95))
        .clipShape(RoundedRectangle(cornerRadius: 11))
        .environment(\.colorScheme, .light)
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
    var itemLage: ItemLage? = nil

    private var itemsTipp: String? {
        guard let t = rat?.itemsTipp else { return nil }
        if let itemRat, let itemLage, ItemPlaner.ueberholt(t, rat: itemRat, lage: itemLage) { return nil }
        return t
    }

    private var pivotTaste: String { gewechselt ? L("⌃⌥P zurück", "⌃⌥P undo", sprache) : "⌃⌥P" }
    private var vertikalModus: Bool { verfuegbareBreite < 470 && !schmal }

    private var badgeFarbe: Color {
        if let rat { return rat.aktion.farbe }
        if !shopTreffer.isEmpty { return LiveAktion.kaufen.farbe }
        return LiveAktion.halten.farbe
    }

    private var badgeTitel: String {
        if laedt { return L("Prüfe…", "Checking…", sprache) }
        if let rat { return rat.aktion.titel(fuer: sprache) }
        if !shopTreffer.isEmpty { return "Shop" }
        return "Live"
    }

    private var standZeile1: String? {
        var t: [String] = []
        if let l = rat?.level ?? ocrStand?.level { t.append("Lv \(l)") }
        if let g = rat?.gold ?? ocrStand?.gold { t.append("\(g)g") }
        return t.isEmpty ? nil : t.joined(separator: " · ")
    }

    private var standZeile2: String? { rat?.hp.map { "\($0) HP" } }

    private var gezeigteUnits: [UnitInfo] {
        var erg: [UnitInfo] = []
        var gesehen = Set<String>()
        for u in (rat?.kaufUnits ?? []) + shopTreffer where gesehen.insert(u.bild).inserted {
            erg.append(u)
        }
        return Array(erg.prefix(5))
    }

    private var freieKaeufe: [String] { Array((rat?.unzugeordneteKaeufe ?? []).prefix(3)) }

    private var haupttext: String {
        if laedt, let sofortTipp { return sofortTipp }
        if let rat { return rat.empfehlung }
        if let fehler { return fehler }
        if !shopTreffer.isEmpty {
            return L("Passende Units im Shop — ⌃⌥F für volle Board- & Pivot-Analyse", "Matching units in shop — press ⌃⌥F for full board & pivot analysis", sprache)
        }
        return autoBeiRunde
            ? L("Coach (\(modell.titel)) bereit — prüft bei Rundenwechsel & per ⌃⌥F", "Coach (\(modell.titel)) ready — checks on round change & via ⌃⌥F", sprache)
            : L("Coach (\(modell.titel)) bereit — ⌃⌥F für sofortige Empfehlung", "Coach (\(modell.titel)) ready — press ⌃⌥F for instant advice", sprache)
    }

    var body: some View {
        let f = min(max(fontSkala, 0.75), 1.35)
        Group {
            if vertikalModus {
                VStack(alignment: .leading, spacing: 0) {
                    HStack(spacing: 6) {
                        if laedt {
                            Image(systemName: "sparkle").font(.system(size: 11 * f, weight: .bold)).symbolEffect(.pulse, isActive: laedt)
                        }
                        Text(badgeTitel).font(.system(size: 13.5 * f, weight: .bold))
                        if let s1 = standZeile1 {
                            Text(s1).font(.system(size: 11 * f, weight: .semibold).monospacedDigit()).opacity(0.92)
                        }
                        if let s2 = standZeile2 {
                            Text("· \(s2)").font(.system(size: 11 * f, weight: .medium).monospacedDigit()).opacity(0.9)
                        }
                        Spacer()
                        pivotPill(f: f, aufFarbe: true)
                    }
                    .foregroundStyle(.white)
                    .padding(.horizontal, 12).padding(.vertical, 7)
                    .background(badgeFarbe)

                    liveInhalt(f: f, zeigePivotOben: false)
                        .padding(.horizontal, 12).padding(.vertical, 8)
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                        .clipped()
                }
            } else {
                HStack(spacing: 0) {
                    VStack(spacing: 1) {
                        HStack(spacing: 3) {
                            if laedt {
                                Image(systemName: "sparkle")
                                    .font(.system(size: (schmal ? 10 : 11) * f, weight: .bold))
                                    .symbolEffect(.pulse, isActive: laedt)
                            }
                            Text(badgeTitel).font(.system(size: (schmal ? 11.5 : 13.5) * f, weight: .bold)).lineLimit(1)
                        }
                        if !schmal {
                            if let s1 = standZeile1 {
                                Text(s1).font(.system(size: 10.5 * f, weight: .semibold).monospacedDigit()).opacity(0.92).lineLimit(1)
                            }
                            if let s2 = standZeile2 {
                                Text(s2).font(.system(size: 10 * f, weight: .medium).monospacedDigit()).opacity(0.88).lineLimit(1)
                            }
                        }
                    }
                    .foregroundStyle(.white)
                    .frame(width: (schmal ? 64 : 82) * f)
                    .frame(maxHeight: .infinity)
                    .background(badgeFarbe)

                    if schmal {
                        HStack(spacing: 6) {
                            if !gezeigteUnits.isEmpty {
                                HStack(spacing: 3) {
                                    ForEach(gezeigteUnits.prefix(2), id: \.self) { KaufChip(unit: $0, skala: f) }
                                }
                            }
                            Text(haupttext)
                                .font(.system(size: 11.5 * f, weight: .medium))
                                .foregroundStyle(fehler != nil && rat == nil ? Color(red: 0.72, green: 0.12, blue: 0.16) : tinte)
                                .lineLimit(2).minimumScaleFactor(0.8)
                            Spacer(minLength: 2)
                            if let rat, rat.pivot.empfohlen {
                                Text("Pivot \(pivotTaste)")
                                    .font(.system(size: 10.5 * f, weight: .bold))
                                    .foregroundStyle(.white)
                                    .padding(.horizontal, 6).padding(.vertical, 3)
                                    .background(LiveAktion.pivot.farbe)
                                    .clipShape(RoundedRectangle(cornerRadius: 5))
                            }
                        }
                        .padding(.horizontal, 10).padding(.vertical, 6)
                        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .leading)
                    } else {
                        liveInhalt(f: f, zeigePivotOben: true)
                            .padding(.horizontal, 13).padding(.vertical, 8)
                            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                            .clipped()
                    }
                }
            }
        }
        .foregroundStyle(tinte)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .background(rat?.pivot.empfohlen == true ? Color(red: 1.0, green: 0.96, blue: 0.96, opacity: 0.96) : Color.white.opacity(0.95))
        .clipShape(RoundedRectangle(cornerRadius: 11))
        .environment(\.colorScheme, .light)
    }

    @ViewBuilder private func liveInhalt(f: CGFloat, zeigePivotOben: Bool) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            if zeigePivotOben || !gezeigteUnits.isEmpty || !freieKaeufe.isEmpty {
                HStack(alignment: .top, spacing: 6) {
                    if !gezeigteUnits.isEmpty || !freieKaeufe.isEmpty {
                        FlowLayout(spacing: 5, lineSpacing: 4) {
                            Text(rat != nil ? L("Kaufen:", "Buy:", sprache) : "Shop:")
                                .font(.system(size: 11.5 * f, weight: .bold))
                                .foregroundStyle(Color(red: 0.10, green: 0.48, blue: 0.26))
                                .padding(.top, 3)
                            ForEach(gezeigteUnits, id: \.self) { KaufChip(unit: $0, skala: f) }
                            ForEach(freieKaeufe, id: \.self) { TextKaufChip(name: $0, skala: f) }
                        }
                    } else if zeigePivotOben {
                        Text(rat != nil ? L("Live-Empfehlung", "Live Advice", sprache) : "Coach · \(modell.titel)")
                            .font(.system(size: 11.5 * f, weight: .bold))
                            .foregroundStyle(.secondary)
                    }
                    Spacer(minLength: 4)
                    if zeigePivotOben { pivotPill(f: f, aufFarbe: false) }
                }
            }

            Text(haupttext)
                .font(.system(size: 13.5 * f, weight: .semibold))
                .foregroundStyle(fehler != nil && rat == nil ? Color(red: 0.72, green: 0.12, blue: 0.16) : tinte)
                .fixedSize(horizontal: false, vertical: true)

            if !verkauf.isEmpty {
                (Text(L("Verkaufen: ", "Sell: ", sprache)).font(.system(size: 11.5 * f, weight: .bold)).foregroundStyle(Color(red: 0.8, green: 0.05, blue: 0.1))
                 + Text(verkauf.map { "\($0.unit.isEmpty ? L("Bankplatz", "Bench slot", sprache) + " \($0.platz)" : "\($0.unit) (\(L("Platz", "slot", sprache)) \($0.platz))")\($0.grund.isEmpty ? "" : ", \($0.grund)")" }.joined(separator: " · ")).font(.system(size: 12 * f)))
                    .fixedSize(horizontal: false, vertical: true)
            }

            if let rat, !(laedt && sofortTipp != nil), (itemsTipp != nil || rat.boardTipp != nil || !rat.pivot.grund.isEmpty) {
                Divider().opacity(0.5)
                VStack(alignment: .leading, spacing: 4) {
                    if let items = itemsTipp {
                        (Text("Items: ").font(.system(size: 11.5 * f, weight: .bold)).foregroundStyle(Color(red: 0.11, green: 0.37, blue: 0.82))
                         + Text(items).font(.system(size: 12 * f)))
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    if let board = rat.boardTipp {
                        (Text("Board: ").font(.system(size: 11.5 * f, weight: .bold)).foregroundStyle(Color(red: 0.72, green: 0.29, blue: 0))
                         + Text(board).font(.system(size: 12 * f)))
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    if !rat.pivot.grund.isEmpty {
                        (Text(rat.pivot.empfohlen ? "Pivot: " : L("Einschätzung: ", "Note: ", sprache))
                            .font(.system(size: 11.5 * f, weight: .bold))
                            .foregroundStyle(rat.pivot.empfohlen ? LiveAktion.pivot.farbe : Color.secondary)
                         + Text(rat.pivot.grund).font(.system(size: 11.5 * f)).foregroundStyle(.secondary))
                            .fixedSize(horizontal: false, vertical: true)
                    }
                }
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func pivotZiel(_ rat: LiveRat) -> String {
        if let i = rat.pivotCompIndex, Daten.plan.comps.indices.contains(i) { return Daten.plan.comps[i].fuer(sprache).name }
        return rat.pivot.comp ?? comp.pivotKurz
    }

    @ViewBuilder private func pivotPill(f: CGFloat, aufFarbe: Bool) -> some View {
        if let rat, rat.pivot.empfohlen {
            HStack(spacing: 4) {
                Text("Pivot → \(pivotZiel(rat))")
                    .font(.system(size: 11 * f, weight: .bold)).lineLimit(1).minimumScaleFactor(0.8)
                Text(pivotTaste)
                    .font(.system(size: 10 * f, weight: .bold).monospacedDigit())
                    .padding(.horizontal, 4).padding(.vertical, 1)
                    .background(Color.white.opacity(0.22))
                    .clipShape(RoundedRectangle(cornerRadius: 3))
            }
            .foregroundStyle(.white)
            .padding(.horizontal, 7).padding(.vertical, 3)
            .background(aufFarbe ? Color.black.opacity(0.28) : LiveAktion.pivot.farbe)
            .clipShape(RoundedRectangle(cornerRadius: 6))
        } else if let rat, rat.dauerMs != nil {
            HStack(spacing: 5) {
                Text(L("Bleiben", "Stay", sprache))
                    .font(.system(size: 11 * f, weight: .bold))
                    .foregroundStyle(aufFarbe ? .white : Color(red: 0.10, green: 0.48, blue: 0.26))
                if let ms = rat.dauerMs {
                    Text(String(format: "%.1fs · ⌃⌥F", Double(ms) / 1000))
                        .font(.system(size: 10.5 * f).monospacedDigit())
                        .foregroundStyle(aufFarbe ? .white.opacity(0.85) : .secondary)
                }
            }
        } else {
            Text("⌃⌥F")
                .font(.system(size: 10.5 * f, weight: .semibold))
                .foregroundStyle(aufFarbe ? .white.opacity(0.85) : .secondary)
        }
    }
}

struct GroessenGriffView: NSViewRepresentable {
    @ObservedObject var z: Zustand

    func makeNSView(context: Context) -> GriffNSView {
        let v = GriffNSView()
        v.zustand = z
        return v
    }

    func updateNSView(_ nsView: GriffNSView, context: Context) {
        nsView.zustand = z
    }
}

final class GriffNSView: NSView {
    weak var zustand: Zustand?
    private var startMaus: NSPoint = .zero
    private var startGroesse: NSSize = .zero
    private var hover = false
    private var tracking: NSTrackingArea?

    override var mouseDownCanMoveWindow: Bool { false }
    override var isFlipped: Bool { true }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let t = tracking { removeTrackingArea(t) }
        let t = NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect], owner: self, userInfo: nil)
        addTrackingArea(t)
        tracking = t
    }

    override func mouseEntered(with event: NSEvent) {
        hover = true
        NSCursor.crosshair.push()
        needsDisplay = true
    }

    override func mouseExited(with event: NSEvent) {
        hover = false
        NSCursor.pop()
        needsDisplay = true
    }

    override func mouseDown(with event: NSEvent) {
        startMaus = NSEvent.mouseLocation
        startGroesse = window?.frame.size ?? NSSize(width: 650, height: 260)
    }

    override func mouseDragged(with event: NSEvent) {
        guard let z = zustand else { return }
        let jetzt = NSEvent.mouseLocation
        let dx = jetzt.x - startMaus.x
        let dy = startMaus.y - jetzt.y
        MainActor.assumeIsolated {
            z.setzeLeisteGroesse(breite: startGroesse.width + dx, hoehe: startGroesse.height + dy)
        }
    }

    override func draw(_ dirtyRect: NSRect) {
        let alpha: CGFloat = hover ? 0.85 : 0.42
        NSColor(calibratedRed: 0.09, green: 0.125, blue: 0.17, alpha: alpha).setStroke()
        let pfad = NSBezierPath()
        pfad.lineWidth = 1.6
        pfad.lineCapStyle = .round
        let w = bounds.width, h = bounds.height
        for offset: CGFloat in [4.5, 9.0, 13.5] {
            pfad.move(to: NSPoint(x: w - offset, y: h - 3.5))
            pfad.line(to: NSPoint(x: w - 3.5, y: h - offset))
        }
        pfad.stroke()
    }
}

struct LeisteLive: View {
    @ObservedObject var z: Zustand
    var body: some View {
        GeometryReader { geo in
            ZStack(alignment: .bottomTrailing) {
                VStack(alignment: .leading, spacing: 5) {
                    Leiste(
                        comp: z.comp.fuer(z.sprache),
                        index: z.phase,
                        runde: z.vonHand ? nil : z.runde?.text,
                        schmal: z.schmal,
                        sprache: z.sprache,
                        fontSkala: z.skala,
                        verfuegbareBreite: geo.size.width,
                        wechselText: z.wechsel?.hinweis(Daten.plan.comps, z.sprache),
                        itemRat: z.itemRat
                    )
                    if z.liveAktiv {
                        LiveFeedbackZeile(
                            comp: z.comp.fuer(z.sprache),
                            rat: z.teilRat ?? z.rat,
                            shopTreffer: z.shopTreffer,
                            ocrStand: z.ocrStand,
                            laedt: z.coachLaedt,
                            fehler: z.coachFehler,
                            modell: z.modell,
                            autoBeiRunde: z.autoBeiRunde,
                            schmal: z.schmal,
                            sprache: z.sprache,
                            fontSkala: z.skala,
                            verfuegbareBreite: geo.size.width,
                            sofortTipp: z.teilRat == nil ? z.sofortTipp : nil,
                            verkauf: z.verkauf,
                            gewechselt: z.wechsel != nil && z.rat?.pivotCompIndex == z.compIndex,
                            itemRat: z.itemRat,
                            itemLage: z.itemLage
                        )
                    }
                }
                .frame(width: geo.size.width, height: geo.size.height, alignment: .topLeading)

                if !z.gesperrt {
                    GroessenGriffView(z: z)
                        .frame(width: 22, height: 22)
                        .help(L("Breite & Höhe an jeder Kante oder hier frei ziehen", "Drag any edge or this corner to resize", z.sprache))
                }
            }
        }
    }
}

struct PhasenZeile: View {
    let p: Phase
    var sprache: Sprache = .de
    var body: some View {
        HStack(alignment: .center, spacing: 16) {
            Text(p.ab).font(.system(size: 20, weight: .bold).monospacedDigit()).foregroundStyle(.white)
                .frame(width: 58, height: 40).background(aktionsfarbe(p.aktion)).clipShape(RoundedRectangle(cornerRadius: 8))
            VStack(alignment: .leading, spacing: 6) {
                Text(p.ziel).font(.system(size: 15, weight: .medium)).fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 5) { ForEach(p.board, id: \.self) { UnitBild(unit: $0, groesse: 34).help($0.name) } }
                if let h = p.halter { HStack(spacing: 14) { ForEach(h, id: \.self) { KitZeile(kit: $0, kompakt: true) } } }
                if let t = p.itemText { Text(t.text(sprache)).font(.system(size: 13)).fixedSize(horizontal: false, vertical: true) }
            }
        }
    }
}

struct KontoUndMetaSheet: View {
    @ObservedObject var z: Zustand
    var body: some View {
        let s = z.sprache
        VStack(alignment: .leading, spacing: 16) {
            HStack {
                Text(L("Konto & KI-Meta-Agent", "Account & AI Meta Agent", s)).font(.system(size: 22, weight: .bold))
                Spacer()
                Button(L("Schließen", "Close", s)) { z.zeigeKontoSheet = false }
            }

            GroupBox(L("KI-Subscription / Anbieter verbinden", "Connect AI Subscription / Provider", s)) {
                VStack(alignment: .leading, spacing: 10) {
                    Picker(L("Anbieter", "Provider", s), selection: $z.anbieter) {
                        ForEach(AboAnbieter.allCases) { a in Text(a.titel).tag(a) }
                    }.pickerStyle(.segmented)

                    HStack(spacing: 10) {
                        Circle()
                            .fill(z.anbieterBereit(z.anbieter) ? Color.green : Color.orange)
                            .frame(width: 10, height: 10)
                        Text(z.anbieterBereit(z.anbieter)
                             ? L("\(z.anbieter.titel) ist bereit.", "\(z.anbieter.titel) is ready.", s)
                             : L("\(z.anbieter.titel) nicht gefunden — CLI installieren & einloggen.", "\(z.anbieter.titel) not found — install CLI & sign in.", s))
                            .font(.system(size: 13))
                        Spacer()
                        if z.anbieter != .api {
                            Button(L("Abo verbinden (Login)", "Connect Subscription (Login)", s)) { CliSuche.oeffneLoginImTerminal(fuer: z.anbieter) }
                        }
                    }

                    if z.anbieter == .claude || (z.anbieter == .api && z.apiKey.trimmingCharacters(in: .whitespaces).hasPrefix("sk-ant-")) {
                        HStack {
                            Text(L("Modell für den Live-Coach:", "Live coach model:", s)).font(.system(size: 13))
                            Picker("", selection: $z.modell) {
                                ForEach(CoachModell.live) { m in Text(m.titel).tag(m) }
                            }.pickerStyle(.segmented).frame(width: 160)
                        }
                    }

                    if z.anbieter == .api {
                        SecureField(L("Anthropic (sk-ant-…), Gemini (AIza…) oder OpenAI (sk-…) Key", "Anthropic (sk-ant-…), Gemini (AIza…) or OpenAI (sk-…) key", s), text: $z.apiKey)
                            .textFieldStyle(.roundedBorder)
                    }
                }.padding(8)
            }

            GroupBox(L("KI-Meta-Research-Agent", "AI Meta Research Agent", s)) {
                VStack(alignment: .leading, spacing: 10) {
                    Text(L("Der Agent lädt die aktuellen Top-Comps inkl. 4×7-Hex-Positionen von tft.build, baut frische Spielpläne & Pivot-Regeln mit deinem verbundenen KI-Abo und aktualisiert die App sofort live.",
                           "The agent fetches current top comps including 4×7 hex layouts from tft.build, builds fresh phase plans & pivot rules with your connected AI subscription, and updates the app live.", s))
                        .font(.system(size: 13)).foregroundStyle(.secondary)
                    if z.anbieter == .claude || (z.anbieter == .api && z.apiKey.trimmingCharacters(in: .whitespaces).hasPrefix("sk-ant-")) {
                        HStack {
                            Text(L("Modell für den Meta-Check:", "Meta check model:", s)).font(.system(size: 13))
                            Picker("", selection: $z.metaModell) {
                                ForEach(CoachModell.meta) { m in Text(m.titel).tag(m) }
                            }.pickerStyle(.segmented).frame(width: 200).disabled(z.metaLaedt)
                        }
                    }
                    HStack(spacing: 10) {
                        Button(z.metaLaedt ? L("Agent recherchiert…", "Agent researching…", s) : L("Meta jetzt per KI aktualisieren", "Update Meta with AI now", s)) {
                            z.aktualisiereMetaMitAgent()
                        }
                        .buttonStyle(.borderedProminent)
                        .disabled(z.metaLaedt || !z.anbieterBereit(z.anbieter))
                        Button(L("Standard-Meta wiederherstellen", "Restore default meta", s)) { z.stelleStandardMetaWiederHer() }
                            .disabled(z.metaLaedt)
                        Spacer()
                    }
                    if !z.metaStatus.isEmpty {
                        Text(z.metaStatus).font(.system(size: 12.5)).foregroundStyle(tinte)
                    }
                }.padding(8)
            }

            Spacer()
        }
        .padding(22)
        .frame(width: 560, height: 430)
        .foregroundStyle(tinte)
        .background(Color.white)
        .environment(\.colorScheme, .light)
    }
}

struct Hauptfenster: View {
    @ObservedObject var z: Zustand
    static let groesse = NSSize(width: 1138, height: 800)
    var body: some View {
        HStack(spacing: 0) {
            TaschenLeiste(z: z, speicher: z.partien)
            Divider()
            switch z.seite {
            case .comps: CompsSeite(z: z)
            case .partien: PartienSeite(z: z, speicher: z.partien)
            }
        }
        .foregroundStyle(tinte).background(Color.white).environment(\.colorScheme, .light)
        .frame(width: Self.groesse.width, height: Self.groesse.height)
        .sheet(isPresented: $z.zeigeKontoSheet) { KontoUndMetaSheet(z: z) }
    }
}

struct CompsSeite: View {
    @ObservedObject var z: Zustand
    var body: some View {
        let s = z.sprache
        let comp = z.comp.fuer(s)
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 4) {
                HStack {
                    Text("Comps").font(.system(size: 26, weight: .bold))
                    Spacer()
                    Picker("", selection: $z.sprache) {
                        ForEach(Sprache.allCases) { sp in Text(sp.kurz).tag(sp) }
                    }.pickerStyle(.segmented).frame(width: 78)
                }.padding(.bottom, 10)
                HStack {
                    Text(L("Rang", "Rank", s)).font(.system(size: 13, weight: .semibold))
                    Picker("", selection: $z.rang) { ForEach(Rang.allCases) { r in Text(r.titel(s)).tag(r) } }.labelsHidden()
                }.padding(.bottom, 8)
                ForEach(Daten.plan.reihenfolge(fuer: z.rang), id: \.self) { i in
                    let c = Daten.plan.comps[i].fuer(s)
                    Button { z.waehle(i) } label: {
                        HStack {
                            if let u = c.items.first?.unit { UnitBild(unit: u, groesse: 40) }
                            VStack(alignment: .leading) {
                                Text(c.name).font(.system(size: 15, weight: .semibold))
                                Text("\(c.stil), \(L("Schnitt", "Avg", s)) \(c.schnitt(fuer: z.rang).replacingOccurrences(of: ".", with: s == .de ? "," : "."))").font(.system(size: 13))
                            }
                            Spacer()
                        }
                        .padding(8).contentShape(Rectangle())
                        .background(z.compIndex == i ? Color(red: 0.87, green: 0.92, blue: 1) : .clear)
                        .clipShape(RoundedRectangle(cornerRadius: 10))
                    }.buttonStyle(.plain)
                }
                Spacer()
                Button(L("Konto & Meta-Agent (\(z.anbieter.kurz))", "Account & Meta Agent (\(z.anbieter.kurz))", s)) { z.zeigeKontoSheet = true }
                    .frame(maxWidth: .infinity)
                    .padding(.bottom, 6)
                Text("Patch \(Daten.plan.patch), \(L("Stand", "Updated", s)) \(Daten.plan.stand)").font(.system(size: 13))
            }
            .id(z.planRevision)
            .padding(24).frame(width: 300)
            Divider()
            VStack(alignment: .leading, spacing: 14) {
                HStack {
                    Text(comp.name).font(.system(size: 26, weight: .bold))
                    Spacer()
                    Button(z.kopiert ? L("Kopiert", "Copied", s) : L("Team-Code kopieren", "Copy Team Code", s)) { z.kopiere() }.controlSize(.large)
                    Button(z.laeuft ? L("Leiste beenden", "Stop Overlay", s) : L("Leiste starten", "Start Overlay", s)) { z.laeuft ? z.stopp() : z.start() }
                        .controlSize(.large).buttonStyle(.borderedProminent)
                }
                Text(comp.start).font(.system(size: 15))
                HStack(spacing: 26) { ForEach(comp.items, id: \.self) { KitZeile(kit: $0, skala: 0.85) } }
                if let p = comp.itemplan {
                    HStack(spacing: 26) {
                        ItemReihe(titel: L("Reihenfolge", "Build order", s), items: p.reihenfolge)
                        if !p.komponenten.isEmpty { ItemReihe(titel: L("Karussell", "Carousel", s), items: p.komponenten, pfeile: false) }
                    }
                    if !p.alternativen.isEmpty {
                        HStack(spacing: 18) {
                            Text(L("Alternativen", "Alternatives", s)).font(.system(size: 13, weight: .semibold))
                            ForEach(p.alternativen, id: \.self) { a in KitZeile(kit: Kit(unit: a.unit, items: a.items), kompakt: true) }
                        }
                    }
                }
                ScrollView {
                    VStack(alignment: .leading, spacing: 8) {
                        ForEach(comp.phasen, id: \.self) { PhasenZeile(p: $0, sprache: s) }
                    }.frame(maxWidth: .infinity, alignment: .leading)
                }
                (Text("Pivot: ").bold() + Text(comp.pivot)).font(.system(size: 15)).fixedSize(horizontal: false, vertical: true)
                Divider()
                HStack(spacing: 12) {
                    Toggle(L("Live-Feedback", "Live Feedback", s), isOn: $z.liveAktiv).toggleStyle(.checkbox)
                    Toggle(L("Auto bei Rundenwechsel", "Auto on round change", s), isOn: $z.autoBeiRunde).toggleStyle(.checkbox).disabled(!z.liveAktiv)
                    Toggle(L("Board-Hex (⌃⌥B)", "Board Hex (⌃⌥B)", s), isOn: $z.boardAktiv).toggleStyle(.checkbox)
                    Spacer()
                    Button(z.coachLaedt ? L("Prüfe…", "Checking…", s) : L("Jetzt prüfen (⌃⌥F)", "Check Now (⌃⌥F)", s)) { z.liveAnalyse(grund: L("Manuell", "Manual", s)) }
                        .disabled(!z.liveAktiv || z.coachLaedt)
                }
                HStack(spacing: 10) {
                    Button(z.einrichten ? L("Fertig", "Done", s) : L("Runden-Rahmen", "Round Frame", s)) { z.einrichtenUmschalten() }
                    Button(z.boardKalibrieren ? L("Board fertig", "Board Done", s) : L("Board kalibrieren", "Calibrate Board", s)) { z.boardKalibrierenUmschalten() }
                    Button(L("Auto-Board", "Auto Board", s)) { z.boardPerVisionErkennen() }
                    Toggle(L("Sperren", "Lock", s), isOn: $z.gesperrt).toggleStyle(.checkbox)
                    Text(L("Schrift", "Text", s)); Slider(value: $z.skala, in: 0.75...1.35).frame(width: 90)
                    Spacer()
                    Text(z.status).font(.system(size: 12.5)).lineLimit(2)
                }
                Text(L("Breite & Höhe frei an jeder Kante ziehen · ⌃⌥B Board-Hex · ⌃⌥F Live-Check · ⌃⌥L Sperren · ⌃⌥→/← Phase · ⌃⌥P Pivot · ⌃⌥H ausblenden",
                       "Freely resize width & height from any edge · ⌃⌥B Board Hex · ⌃⌥F Live Check · ⌃⌥L Lock · ⌃⌥→/← Phase · ⌃⌥P Pivot · ⌃⌥H Hide", s))
                    .font(.system(size: 11.5)).foregroundStyle(.secondary)
            }.padding(24)
        }
    }
}

struct Rahmen: View {
    var body: some View {
        ZStack {
            Color.orange.opacity(0.15)
            Rectangle().strokeBorder(Color.orange, lineWidth: 3)
        }
    }
}
