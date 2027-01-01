import AppKit
import SwiftUI

struct Hauptfenster: View {
    @ObservedObject var z: Zustand
    @State private var runde: Int?
    @State private var filter: String?
    nonisolated static let groesse = NSSize(width: 1262, height: 822)
    nonisolated static let mindest = NSSize(width: 1084, height: 590)

    var body: some View {
        HStack(spacing: 0) {
            Seitenleiste(z: z, update: z.update)
            VStack(spacing: 0) {
                Group {
                    switch z.seite {
                    case .comps: CompsSeite(z: z, runde: $runde)
                    case .partien: PartienSeite(z: z, speicher: z.partien, analysen: z.analysen, rekorder: z.rekorder, filter: $filter)
                    case .analyse: AnalyseSeite(z: z, analysen: z.analysen, film: z.film)
                    case .chancen: ChancenSeite(z: z, speicher: z.partien)
                    case .einstellungen: EinstellungenSeite(z: z, update: z.update)
                    }
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
                if z.teilenFragen { TeilenFrage(z: z) }
            }
        }
        .frame(minWidth: Self.mindest.width, maxWidth: .infinity, minHeight: Self.mindest.height, maxHeight: .infinity)
        .font(ZugStil.normal(15, .medium))
        .foregroundStyle(ZugFarben.tinte).background(Color.white).environment(\.colorScheme, .light)
        .sheet(isPresented: $z.zeigeKontoSheet) { KontoUndMetaSheet(z: z) }
        .onChange(of: z.compIndex) { runde = nil }
        .onChange(of: z.comp.name) { runde = nil }
        .onChange(of: z.laeuft) { runde = nil }
        .onChange(of: z.phase) { if z.laeuft { runde = nil } }
    }
}

struct Seitenleiste: View {
    @ObservedObject var z: Zustand
    @ObservedObject var update: Updater
    @State private var suche = ""

    var body: some View {
        let s = z.sprache
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 10) {
                Signet()
                Text("TFT-Planer").font(ZugStil.breit(18))
                Spacer()
                zahnrad(s)
            }
            .padding(.leading, 8).padding(.bottom, 16)
            navigation(s).padding(.bottom, 14)
            Segmente(werte: CoachStil.allCases.map { $0 }, wahl: $z.coachStil, fuellt: true, titel: { $0.titel }, hinweis: { $0.hinweis(s) }, kennung: "coach")
                .padding(.bottom, 14)
            if z.mitEngine { suchfeld(s).padding(.bottom, 10) }
            ScrollView {
                VStack(spacing: 3) {
                    ForEach(z.mitEngine ? CompListe.engine(Daten.plan, rang: z.rang, suche: suche) : Daten.plan.reihenfolge(fuer: z.rang), id: \.self) { i in
                        CompKarte(z: z, index: i)
                    }
                }
                .id(z.planRevision)
            }
            .scrollBounceBehavior(.basedOnSize)
            VStack(alignment: .leading, spacing: 8) {
                Text(z.status).font(ZugStil.normal(13.5, .medium)).foregroundStyle(FensterFarben.leise).lineLimit(3).help(z.status)
                if case .bereit(let v) = update.stand {
                    Button(L("Patch \(v) installieren", "Install patch \(v)", s)) { z.installiereUpdate() }
                        .buttonStyle(FensterKnopf(art: .primaer))
                        .disabled(z.laeuft || z.partien.laeuft)
                }
            }
            .padding(.horizontal, 8).padding(.top, 12)
        }
        .padding(EdgeInsets(top: 20, leading: 16, bottom: 14, trailing: 16))
        .frame(width: 318)
        .frame(maxHeight: .infinity)
        .background(FensterFarben.seite)
    }

    private func zahnrad(_ s: Sprache) -> some View {
        let an = z.seite == .einstellungen
        return Button { z.seite = .einstellungen } label: {
            ZugStil.zeichen(FensterSymbole.zahnrad, 20, an ? .white : ZugFarben.tinte)
                .frame(width: 40, height: 40)
                .background(an ? ZugFarben.violett : .clear, in: RoundedRectangle(cornerRadius: 9))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(Seite.einstellungen.titel(s))
        .accessibilityLabel(Seite.einstellungen.titel(s))
        .marke("nav.einstellungen")
    }

    private func navigation(_ s: Sprache) -> some View {
        let seiten: [Seite] = [.comps, .chancen, .partien, .analyse].filter { $0 != .chancen || z.chancenAn }
        return LazyVGrid(columns: [GridItem(.flexible(), spacing: 2), GridItem(.flexible(), spacing: 2)], spacing: 2) {
            ForEach(seiten) { seite in
                let an = z.seite == seite
                Button { z.seite = seite } label: {
                    HStack(spacing: 9) {
                        ZugStil.zeichen(seite.zeichen, 19, an ? .white : ZugFarben.tinte)
                        Text(seite.titel(s)).font(ZugStil.normal(16, .halb)).foregroundStyle(an ? .white : ZugFarben.tinte).lineLimit(1)
                        Spacer(minLength: 0)
                    }
                    .padding(.leading, 12).frame(height: 42)
                    .background(an ? ZugFarben.violett : .clear, in: RoundedRectangle(cornerRadius: 9))
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(an ? .isSelected : [])
                .marke("nav.\(seite.rawValue)")
            }
        }
    }

    private func suchfeld(_ s: Sprache) -> some View {
        TextField("", text: $suche, prompt: Text(L("Comp suchen", "Search comps", s)).foregroundColor(FensterFarben.leise))
            .textFieldStyle(.plain)
            .font(ZugStil.normal(15, .medium))
            .padding(.horizontal, 12)
            .frame(height: 38)
            .background(Color.white, in: RoundedRectangle(cornerRadius: 9))
            .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(FensterFarben.rand))
            .accessibilityLabel(L("Comp suchen", "Search comps", s))
    }
}

func schnittText(_ c: Comp, _ rang: Rang, _ s: Sprache) -> String {
    var t = c.schnitt(fuer: rang)
    if let wert = Double(t) { t = String(format: "%.2f", wert) }
    return s == .de ? t.replacingOccurrences(of: ".", with: ",") : t
}

struct CompKarte: View {
    @ObservedObject var z: Zustand
    let index: Int

    var body: some View {
        if Daten.plan.comps.indices.contains(index) { karte }
    }

    private var karte: some View {
        let s = z.sprache, c = Daten.plan.comps[index].fuer(s)
        let gewaehlt = z.compIndex == index
        let schnitt = schnittText(c, z.rang, s)
        let stufe = z.mitEngine ? CompListe.stufe(c).map { L("Stufe \($0), ", "Tier \($0), ", s) } ?? "" : ""
        return Button {
            z.waehle(index)
            z.seite = .comps
        } label: {
            ZStack(alignment: .bottom) {
                FensterFarben.nacht
                if let u = c.items.first?.unit { Ausschnitt(u.bild, 0, 0.16, 1, 0.28) }
                LinearGradient(colors: [FensterFarben.tief.opacity(20 / 255), FensterFarben.tief.opacity(238 / 255)], startPoint: .top, endPoint: .bottom)
                HStack(alignment: .bottom, spacing: 8) {
                    VStack(alignment: .leading, spacing: 0) {
                        Text(c.name).font(ZugStil.normal(16)).lineLimit(1)
                        Text(stufe + c.stil).font(ZugStil.normal(13.5, .medium)).lineLimit(1)
                    }
                    Spacer(minLength: 0)
                    Text(schnitt).font(ZugStil.normal(17)).monospacedDigit().fixedSize().help(L("Platz im Schnitt", "Average place", s))
                }
                .foregroundStyle(.white)
                .padding(.horizontal, 12).padding(.bottom, 8)
            }
            .frame(height: 74)
            .clipShape(RoundedRectangle(cornerRadius: 11))
            .padding(3)
            .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(gewaehlt ? ZugFarben.gelb : .clear, lineWidth: 3))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(c.name)
        .accessibilityLabel("\(c.name), \(stufe)\(c.stil), \(L("Schnitt", "average", s)) \(schnitt)")
        .accessibilityAddTraits(gewaehlt ? .isSelected : [])
        .marke("comp.\(index)")
        .overlay(alignment: .topTrailing) {
            if !z.mitEngine, let q = c.quelle { nadel(c, z.festeComps.contains(q), s) }
        }
    }

    private func nadel(_ c: Comp, _ fest: Bool, _ s: Sprache) -> some View {
        let hinweis = fest ? L("Angeheftet: bleibt bei jedem Meta-Check", "Pinned: stays after every meta check", s) : L("Anheften: beim Meta-Check behalten", "Pin: keep after a meta check", s)
        return Button { z.schalteFest(c) } label: {
            ZugStil.zeichen(FensterSymbole.nadel, 15, fest ? ZugFarben.gelb : .white)
                .frame(width: 26, height: 26)
                .background(ZugFarben.tinte.opacity(0.72), in: RoundedRectangle(cornerRadius: 7))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .padding(12)
        .help(hinweis)
        .accessibilityLabel(hinweis)
        .marke("nadel.\(index)")
    }
}

struct CompsSeite: View {
    @ObservedObject var z: Zustand
    @Binding var runde: Int?

    var body: some View {
        let s = z.sprache
        let comp = z.comp.fuer(s)
        let letzte = max(0, comp.phasen.count - 1)
        let i = min(max(0, runde ?? (z.laeuft ? z.phase : letzte)), letzte)
        VStack(alignment: .leading, spacing: 0) {
            kopf(comp, s)
            if !comp.phasen.isEmpty {
                runden(comp, i).padding(.top, 14).padding(.bottom, 18)
                ScrollView {
                    inhalt(comp, i, s).frame(maxWidth: .infinity, alignment: .leading).padding(.trailing, 10).padding(.bottom, 22)
                }
                .id(comp.name)
            }
        }
        .padding(.top, 22).padding(.horizontal, 26)
    }

    private func kopf(_ comp: Comp, _ s: Sprache) -> some View {
        let schnitt = schnittText(comp, z.rang, s)
        return ZStack(alignment: .topLeading) {
            LinearGradient(colors: [FensterFarben.nacht, ZugFarben.violett], startPoint: .leading, endPoint: .trailing)
            if let u = comp.items.first?.unit {
                Ausschnitt(u.bild, 0, 0.06, 1, 0.49)
                    .frame(width: 540)
                    .mask(LinearGradient(stops: [.init(color: .clear, location: 0), .init(color: .black.opacity(150 / 255), location: 0.28), .init(color: .black, location: 0.55)], startPoint: .leading, endPoint: .trailing))
                    .frame(maxWidth: .infinity, alignment: .trailing)
            }
            VStack(alignment: .leading, spacing: 8) {
                Text(comp.name).font(ZugStil.breit(comp.name.count > 18 ? 40 : 52)).lineLimit(2).lineSpacing(0)
                    .fixedSize(horizontal: false, vertical: true)
                    .frame(maxWidth: 520, alignment: .leading)
                Text(schnitt.isEmpty ? comp.stil : comp.stil + L(", Platz \(schnitt) im Schnitt", ", \(schnitt) average place", s))
                    .font(ZugStil.normal(17, .halb)).padding(.leading, 2)
            }
            .foregroundStyle(.white)
            .padding(.leading, 30).padding(.top, 24)
            knoepfe(s).padding(.leading, 30).padding(.bottom, 20).frame(maxHeight: .infinity, alignment: .bottomLeading)
        }
        .frame(height: 264)
        .clipShape(RoundedRectangle(cornerRadius: 12))
    }

    private func knoepfe(_ s: Sprache) -> some View {
        HStack(spacing: 10) {
            Button { z.laeuft ? z.stopp() : z.start() } label: {
                HStack(spacing: 9) {
                    ZugStil.zeichen(z.laeuft ? FensterSymbole.stopp : FensterSymbole.start, 16, ZugFarben.tinte)
                    Text(z.laeuft ? L("Overlay beenden", "Stop Overlay", s) : L("Overlay starten", "Start Overlay", s)).font(ZugStil.normal(17))
                }
                .padding(.horizontal, 6)
            }
            .buttonStyle(FensterKnopf(art: .gelb, hoehe: 46, schrift: 17))
            .marke("overlay")
            if z.laeuft {
                Button(z.coachLaedt ? L("Prüfe…", "Checking…", s) : L("Jetzt prüfen", "Check Now", s)) { z.liveAnalyse(grund: L("Manuell", "Manual", s)) }
                    .buttonStyle(FensterKnopf(art: .dunkel, hoehe: 46))
                    .disabled(!z.liveAktiv || z.coachLaedt)
                    .help("⌃⌥F")
            }
            Button(z.kopiert ? L("Kopiert", "Copied", s) : L("Team-Code kopieren", "Copy Team Code", s)) { z.kopiere() }
                .buttonStyle(FensterKnopf(art: .dunkel, hoehe: 46))
                .marke("teamcode")
        }
    }

    private func runden(_ comp: Comp, _ gewaehlt: Int) -> some View {
        HStack(spacing: 4) {
            ForEach(Array(comp.phasen.enumerated()), id: \.offset) { n, p in
                let an = n == gewaehlt
                Button { runde = n } label: {
                    VStack(alignment: .leading, spacing: 0) {
                        Text(p.ab).font(ZugStil.normal(18)).monospacedDigit()
                        Text(p.kurz).font(ZugStil.normal(13.5, .medium)).lineLimit(1)
                    }
                    .foregroundStyle(an ? .white : ZugFarben.tinte)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(EdgeInsets(top: 6, leading: 12, bottom: 7, trailing: 8))
                    .background(an ? ZugFarben.violett : .clear, in: RoundedRectangle(cornerRadius: 8))
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .help(p.kurz)
                .accessibilityLabel("\(p.ab) \(p.kurz)")
                .accessibilityAddTraits(an ? .isSelected : [])
                .marke("runde.\(n)")
            }
        }
        .padding(5)
        .background(FensterFarben.seite, in: RoundedRectangle(cornerRadius: 12))
    }

    private func inhalt(_ comp: Comp, _ i: Int, _ s: Sprache) -> some View {
        let phase = comp.phasen[i]
        let halter = phase.halter?.isEmpty == false && i < comp.phasen.count - 1
        return VStack(alignment: .leading, spacing: 0) {
            Text(phase.ziel).font(ZugStil.normal(20)).fixedSize(horizontal: false, vertical: true)
            if let t = phase.itemText { satz(t.text(s)).padding(.top, 4) }
            HStack(alignment: .center, spacing: 26) {
                Brettbild(plaetze: comp.aktuelleAufstellung(phaseIndex: i))
                    .frame(maxWidth: 600)
                    .layoutPriority(1)
                VStack(alignment: .leading, spacing: 16) {
                    ForEach(halter ? phase.halter ?? [] : comp.items, id: \.self) { kit in
                        HStack(spacing: 0) {
                            ZugStil.portraet(kit.unit, 54, 8).padding(.trailing, 10)
                            HStack(spacing: 6) { ForEach(Array(kit.items.enumerated()), id: \.offset) { _, it in item(it, 38, 7) } }
                        }
                    }
                }
                .fixedSize()
                .padding(.trailing, 14)
                .frame(maxWidth: .infinity, alignment: .trailing)
            }
            .padding(.top, 18).padding(.bottom, 22)
            if halter { zeile(L("Am Ende", "Final items", s)) { kits(comp.items.map { ($0.unit, $0.items) }) } }
            if let plan = comp.itemplan {
                if !plan.reihenfolge.isEmpty { zeile(L("Reihenfolge", "Build order", s)) { reihe(plan.reihenfolge, pfeile: true) } }
                if !plan.komponenten.isEmpty { zeile(L("Karussell", "Carousel", s)) { reihe(plan.komponenten, pfeile: false) } }
                if !plan.alternativen.isEmpty { zeile(L("Alternativen", "Alternatives", s)) { kits(plan.alternativen.map { ($0.unit, $0.items) }) } }
            }
            if !comp.start.trimmingCharacters(in: .whitespaces).isEmpty { zeile(L("Guter Start", "Good start", s), oben: true) { satz(comp.start) } }
            if !comp.pivot.trimmingCharacters(in: .whitespaces).isEmpty { zeile("Pivot", oben: true) { satz(comp.pivot) } }
        }
    }

    private func satz(_ t: String) -> some View {
        Text(t).font(ZugStil.normal(15.5, .medium)).fixedSize(horizontal: false, vertical: true)
    }

    private func zeile<V: View>(_ titel: String, oben: Bool = false, @ViewBuilder _ inhalt: () -> V) -> some View {
        HStack(alignment: oben ? .top : .center, spacing: 0) {
            Text(titel).font(ZugStil.normal(15.5)).frame(width: 124, alignment: .leading)
            inhalt().frame(maxWidth: .infinity, alignment: .leading)
        }
        .padding(.bottom, 12)
    }

    private func item(_ it: ItemInfo, _ groesse: CGFloat, _ radius: CGFloat) -> some View {
        ZugStil.bild(it.bild, groesse, radius).help(it.name).accessibilityLabel(it.name)
    }

    private func kits(_ l: [(UnitInfo, [ItemInfo])]) -> some View {
        FlowLayout(spacing: 22, lineSpacing: 4) {
            ForEach(Array(l.enumerated()), id: \.offset) { _, k in
                HStack(spacing: 0) {
                    ZugStil.portraet(k.0, 34, 6).padding(.trailing, 6)
                    HStack(spacing: 4) { ForEach(Array(k.1.enumerated()), id: \.offset) { _, it in item(it, 28, 5) } }
                }
            }
        }
    }

    private func reihe(_ items: [ItemInfo], pfeile: Bool) -> some View {
        FlowLayout(spacing: pfeile ? 0 : 5, lineSpacing: 5) {
            ForEach(Array(items.enumerated()), id: \.offset) { n, it in
                HStack(spacing: 0) {
                    if n > 0 && pfeile { ZugStil.zeichen(ZugSymbole.pfeil, 12, ZugFarben.tinte).padding(.horizontal, 6) }
                    item(it, 32, 6)
                }
            }
        }
    }
}

private struct Sechseck: Shape {
    func path(in r: CGRect) -> Path {
        Path { p in
            p.addLines([CGPoint(x: r.midX, y: r.minY), CGPoint(x: r.maxX, y: r.minY + r.height / 4), CGPoint(x: r.maxX, y: r.minY + r.height * 0.75), CGPoint(x: r.midX, y: r.maxY), CGPoint(x: r.minX, y: r.minY + r.height * 0.75), CGPoint(x: r.minX, y: r.minY + r.height / 4)])
            p.closeSubpath()
        }
    }
}

struct Brettbild: View {
    let plaetze: [HexPlatz]
    private static let feld: CGFloat = 74, spalte: CGFloat = 77, zeile: CGFloat = 66
    private static let hoch = feld * 2 / 3.0.squareRoot()
    private static let flaeche = CGSize(width: spalte * 7.5 - 3, height: zeile * 3 + hoch)

    var body: some View {
        GeometryReader { g in
            let k = g.size.width / Self.flaeche.width
            ZStack(alignment: .topLeading) {
                ForEach(0..<28, id: \.self) { n in
                    let r = n / 7, c = n % 7
                    hex(plaetze.first { $0.row == r && $0.col == c })
                        .frame(width: Self.feld * k, height: Self.hoch * k)
                        .offset(x: (CGFloat(c) * Self.spalte + (r % 2 == 1 ? Self.spalte / 2 : 0)) * k, y: CGFloat(r) * Self.zeile * k)
                }
            }
        }
        .aspectRatio(Self.flaeche.width / Self.flaeche.height, contentMode: .fit)
    }

    @ViewBuilder private func hex(_ p: HexPlatz?) -> some View {
        if let p {
            ZStack {
                FensterFarben.seite
                Ausschnitt(p.bild, 0.1, 0.02, 0.74, 0.85)
            }
            .clipShape(Sechseck())
            .contentShape(Sechseck())
            .help(p.name)
            .accessibilityElement()
            .accessibilityLabel(p.name)
        } else {
            Sechseck().fill(FensterFarben.seite)
        }
    }
}

struct TeilenFrage: View {
    @ObservedObject var z: Zustand

    var body: some View {
        let s = z.sprache
        HStack(spacing: 28) {
            VStack(alignment: .leading, spacing: 0) {
                Text(TeilenTexte.frage(s)).font(ZugStil.normal(17)).fixedSize(horizontal: false, vertical: true)
                Text(TeilenTexte.erklaerung(s)).fixedSize(horizontal: false, vertical: true).padding(.top, 4)
                Button { NSWorkspace.shared.open(TeilenTexte.seite) } label: {
                    Text(TeilenTexte.mehr(s)).underline().foregroundStyle(ZugFarben.violett).contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .padding(.top, 6)
                .marke("teilen.mehr")
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            HStack(spacing: 8) {
                Button(TeilenTexte.nein(s)) { z.teilen = false }.buttonStyle(FensterKnopf()).marke("teilen.nein")
                Button(TeilenTexte.ja(s)) { z.teilen = true }.buttonStyle(FensterKnopf()).marke("teilen.ja")
            }
        }
        .padding(.horizontal, 34).padding(.vertical, 18)
        .background(FensterFarben.hell)
    }
}

struct EinstellungenSeite: View {
    @ObservedObject var z: Zustand
    @ObservedObject var update: Updater

    var body: some View {
        let s = z.sprache
        ScrollView {
            VStack(alignment: .leading, spacing: 0) {
                Text(Seite.einstellungen.titel(s)).font(ZugStil.breit(40)).padding(.bottom, 24)
                du(s).padding(.bottom, 28)
                coach(s).padding(.bottom, 28)
                overlay(s).padding(.bottom, 28)
                tasten(s).padding(.bottom, 24)
                if z.teilenMoeglich { teilen(s).padding(.bottom, 24) }
                app(s)
            }
            .frame(maxWidth: 860, alignment: .leading)
            .padding(EdgeInsets(top: 26, leading: 34, bottom: 30, trailing: 34))
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func abschnitt(_ t: String) -> some View {
        Text(t).font(ZugStil.normal(20)).padding(.bottom, 12)
    }

    private func du(_ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            abschnitt(L("Du und dein Rang", "You and your rank", s))
            HStack(spacing: 0) {
                Text(L("Sprache", "Language", s)).frame(width: 150, alignment: .leading)
                Segmente(werte: Sprache.allCases, wahl: $z.sprache, titel: { $0.nameLang }, kennung: "sprache")
            }
            .frame(height: 46)
            HStack(spacing: 0) {
                Text(L("Rang", "Rank", s)).frame(width: 150, alignment: .leading)
                Auswahlfeld(name: L("Rang", "Rank", s), werte: Rang.allCases, wahl: $z.rang, breite: 250) { $0.titel(s) }
            }
            .frame(height: 46)
            schalter(L("Am Start passende Comp suchen", "Find the best comp early", s), $z.compSuche, "compSuche").frame(height: 42)
        }
    }

    private func schalter(_ titel: String, _ an: Binding<Bool>, _ kennung: String) -> some View {
        Toggle(titel, isOn: an).toggleStyle(Haekchen()).marke("schalter.\(kennung)")
    }

    private func erklaert(_ titel: String, _ hinweis: String, _ an: Binding<Bool>, _ kennung: String) -> some View {
        VStack(alignment: .leading, spacing: 5) {
            schalter(titel, an, kennung).disabled(!z.liveAktiv)
            Text(hinweis).font(ZugStil.normal(13.5, .medium)).foregroundStyle(FensterFarben.leise).fixedSize(horizontal: false, vertical: true)
        }
        .frame(maxWidth: .infinity, alignment: .topLeading)
    }

    private func coach(_ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            abschnitt("Coach")
            FlowLayout(spacing: 26, lineSpacing: 8) {
                schalter(L("Live-Feedback", "Live feedback", s), $z.liveAktiv, "live")
                schalter(L("Bei jeder neuen Runde prüfen", "Check on every new round", s), $z.autoBeiRunde, "auto").disabled(!z.liveAktiv)
                schalter(z.mitEngine ? L("Züge im Spiel markieren", "Mark moves in the game", s) : L("Felder auf dem Brett markieren", "Mark hexes on the board", s),
                         Binding(get: { z.brettmarken }, set: { z.brettmarken = $0 }), "brett").help("⌃⌥B")
                schalter(StellungTexte.tafel(s), $z.tafelAktiv, "tafel").disabled(!z.liveAktiv || !z.mitEngine).help(StellungTexte.tafelHinweis(s))
            }
            .padding(.bottom, 24)
            HStack(alignment: .top, spacing: 24) {
                erklaert(StellungTexte.merken(s), StellungTexte.merkenHinweis(s), $z.gegnerMerken, "merken")
                erklaert(PrognoseTexte.schalter(s), PrognoseTexte.hinweis(PrognoseModell.mitgeliefert?.partien ?? 158, s), $z.chancenAn, "chancen")
                erklaert(StellungTexte.schalter(s), StellungTexte.schalterHinweis(s), $z.stellungAn, "stellung")
            }
        }
    }

    private func overlay(_ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            abschnitt("Overlay")
            HStack(spacing: 0) {
                Text(L("Schriftgröße", "Text size", s)).frame(width: 150, alignment: .leading)
                Regler(name: L("Schriftgröße im Overlay", "Overlay text size", s), wert: Binding(get: { z.skala }, set: { z.skala = $0 }), bereich: schriftBereich).frame(width: 260)
                Text("\(Int((z.skala * 100).rounded())) %").monospacedDigit().padding(.leading, 14)
            }
            .frame(height: 38)
            HStack(spacing: 0) {
                Text(L("Hintergrund", "Background", s)).frame(width: 150, alignment: .leading)
                Regler(name: L("Hintergrund", "Background", s), wert: $z.deckkraft, bereich: 0...1).frame(width: 260)
                    .help(L("Links durchsichtig, rechts deckend", "Left is see-through, right is solid", s))
            }
            .frame(height: 38)
            .padding(.bottom, 12)
            FlowLayout(spacing: 8, lineSpacing: 8, mittig: true) {
                Button(z.einrichten ? L("Fertig", "Done", s) : L("Runden-Rahmen", "Round Frame", s)) { z.einrichtenUmschalten() }
                    .buttonStyle(FensterKnopf())
                Button(z.boardKalibrieren ? L("Brett fertig", "Board Done", s) : L("Brett kalibrieren", "Calibrate Board", s)) { z.boardKalibrierenUmschalten() }
                    .buttonStyle(FensterKnopf())
                Button(L("Brett suchen", "Auto Board", s)) { z.boardPerVisionErkennen() }
                    .buttonStyle(FensterKnopf())
                    .help(L("Findet das Brett im laufenden Spiel", "Finds the board in a running match", s))
                schalter(L("Fenster sperren", "Lock windows", s), $z.gesperrt, "sperren").help("⌃⌥L").padding(.leading, 12).frame(height: 38)
            }
        }
    }

    private func tasten(_ s: Sprache) -> some View {
        let l = [("F", L("Jetzt prüfen", "Check now", s)), ("H", L("Overlay ausblenden", "Hide overlay", s)), ("B", L("Brettfelder", "Board hexes", s)),
                 ("L", L("Fenster sperren", "Lock windows", s)), ("P", "Pivot"), ("A", L("Augment ändern", "Change augment", s)), ("→  ←", L("Runde wechseln", "Change round", s))]
        return VStack(alignment: .leading, spacing: 0) {
            abschnitt(L("Tastenkürzel", "Shortcuts", s))
            Text(L("Overlay-Fenster ziehst du an der Fläche, die Breite änderst du an der Seitenkante.", "Drag an overlay window to move it, drag a side edge to set its width.", s))
                .fixedSize(horizontal: false, vertical: true).padding(.bottom, 10)
            LazyVGrid(columns: [GridItem(.adaptive(minimum: 220, maximum: 250), spacing: 8, alignment: .leading)], alignment: .leading, spacing: 9) {
                ForEach(l, id: \.0) { taste, was in
                    HStack(spacing: 10) {
                        HStack(spacing: 0) {
                            Text("⌃⌥ ").font(ZugStil.normal(15, .halb)).foregroundStyle(FensterFarben.leise)
                            Text(taste).font(ZugStil.normal(15))
                        }
                        .padding(.horizontal, 8).padding(.vertical, 4)
                        .background(FensterFarben.seite, in: RoundedRectangle(cornerRadius: 6))
                        Text(was).lineLimit(1)
                    }
                }
            }
        }
    }

    private func teilen(_ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 0) {
            abschnitt(TeilenTexte.titel(s))
            schalter(TeilenTexte.schalter(s), Binding(get: { z.teilen }, set: { z.teilen = $0 }), "teilen")
            Text(TeilenTexte.erklaerung(s)).font(ZugStil.normal(13.5, .medium)).foregroundStyle(FensterFarben.leise)
                .fixedSize(horizontal: false, vertical: true).padding(.leading, 28).padding(.top, 4)
            if let meldung = z.teilenMeldung {
                Text(meldung).fixedSize(horizontal: false, vertical: true).padding(.top, 10)
            }
            FlowLayout(spacing: 8, lineSpacing: 8) {
                Button(TeilenTexte.zeigen(s)) { if let o = z.zeigeSpieldaten() { NSWorkspace.shared.open(o) } }
                    .buttonStyle(FensterKnopf())
                    .marke("teilen.zeigen")
                Button(TeilenTexte.loeschen(s)) { Task { await z.loescheGesendetes() } }
                    .buttonStyle(FensterKnopf())
                    .disabled(z.installation == nil || z.loeschtDaten)
                    .marke("teilen.loeschen")
            }
            .padding(.top, 14)
        }
    }

    private func app(_ s: Sprache) -> some View {
        let version = (Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String).map { " · App \($0)" } ?? ""
        let quelle = Daten.plan.quelle.map { " · \($0)" } ?? ""
        return VStack(alignment: .leading, spacing: 0) {
            abschnitt("App")
            Text("TFT \(Daten.plan.patch), \(L("Stand", "updated", s)) \(Daten.plan.stand)\(quelle)\(version)")
                .fixedSize(horizontal: false, vertical: true).padding(.bottom, 12)
            schalter(L("Automatisch aktualisieren", "Update automatically", s), $z.autoUpdate, "autoUpdate")
            updateText(s)
            FlowLayout(spacing: 8, lineSpacing: 8) {
                updateKnopf(s)
                Button(L("Konto & Meta-Agent (\(z.anbieter.kurz))", "Account & Meta Agent (\(z.anbieter.kurz))", s)) { z.zeigeKontoSheet = true }
                    .buttonStyle(FensterKnopf())
                    .marke("konto")
            }
            .padding(.top, 14)
        }
    }

    @ViewBuilder private func updateText(_ s: Sprache) -> some View {
        Group {
            switch update.stand {
            case .baut(let v):
                HStack(spacing: 8) {
                    ProgressView().controlSize(.small)
                    Text(L("Patch \(v) wird vorbereitet", "Preparing patch \(v)", s))
                }
            case .sucht: Text(L("Suche nach Updates", "Checking for updates", s))
            case .aktuell: Text(L("Die App ist aktuell", "The app is up to date", s))
            case .fehler(let f): Text(f).foregroundStyle(FensterFarben.rot).lineLimit(3).help(f)
            case .gescheitert(let v):
                Text(L("Patch \(v) ließ sich nicht installieren, der App-Ordner ließ sich nicht ändern. Die bisherige Version läuft weiter.", "Patch \(v) could not be installed because the app folder could not be changed. The previous version still works.", s))
                    .foregroundStyle(FensterFarben.rot)
            case .bereit, .ruhe: EmptyView()
            }
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(.top, 10)
    }

    @ViewBuilder private func updateKnopf(_ s: Sprache) -> some View {
        switch update.stand {
        case .bereit(let v):
            Button(L("Patch \(v) installieren", "Install patch \(v)", s)) { z.installiereUpdate() }
                .buttonStyle(FensterKnopf(art: .primaer))
                .disabled(z.laeuft || z.partien.laeuft)
        case .fehler, .gescheitert:
            Button(L("Erneut versuchen", "Try again", s)) { update.suche() }.buttonStyle(FensterKnopf())
        case .aktuell:
            Button(L("Erneut suchen", "Check again", s)) { update.suche() }.buttonStyle(FensterKnopf())
        case .ruhe:
            Button(L("Nach Updates suchen", "Check for updates", s)) { update.suche() }.buttonStyle(FensterKnopf())
        case .baut, .sucht: EmptyView()
        }
    }
}

extension Hauptfenster {
    @MainActor static func fenster(_ z: Zustand, platz: NSSize) -> NSWindow {
        let start = NSSize(width: min(groesse.width, platz.width), height: min(groesse.height, platz.height - 32))
        let f = NSWindow(contentRect: NSRect(origin: .zero, size: start), styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        f.title = "TFT-Planer"
        f.isReleasedWhenClosed = false
        let inhalt = NSHostingView(rootView: Hauptfenster(z: z))
        inhalt.sizingOptions = []
        f.contentView = inhalt
        f.contentMinSize = NSSize(width: min(mindest.width, start.width), height: min(mindest.height, start.height))
        return f
    }
}
