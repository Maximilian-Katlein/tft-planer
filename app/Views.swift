import SwiftUI

let tinte = Color(red: 0.09, green: 0.125, blue: 0.17)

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
    var body: some View {
        HStack(spacing: kompakt ? 3 : 5) {
            UnitBild(unit: kit.unit, groesse: kompakt ? 24 : 42).padding(.trailing, kompakt ? 2 : 5)
            ForEach(Array(kit.items.enumerated()), id: \.offset) { _, i in
                Image(nsImage: Daten.bild(i.bild)).resizable()
                    .frame(width: kompakt ? 22 : 42, height: kompakt ? 22 : 42)
                    .clipShape(RoundedRectangle(cornerRadius: kompakt ? 4 : 7)).help(i.name)
            }
        }
    }
}

struct KaufChip: View {
    let unit: UnitInfo
    var body: some View {
        HStack(spacing: 4) {
            UnitBild(unit: unit, groesse: 19)
            Text(unit.name).font(.system(size: 11.5, weight: .semibold)).lineLimit(1)
        }
        .padding(.leading, 2).padding(.trailing, 6).padding(.vertical, 2)
        .background(Color(red: 0.90, green: 0.96, blue: 0.92))
        .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Color(red: 0.10, green: 0.48, blue: 0.26).opacity(0.35), lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}

struct TextKaufChip: View {
    let name: String
    var body: some View {
        Text(name)
            .font(.system(size: 11.5, weight: .semibold)).lineLimit(1)
            .padding(.horizontal, 6).padding(.vertical, 2)
            .background(Color(red: 0.90, green: 0.96, blue: 0.92))
            .overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(Color(red: 0.10, green: 0.48, blue: 0.26).opacity(0.35), lineWidth: 1))
            .clipShape(RoundedRectangle(cornerRadius: 6))
    }
}

struct Leiste: View {
    let comp: Comp; let index: Int; let runde: String?; let schmal: Bool
    var phase: Phase { comp.phasen[index] }
    var danach: String {
        guard index + 1 < comp.phasen.count else { return "Endboard" }
        let n = comp.phasen[index + 1]
        return "\(n.ab) \(n.kurz)"
    }
    var body: some View {
        HStack(spacing: 0) {
            VStack(spacing: 1) {
                Text(runde ?? phase.ab).font(.system(size: schmal ? 19 : 26, weight: .bold).monospacedDigit())
                if !schmal {
                    Text(phase.aktion).font(.system(size: 13, weight: .semibold))
                    Text(comp.items[0].unit.name).font(.system(size: 11)).opacity(0.92).lineLimit(1).minimumScaleFactor(0.8)
                }
            }
            .foregroundStyle(.white).frame(width: schmal ? 64 : 84).frame(maxHeight: .infinity)
            .background(aktionsfarbe(phase.aktion))

            if schmal {
                Text(phase.ziel)
                    .font(.system(size: 13.5, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.75)
                    .padding(.horizontal, 12).frame(maxWidth: .infinity, alignment: .leading)
            } else {
                VStack(alignment: .leading, spacing: 6) {
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text(phase.ziel)
                            .font(.system(size: 14.5, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.75)
                        Spacer(minLength: 4)
                        Text("→ \(danach)")
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundStyle(.secondary).lineLimit(1)
                    }
                    HStack(spacing: 6) {
                        ForEach(phase.board, id: \.self) { u in
                            VStack(spacing: 1.5) {
                                UnitBild(unit: u, groesse: 37)
                                Text(u.name).font(.system(size: 11)).lineLimit(1).minimumScaleFactor(0.7)
                            }.frame(width: 52)
                        }
                    }
                    HStack(spacing: 12) {
                        ForEach(comp.items, id: \.self) { KitZeile(kit: $0, kompakt: true) }
                        Spacer(minLength: 4)
                        Text("Pivot: \(comp.pivotKurz)")
                            .font(.system(size: 11.5)).foregroundStyle(.secondary)
                            .lineLimit(1).minimumScaleFactor(0.78)
                    }
                }
                .padding(.horizontal, 14).padding(.vertical, 8)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .foregroundStyle(tinte)
        .frame(width: schmal ? 500 : 680, height: schmal ? 40 : 126)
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

    private var badgeFarbe: Color {
        if let rat { return rat.aktion.farbe }
        if !shopTreffer.isEmpty { return LiveAktion.kaufen.farbe }
        return LiveAktion.halten.farbe
    }

    private var badgeTitel: String {
        if laedt { return "Prüfe…" }
        if let rat { return rat.aktion.titel }
        if !shopTreffer.isEmpty { return "Shop" }
        return "Live"
    }

    private var standZeile1: String? {
        var t: [String] = []
        if let l = rat?.level ?? ocrStand?.level { t.append("Lv \(l)") }
        if let g = rat?.gold ?? ocrStand?.gold { t.append("\(g)g") }
        return t.isEmpty ? nil : t.joined(separator: " · ")
    }

    private var standZeile2: String? {
        rat?.hp.map { "\($0) HP" }
    }

    private var gezeigteUnits: [UnitInfo] {
        var erg: [UnitInfo] = []
        var gesehen = Set<String>()
        for u in (rat?.kaufUnits ?? []) + shopTreffer where gesehen.insert(u.bild).inserted {
            erg.append(u)
        }
        return Array(erg.prefix(4))
    }

    private var freieKaeufe: [String] {
        Array((rat?.unzugeordneteKaeufe ?? []).prefix(2))
    }

    private var haupttext: String {
        if let rat { return rat.empfehlung }
        if let fehler { return fehler }
        if !shopTreffer.isEmpty {
            return "Passende Units im Shop — ⌃⌥F für volle Board- & Pivot-Analyse"
        }
        return autoBeiRunde
            ? "Coach (\(modell.titel)) bereit — prüft bei Rundenwechsel & per ⌃⌥F"
            : "Coach (\(modell.titel)) bereit — ⌃⌥F für sofortige Empfehlung"
    }

    var body: some View {
        HStack(spacing: 0) {
            VStack(spacing: 1) {
                HStack(spacing: 3) {
                    if laedt {
                        Image(systemName: "sparkle")
                            .font(.system(size: schmal ? 10 : 11, weight: .bold))
                            .symbolEffect(.pulse, isActive: laedt)
                    }
                    Text(badgeTitel).font(.system(size: schmal ? 11.5 : 13.5, weight: .bold)).lineLimit(1)
                }
                if !schmal {
                    if let s1 = standZeile1 {
                        Text(s1).font(.system(size: 10.5, weight: .semibold).monospacedDigit()).opacity(0.92).lineLimit(1)
                    }
                    if let s2 = standZeile2 {
                        Text(s2).font(.system(size: 10, weight: .medium).monospacedDigit()).opacity(0.88).lineLimit(1)
                    }
                }
            }
            .foregroundStyle(.white)
            .frame(width: schmal ? 64 : 84)
            .frame(maxHeight: .infinity)
            .background(badgeFarbe)

            if schmal {
                HStack(spacing: 6) {
                    if !gezeigteUnits.isEmpty {
                        HStack(spacing: 3) {
                            ForEach(gezeigteUnits.prefix(2), id: \.self) { KaufChip(unit: $0) }
                        }
                    }
                    Text(haupttext)
                        .font(.system(size: 11.5, weight: .medium))
                        .foregroundStyle(fehler != nil && rat == nil ? Color(red: 0.72, green: 0.12, blue: 0.16) : tinte)
                        .lineLimit(1).minimumScaleFactor(0.8)
                    Spacer(minLength: 2)
                    if let rat, rat.pivot.empfohlen {
                        Text("Pivot ⌃⌥P")
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundStyle(.white)
                            .padding(.horizontal, 6).padding(.vertical, 3)
                            .background(LiveAktion.pivot.farbe)
                            .clipShape(RoundedRectangle(cornerRadius: 5))
                    }
                }
                .padding(.horizontal, 10)
                .frame(maxWidth: .infinity, alignment: .leading)
            } else {
                VStack(alignment: .leading, spacing: 5) {
                    HStack(spacing: 5) {
                        if !gezeigteUnits.isEmpty || !freieKaeufe.isEmpty {
                            Text(rat != nil ? "Kaufen:" : "Shop:")
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundStyle(Color(red: 0.10, green: 0.48, blue: 0.26))
                            ForEach(gezeigteUnits, id: \.self) { KaufChip(unit: $0) }
                            ForEach(freieKaeufe, id: \.self) { TextKaufChip(name: $0) }
                        } else {
                            Text(rat != nil ? "Live-Empfehlung" : "Coach · \(modell.titel)")
                                .font(.system(size: 11.5, weight: .bold))
                                .foregroundStyle(.secondary)
                        }
                        Spacer(minLength: 4)
                        pivotPill
                    }
                    Text(haupttext)
                        .font(.system(size: 13.5, weight: .semibold))
                        .foregroundStyle(fehler != nil && rat == nil ? Color(red: 0.72, green: 0.12, blue: 0.16) : tinte)
                        .lineLimit(2).minimumScaleFactor(0.85)
                    if let rat, (rat.itemsTipp != nil || rat.boardTipp != nil || !rat.pivot.grund.isEmpty) {
                        Divider().opacity(0.5)
                        HStack(spacing: 12) {
                            if let items = rat.itemsTipp {
                                HStack(spacing: 4) {
                                    Text("Items:").font(.system(size: 11, weight: .bold)).foregroundStyle(Color(red: 0.11, green: 0.37, blue: 0.82))
                                    Text(items).font(.system(size: 11.5)).lineLimit(1).minimumScaleFactor(0.8)
                                }
                            }
                            if let board = rat.boardTipp {
                                HStack(spacing: 4) {
                                    Text("Board:").font(.system(size: 11, weight: .bold)).foregroundStyle(Color(red: 0.72, green: 0.29, blue: 0))
                                    Text(board).font(.system(size: 11.5)).lineLimit(1).minimumScaleFactor(0.8)
                                }
                            }
                            if rat.itemsTipp == nil && rat.boardTipp == nil && !rat.pivot.grund.isEmpty {
                                Text(rat.pivot.grund).font(.system(size: 11.5)).foregroundStyle(.secondary).lineLimit(1)
                            }
                            Spacer(minLength: 0)
                        }
                    }
                }
                .padding(.horizontal, 14).padding(.vertical, 8)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .foregroundStyle(tinte)
        .frame(width: schmal ? 500 : 680, height: schmal ? 36 : 108)
        .background(rat?.pivot.empfohlen == true ? Color(red: 1.0, green: 0.96, blue: 0.96, opacity: 0.96) : Color.white.opacity(0.95))
        .clipShape(RoundedRectangle(cornerRadius: 11))
        .environment(\.colorScheme, .light)
    }

    @ViewBuilder private var pivotPill: some View {
        if let rat, rat.pivot.empfohlen {
            HStack(spacing: 4) {
                Text("Pivot → \(rat.pivot.comp ?? comp.pivotKurz)")
                    .font(.system(size: 11, weight: .bold)).lineLimit(1).minimumScaleFactor(0.8)
                Text("⌃⌥P")
                    .font(.system(size: 10, weight: .bold).monospacedDigit())
                    .padding(.horizontal, 4).padding(.vertical, 1)
                    .background(Color.white.opacity(0.22))
                    .clipShape(RoundedRectangle(cornerRadius: 3))
            }
            .foregroundStyle(.white)
            .padding(.horizontal, 7).padding(.vertical, 3)
            .background(LiveAktion.pivot.farbe)
            .clipShape(RoundedRectangle(cornerRadius: 6))
        } else if let rat {
            HStack(spacing: 5) {
                Text("Bleiben")
                    .font(.system(size: 11, weight: .bold))
                    .foregroundStyle(Color(red: 0.10, green: 0.48, blue: 0.26))
                if let ms = rat.dauerMs {
                    Text(String(format: "%.1fs · ⌃⌥F", Double(ms) / 1000))
                        .font(.system(size: 10.5).monospacedDigit())
                        .foregroundStyle(.secondary)
                }
            }
        } else {
            Text("⌃⌥F").font(.system(size: 10.5, weight: .semibold)).foregroundStyle(.secondary)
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
    private var startSkala: Double = 1.0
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
        startSkala = zustand?.skala ?? 1.0
    }

    override func mouseDragged(with event: NSEvent) {
        guard let z = zustand else { return }
        let jetzt = NSEvent.mouseLocation
        let dx = jetzt.x - startMaus.x
        let dy = startMaus.y - jetzt.y
        let basis = z.overlayBasisGroesse
        let sX = (Double(basis.width) * startSkala + Double(dx)) / Double(basis.width)
        let sY = (Double(basis.height) * startSkala + Double(dy)) / Double(basis.height)
        let roh = abs(dx) >= abs(dy) ? sX : sY
        let neu = min(max(roh, 0.5), 1.4)
        MainActor.assumeIsolated { z.skala = neu }
    }

    override func draw(_ dirtyRect: NSRect) {
        let alpha: CGFloat = hover ? 0.75 : 0.34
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
        let basis = z.overlayBasisGroesse
        ZStack(alignment: .bottomTrailing) {
            VStack(alignment: .leading, spacing: 5) {
                Leiste(comp: z.comp, index: z.phase, runde: z.vonHand ? nil : z.runde?.text, schmal: z.schmal)
                if z.liveAktiv {
                    LiveFeedbackZeile(
                        comp: z.comp,
                        rat: z.rat,
                        shopTreffer: z.shopTreffer,
                        ocrStand: z.ocrStand,
                        laedt: z.coachLaedt,
                        fehler: z.coachFehler,
                        modell: z.modell,
                        autoBeiRunde: z.autoBeiRunde,
                        schmal: z.schmal
                    )
                }
            }
            .scaleEffect(z.skala, anchor: .topLeading)
            .frame(width: basis.width * z.skala, height: basis.height * z.skala, alignment: .topLeading)

            if !z.gesperrt {
                GroessenGriffView(z: z)
                    .frame(width: 22, height: 22)
                    .help("Ziehen zum Vergrößern/Verkleinern")
            }
        }
        .frame(width: basis.width * z.skala, height: basis.height * z.skala, alignment: .topLeading)
    }
}

struct PhasenZeile: View {
    let p: Phase
    var body: some View {
        HStack(alignment: .center, spacing: 16) {
            Text(p.ab).font(.system(size: 20, weight: .bold).monospacedDigit()).foregroundStyle(.white)
                .frame(width: 58, height: 40).background(aktionsfarbe(p.aktion)).clipShape(RoundedRectangle(cornerRadius: 8))
            VStack(alignment: .leading, spacing: 6) {
                Text(p.ziel).font(.system(size: 15, weight: .medium)).fixedSize(horizontal: false, vertical: true)
                HStack(spacing: 5) { ForEach(p.board, id: \.self) { UnitBild(unit: $0, groesse: 34).help($0.name) } }
            }
        }
    }
}

struct Hauptfenster: View {
    @ObservedObject var z: Zustand
    var body: some View {
        HStack(spacing: 0) {
            VStack(alignment: .leading, spacing: 4) {
                Text("Comps").font(.system(size: 26, weight: .bold)).padding(.bottom, 10)
                ForEach(Array(Daten.plan.comps.enumerated()), id: \.offset) { i, c in
                    Button { z.waehle(i) } label: {
                        HStack {
                            UnitBild(unit: c.items[0].unit, groesse: 40)
                            VStack(alignment: .leading) {
                                Text(c.name).font(.system(size: 15, weight: .semibold))
                                Text("\(c.stil), Schnitt \(c.schnitt.replacingOccurrences(of: ".", with: ","))").font(.system(size: 13))
                            }
                            Spacer()
                        }
                        .padding(8).contentShape(Rectangle())
                        .background(z.compIndex == i ? Color(red: 0.87, green: 0.92, blue: 1) : .clear)
                        .clipShape(RoundedRectangle(cornerRadius: 10))
                    }.buttonStyle(.plain)
                }
                Spacer()
                Text("Patch \(Daten.plan.patch), Stand \(Daten.plan.stand)").font(.system(size: 13))
            }
            .padding(24).frame(width: 300)
            Divider()
            VStack(alignment: .leading, spacing: 16) {
                HStack {
                    Text(z.comp.name).font(.system(size: 26, weight: .bold))
                    Spacer()
                    Button(z.kopiert ? "Kopiert" : "Team-Code kopieren") { z.kopiere() }.controlSize(.large)
                    Button(z.laeuft ? "Leiste beenden" : "Leiste starten") { z.laeuft ? z.stopp() : z.start() }
                        .controlSize(.large).buttonStyle(.borderedProminent)
                }
                Text(z.comp.start).font(.system(size: 15))
                HStack(spacing: 32) { ForEach(z.comp.items, id: \.self) { KitZeile(kit: $0) } }
                ScrollView {
                    VStack(alignment: .leading, spacing: 15) {
                        ForEach(z.comp.phasen, id: \.self) { PhasenZeile(p: $0) }
                        Text("Pivot").font(.system(size: 17, weight: .bold)).padding(.top, 4)
                        Text(z.comp.pivot).font(.system(size: 15))
                    }.frame(maxWidth: .infinity, alignment: .leading)
                }
                Divider()
                HStack(spacing: 14) {
                    Toggle("Live-Feedback", isOn: $z.liveAktiv).toggleStyle(.checkbox)
                    Toggle("Auto bei Rundenwechsel", isOn: $z.autoBeiRunde).toggleStyle(.checkbox).disabled(!z.liveAktiv)
                    Picker("", selection: $z.modell) {
                        ForEach(CoachModell.allCases) { m in Text(m.titel).tag(m) }
                    }
                    .pickerStyle(.segmented).frame(width: 145).disabled(!z.liveAktiv)
                    Spacer()
                    Button(z.coachLaedt ? "Prüfe…" : "Jetzt prüfen (⌃⌥F)") { z.liveAnalyse(grund: "Manuell") }
                        .disabled(!z.liveAktiv || z.coachLaedt)
                }
                HStack(spacing: 14) {
                    Button(z.einrichten ? "Fertig" : "Runden-Rahmen") { z.einrichtenUmschalten() }
                    Toggle("Sperren", isOn: $z.gesperrt).toggleStyle(.checkbox)
                        .help("Overlay klickdurchlässig sperren (⌃⌥L)")
                    Text("Größe"); Slider(value: $z.skala, in: 0.5...1.4).frame(width: 120)
                    Spacer()
                    Text(z.status).font(.system(size: 13)).lineLimit(2)
                }
                Text("Overlay direkt ziehen & rechts unten skalieren · ⌃⌥F Live-Check · ⌃⌥L Sperren · ⌃⌥→/← Phase · ⌃⌥↓ schmal · ⌃⌥P Pivot · ⌃⌥H ausblenden")
                    .font(.system(size: 12))
            }.padding(24)
        }
        .foregroundStyle(tinte).background(Color.white).environment(\.colorScheme, .light)
        .frame(width: 1040, height: 780)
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
