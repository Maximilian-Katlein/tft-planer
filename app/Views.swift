import SwiftUI

let tinte = Color(red: 0.09, green: 0.125, blue: 0.17)

/// Responsive wrapping flow layout for unit portraits, item kits, and buy chips at any overlay width.
struct FlowLayout: Layout {
    var spacing: CGFloat = 6
    var lineSpacing: CGFloat = 5
    var mittig = false

    func lage(_ groessen: [CGSize], breite: CGFloat) -> (punkte: [CGPoint], groesse: CGSize) {
        var punkte: [CGPoint] = []
        var x: CGFloat = 0, y: CGFloat = 0, lineH: CGFloat = 0, usedW: CGFloat = 0
        var anfang = 0
        func mitte() {
            guard mittig else { return }
            for i in anfang..<punkte.count { punkte[i].y += (lineH - groessen[i].height) / 2 }
            anfang = punkte.count
        }
        for sz in groessen {
            if x > 0 && x + sz.width > breite + 1 {
                mitte()
                x = 0
                y += lineH + lineSpacing
                lineH = 0
            }
            punkte.append(CGPoint(x: x, y: y))
            usedW = max(usedW, x + sz.width)
            lineH = max(lineH, sz.height)
            x += sz.width + spacing
        }
        mitte()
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
    @Environment(\.overlayStil) private var stil

    private func bild(_ n: String, _ g: CGFloat = 22) -> some View {
        Image(nsImage: Daten.bild(n)).resizable().frame(width: g * skala, height: g * skala)
            .clipShape(RoundedRectangle(cornerRadius: 4)).help(ItemBuch.name(n))
    }

    private func wort(_ t: String, _ farbe: Color? = nil) -> some View {
        Text(t).font(.system(size: 11.5 * skala, weight: .bold)).foregroundStyle(farbe.map(stil.schrift) ?? stil.text).fixedSize()
    }

    private func ziel(_ s: ItemSchritt) -> some View {
        HStack(spacing: 4 * skala) {
            bild(s.item.bild)
            Image(systemName: "arrow.right").font(.system(size: 9 * skala, weight: .bold)).foregroundStyle(stil.zweit)
            UnitBild(unit: s.unit, groesse: 22 * skala)
        }
    }

    @ViewBuilder private func schritt(_ s: ItemSchritt) -> some View {
        HStack(spacing: 4 * skala) {
            if case .bauen(let a, let b) = s.status {
                wort(L("Bauen", "Build", sprache), stil.orange)
                bild(a, 18); wort("+"); bild(b, 18); wort("=")
            } else {
                wort(L("Anlegen", "Equip", sprache), stil.orange)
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
                wort(L("Alle Items dieser Phase sitzen.", "All items for this phase are done.", sprache), stil.gruen)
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
    @Environment(\.overlayStil) private var stil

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

    private var vertikalModus: Bool { verfuegbareBreite < 470 * max(1, fontSkala) && !schmal }

    @ViewBuilder private func itemHinweis(_ f: CGFloat) -> some View {
        if let itemRat {
            BauZeile(rat: itemRat, sprache: sprache, skala: f)
        } else if let t = phase.itemText {
            Text(t.text(sprache)).font(.system(size: 11.5 * f)).fixedSize(horizontal: false, vertical: true)
        }
    }

    var body: some View {
        let f = min(max(fontSkala, schriftBereich.lowerBound), schriftBereich.upperBound)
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
                            .font(.system(size: 11 * f)).foregroundStyle(stil.zweit)
                            .fixedSize(horizontal: false, vertical: true)
                    }
                    .padding(.horizontal, 12).padding(.vertical, 8).modifier(Lesbar(stil: stil))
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
                            .font(.system(size: 13 * f, weight: .semibold)).lineLimit(2).minimumScaleFactor(0.85)
                            .padding(.horizontal, 12).padding(.vertical, 5)
                            .frame(maxWidth: .infinity, alignment: .leading).modifier(Lesbar(stil: stil))
                    } else {
                        VStack(alignment: .leading, spacing: 6) {
                            HStack(alignment: .firstTextBaseline, spacing: 8) {
                                Text(phase.ziel)
                                    .font(.system(size: 14 * f, weight: .semibold))
                                    .fixedSize(horizontal: false, vertical: true)
                                Spacer(minLength: 4)
                                Text("→ \(danach)")
                                    .font(.system(size: 11 * f, weight: .medium))
                                    .foregroundStyle(stil.zweit).lineLimit(1)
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
                                    .font(.system(size: 11 * f)).foregroundStyle(stil.zweit)
                                    .lineLimit(1).minimumScaleFactor(0.75)
                            }
                            itemHinweis(f)
                        }
                        .padding(.horizontal, 12).padding(.vertical, 8)
                        .frame(maxWidth: .infinity, alignment: .leading).modifier(Lesbar(stil: stil))
                    }
                }
                .fixedSize(horizontal: false, vertical: true)
            }
        }
        .foregroundStyle(stil.text)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(Color.white.opacity(stil.deckkraft))
        .clipShape(RoundedRectangle(cornerRadius: 11))
        .environment(\.colorScheme, stil.hell ? .dark : .light)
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
        guard let z = zustand, let p = window as? Panel else { return }
        let jetzt = NSEvent.mouseLocation
        let dx = jetzt.x - startMaus.x
        MainActor.assumeIsolated {
            z.setzeBreite(p, startGroesse.width + dx)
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

private struct InhaltHoehe: PreferenceKey {
    static let defaultValue: CGFloat = 0
    static func reduce(value: inout CGFloat, nextValue: () -> CGFloat) { value = max(value, nextValue()) }
}

struct OverlayFenster: View {
    @ObservedObject var z: Zustand
    let teil: OverlayTeil

    private func plan(_ breite: CGFloat, schmal: Bool, skala: CGFloat = 1) -> some View {
        Leiste(
            comp: z.comp.fuer(z.sprache),
            index: z.phase,
            runde: z.vonHand ? nil : z.runde?.text,
            schmal: schmal,
            sprache: z.sprache,
            fontSkala: z.skala * skala,
            verfuegbareBreite: breite,
            wechselText: z.wechsel?.hinweis(Daten.plan.comps, z.sprache),
            itemRat: z.itemRat
        )
    }

    private func anweisung(_ breite: CGFloat, skala: CGFloat = 1) -> some View {
        LiveFeedbackZeile(
            comp: z.comp.fuer(z.sprache),
            rat: z.teilRat ?? z.rat,
            shopTreffer: z.startLage?.kaeufe ?? z.shopTreffer,
            ocrStand: z.ocrStand,
            laedt: z.coachLaedt,
            fehler: z.coachFehler,
            modell: z.modell,
            autoBeiRunde: z.autoBeiRunde,
            schmal: z.schmal,
            sprache: z.sprache,
            fontSkala: z.skala * skala,
            verfuegbareBreite: breite,
            sofortTipp: z.teilRat == nil ? z.sofortTipp : nil,
            verkauf: z.verkauf,
            gewechselt: z.wechsel != nil && z.rat?.pivotCompIndex == z.compIndex,
            itemRat: z.itemRat,
            werkzeuge: z.werkzeuge,
            itemLage: z.itemLage,
            fehlt: z.startLage == nil ? z.fehlt : [],
            gesperrt: z.freischaltungen,
            serie: z.serie,
            start: z.startLage,
            rivalen: z.rivalenWarnung,
            karte: z.stellung.karte,
            prognose: z.prognose,
            stellung: z.stellung.rat,
            liste: z.einkaufsliste,
            augmentWahl: z.augmentWahl,
            augment: z.augmentDieserRunde,
            brett: z.brettLage,
            engine: z.mitEngine,
            engineFehlt: z.engineFehlt,
            kiFehler: z.engineKiFehler != nil,
            richtungWahl: { z.waehleRichtung($0) }
        )
    }

    private func zugKarte(_ zug: Zugplan, _ lage: ZugLage, _ breite: CGFloat, skala: CGFloat = 1) -> some View {
        ZugKarte(plan: zug, lage: lage, breite: breite, f: z.skala * skala, schmal: z.schmal, sprache: z.sprache, stil: OverlayStil(deckkraft: z.deckkraft))
    }

    private func wegKarte(_ zug: Zugplan, _ breite: CGFloat, skala: CGFloat = 1) -> some View {
        let f = z.skala * skala, stil = OverlayStil(deckkraft: z.deckkraft)
        return WegKarte(weg: zug.weg, breite: breite, f: f, senkrecht: z.schmal || breite < 460 * f, sprache: z.sprache, stil: stil,
                        richtungen: z.rat?.rechnung?.richtungen ?? [], waehle: { z.waehleRichtung($0) })
            .background(Color.white.opacity(stil.deckkraft))
            .clipShape(RoundedRectangle(cornerRadius: 11))
    }

    var body: some View {
        GeometryReader { geo in
            let b = geo.size.width
            let zug = z.zuganzeige
            let lage = zug != nil && teil == .coach ? ZugLage.von(z) : nil
            let griffRand = lage.map { z.schmal ? 0 : max(0, b - ZugKarte.breite($0, z.skala)) } ?? 0
            ZStack(alignment: .bottomTrailing) {
                Group {
                    switch teil {
                    case .coach where zug != nil && z.schmal: zugKarte(zug!, lage!, b)
                    case .coach where zug != nil:
                        ViewThatFits(in: .vertical) {
                            zugKarte(zug!, lage!, b)
                            zugKarte(zug!, lage!, b, skala: 0.85)
                            zugKarte(zug!, lage!, b, skala: 0.7)
                        }
                    case .plan where zug != nil && z.schmal: wegKarte(zug!, b)
                    case .plan where zug != nil:
                        ViewThatFits(in: .vertical) {
                            wegKarte(zug!, b)
                            wegKarte(zug!, b, skala: 0.85)
                            wegKarte(zug!, b, skala: 0.7)
                        }
                    case .coach where z.schmal: anweisung(b)
                    case .coach:
                        ViewThatFits(in: .vertical) {
                            anweisung(b)
                            anweisung(b, skala: 0.85)
                            anweisung(b, skala: 0.7)
                        }
                    case .plan where z.schmal: plan(b, schmal: true)
                    case .plan:
                        ViewThatFits(in: .vertical) {
                            plan(b, schmal: false)
                            plan(b, schmal: false, skala: 0.85)
                            plan(b, schmal: true)
                        }
                    }
                }
                .background(GeometryReader { Color.clear.preference(key: InhaltHoehe.self, value: $0.size.height) })
                .frame(width: b, height: z.hoechstens(teil), alignment: .topLeading)
                .frame(width: b, height: geo.size.height, alignment: .topLeading)

                if !z.gesperrt {
                    GroessenGriffView(z: z)
                        .frame(width: 22, height: 22)
                        .help(L("Breite hier oder an den Seiten ziehen, die Höhe folgt dem Inhalt", "Drag here or at the sides to set the width, the height follows the content", z.sprache))
                        .background(GeometryReader { g in Color.clear.preference(key: KlickFlaechen.self, value: griffRand > 0 ? [g.frame(in: .global)] : []) })
                        .padding(.trailing, griffRand)
                }
            }
        }
        .onPreferenceChange(InhaltHoehe.self) { h in MainActor.assumeIsolated { z.passeHoeheAn(teil, h) } }
        .onPreferenceChange(KlickFlaechen.self) { f in MainActor.assumeIsolated { z.merkeKlickFlaechen(teil, f) } }
        .environment(\.overlayStil, OverlayStil(deckkraft: z.deckkraft))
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
