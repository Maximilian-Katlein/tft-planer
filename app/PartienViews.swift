import SwiftUI

enum Seite: String, CaseIterable, Identifiable {
    case comps
    case partien
    case analyse
    case chancen
    case einstellungen
    var id: String { rawValue }
    func titel(_ s: Sprache) -> String {
        switch self {
        case .comps: "Comps"
        case .partien: L("Verlauf", "History", s)
        case .analyse: L("Analyse", "Reviews", s)
        case .chancen: PrognoseTexte.reiter(s)
        case .einstellungen: L("Einstellungen", "Settings", s)
        }
    }
    var zeichen: String {
        switch self {
        case .comps: FensterSymbole.kacheln
        case .partien: FensterSymbole.pokal
        case .analyse: FensterSymbole.ziel
        case .chancen: FensterSymbole.kurve
        case .einstellungen: FensterSymbole.zahnrad
        }
    }
}

func platzText(_ p: Int?, _ s: Sprache) -> String {
    guard let p else { return "?" }
    if s == .de { return "\(p)." }
    return "\(p)" + (p == 1 ? "st" : p == 2 ? "nd" : p == 3 ? "rd" : "th")
}

func platzFarbe(_ p: Int?) -> Color {
    switch p {
    case .some(1): ZugFarben.gelb
    case .some(2...4): ZugFarben.violett
    case .some: ZugFarben.linie
    case .none: ZugFarben.pink
    }
}

func platzSchrift(_ p: Int?) -> Color {
    switch p {
    case .some(2...4): .white
    default: ZugFarben.tinte
    }
}

struct GrossesBild: Identifiable {
    let partie: Partie
    let start: String
    var id: String { partie.id + start }
}

enum PartienFilter {
    static func gefiltert(_ partien: [Partie], _ name: String?) -> [Partie] {
        guard let name else { return partien }
        return partien.filter { p in p.comps.contains { $0.name == name } }
    }

    static func gespielt(_ partien: [Partie]) -> [(kopf: CompKopf, anzahl: Int)] {
        var erg: [(kopf: CompKopf, anzahl: Int)] = []
        for p in partien {
            var schon = Set<String>()
            for c in p.comps where schon.insert(c.name).inserted {
                if let i = erg.firstIndex(where: { $0.kopf.name == c.name }) { erg[i].anzahl += 1 } else { erg.append((c, 1)) }
            }
        }
        return erg.enumerated().sorted { ($1.element.anzahl, $0.offset) < ($0.element.anzahl, $1.offset) }.map(\.element)
    }
}

struct PartienSeite: View {
    @ObservedObject var z: Zustand
    @ObservedObject var speicher: PartienSpeicher
    @ObservedObject var analysen: AnalyseSpeicher
    @ObservedObject var rekorder: Rekorder
    @Binding var filter: String?
    @State private var offen: Partie?
    @State private var gross: GrossesBild?
    @State private var loeschen: Partie?

    var body: some View {
        let s = z.sprache
        let aktiv = filter.flatMap { f in speicher.partien.contains { p in p.comps.contains { $0.name == f } } ? f : nil }
        let liste = PartienFilter.gefiltert(speicher.partien, aktiv)
        VStack(alignment: .leading, spacing: 0) {
            kopf(liste, s).padding(.trailing, 8).padding(.bottom, 14)
            if speicher.partien.isEmpty {
                VStack(spacing: 8) {
                    Text(L("Noch keine Partien", "No games yet", s)).font(ZugStil.breit(24))
                    Text(L("Starte vor deiner nächsten Partie die Leiste. Comp, Screenshot und Platzierung erscheinen dann hier.",
                           "Start the overlay before your next game. The comp, a screenshot and your placement will show up here.", s))
                        .font(ZugStil.normal(16, .medium)).multilineTextAlignment(.center).frame(maxWidth: 440)
                }
                .frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                chips(aktiv, s).padding(.bottom, 14)
                ScrollView {
                    LazyVStack(spacing: 8) {
                        ForEach(liste) { p in
                            PartieZeile(z: z, speicher: speicher, analysen: analysen, rekorder: rekorder, partie: p,
                                        oeffne: { offen = p }, zeige: { gross = GrossesBild(partie: p, start: $0) }, loesche: { loeschen = p })
                        }
                    }
                    .padding(.trailing, 8).padding(.bottom, 14)
                }
            }
        }
        .padding(.top, 22).padding(.leading, 26).padding(.trailing, 18)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .sheet(item: $offen) { PartieAnsicht(z: z, speicher: speicher, analysen: analysen, partie: $0) }
        .sheet(item: $gross) { BildAnsicht(speicher: speicher, partie: $0.partie, sprache: s, auswahl: $0.start) }
        .confirmationDialog(L("Diese Partie löschen?", "Delete this game?", s), isPresented: Binding(get: { loeschen != nil }, set: { if !$0 { loeschen = nil } }), presenting: loeschen) { p in
            Button(L("Löschen", "Delete", s), role: .destructive) { z.loeschePartie(p.id) }
            Button(L("Abbrechen", "Cancel", s), role: .cancel) {}
        } message: { _ in
            Text(L("Die Screenshots kommen in den Papierkorb.", "Its screenshots go to the Trash.", s))
        }
    }

    private func kopf(_ liste: [Partie], _ s: Sprache) -> some View {
        let titel = Text(L("Partien", "Match history", s)).font(ZugStil.breit(30)).fixedSize()
        return ViewThatFits(in: .horizontal) {
            HStack(alignment: .top) {
                titel
                Spacer(minLength: 18)
                if !liste.isEmpty { zahlen(liste, s, .trailing) }
            }
            VStack(alignment: .leading, spacing: 6) {
                titel
                if !liste.isEmpty { zahlen(liste, s, .leading) }
            }
            .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func zahlen(_ liste: [Partie], _ s: Sprache, _ seite: HorizontalAlignment) -> some View {
        let b = PartienBilanz(liste)
        let vergleich = CoachVergleich.von(liste)
        return VStack(alignment: seite, spacing: 3) {
            HStack(alignment: .firstTextBaseline, spacing: 18) {
                zahl("\(b.spiele)", L("Partien", b.spiele == 1 ? "Game" : "Games", s))
                zahl(b.schnitt.map { schnitt($0, s) } ?? "–", L("Schnitt", "Avg place", s))
                zahl(b.gewertet == 0 ? "–" : "\(Int((Double(b.top4) / Double(b.gewertet) * 100).rounded()))%", "Top 4")
                zahl("\(b.siege)", L("Siege", b.siege == 1 ? "Win" : "Wins", s))
            }
            if !vergleich.isEmpty {
                HStack(spacing: 18) {
                    ForEach(vergleich) { v in
                        HStack(spacing: 5) {
                            Text(v.stil.titel).font(ZugStil.normal(13, .medium)).foregroundStyle(FensterFarben.leise)
                            Text(schnitt(v.schnitt, s)).font(ZugStil.normal(13)).monospacedDigit()
                        }
                        .help(L("Schnitt mit Coach \(v.stil.titel) aus \(v.gewertet) \(v.gewertet == 1 ? "Partie" : "Partien")",
                                "Average place with the \(v.stil.titel) coach over \(v.gewertet) \(v.gewertet == 1 ? "game" : "games")", s))
                    }
                }
            }
        }
        .fixedSize()
    }

    private func schnitt(_ wert: Double, _ s: Sprache) -> String {
        String(format: "%.1f", wert).replacingOccurrences(of: ".", with: s == .de ? "," : ".")
    }

    private func zahl(_ wert: String, _ name: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 5) {
            Text(wert).font(ZugStil.breit(20)).monospacedDigit()
            Text(name).font(ZugStil.normal(13, .medium)).foregroundStyle(FensterFarben.leise)
        }
    }

    private func chips(_ aktiv: String?, _ s: Sprache) -> some View {
        let gruppen = PartienFilter.gespielt(speicher.partien)
        return ViewThatFits(in: .horizontal) {
            ForEach([8, 6, 4, 2, 0], id: \.self) { n in chipzeile(gruppen, n, aktiv, s) }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
    }

    private func chipzeile(_ gruppen: [(kopf: CompKopf, anzahl: Int)], _ zahl: Int, _ aktiv: String?, _ s: Sprache) -> some View {
        let vorne = gruppen.enumerated().filter { $0.offset < zahl || $0.element.kopf.name == aktiv }.map(\.element)
        let rest = gruppen.enumerated().filter { !($0.offset < zahl || $0.element.kopf.name == aktiv) }.map(\.element)
        return HStack(spacing: 6) {
            chip(L("Alle", "All", s), nil, speicher.partien.count, nil, aktiv)
            ForEach(vorne, id: \.kopf.name) { c in chip(c.kopf.titel(s), c.kopf.carry, c.anzahl, c.kopf.name, aktiv) }
            if !rest.isEmpty {
                Menu {
                    ForEach(rest, id: \.kopf.name) { c in Button("\(c.kopf.titel(s))  \(c.anzahl)") { filter = c.kopf.name } }
                } label: {
                    Text("+\(rest.count)").font(ZugStil.normal(13, .halb)).foregroundStyle(ZugFarben.tinte)
                        .padding(.horizontal, 10).frame(height: 32)
                        .background(FensterFarben.seite, in: RoundedRectangle(cornerRadius: 8))
                        .contentShape(Rectangle())
                }
                .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden).fixedSize()
                .help(L("Weitere Comps", "More comps", s))
                .accessibilityLabel(L("Weitere Comps", "More comps", s))
            }
        }
        .fixedSize()
    }

    private func chip(_ titel: String, _ carry: UnitInfo?, _ anzahl: Int, _ wert: String?, _ aktiv: String?) -> some View {
        let an = aktiv == wert
        return Button { filter = an ? nil : wert } label: {
            HStack(spacing: 0) {
                if let carry { ZugStil.bild(carry.bild, 24, 6) }
                if carry == nil || an { Text(titel).font(ZugStil.normal(13, .halb)).padding(.leading, carry == nil ? 4 : 7) }
                Text("\(anzahl)").font(ZugStil.normal(13, .medium)).monospacedDigit().foregroundStyle(FensterFarben.leise).padding(.leading, 6).padding(.trailing, 3)
            }
            .padding(.horizontal, 5).frame(height: 32)
            .background(an ? FensterFarben.hell : FensterFarben.seite, in: RoundedRectangle(cornerRadius: 8))
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(titel)
        .accessibilityLabel("\(titel), \(anzahl)")
        .accessibilityAddTraits(an ? .isSelected : [])
        .marke("filter.\(wert ?? "")")
    }
}

struct PartieZeile: View {
    @ObservedObject var z: Zustand
    let speicher: PartienSpeicher
    let analysen: AnalyseSpeicher
    let rekorder: Rekorder
    let partie: Partie
    let oeffne: () -> Void
    let zeige: (String) -> Void
    let loesche: () -> Void
    @State private var drueber = false
    private static let hoehe: CGFloat = 56

    var body: some View {
        let s = z.sprache, p = partie
        let live = speicher.aktive?.id == p.id
        HStack(spacing: 0) {
            platz(live, s).padding(.trailing, 8)
            if let c = p.comp?.carry {
                Ausschnitt(c.bild, 0, 0.06, 1, 0.68)
                    .frame(width: 84, height: Self.hoehe)
                    .background(ZugFarben.dunkel)
                    .clipShape(RoundedRectangle(cornerRadius: 8))
                    .contentShape(Rectangle())
                    .help(c.name)
                    .padding(.trailing, 14)
            }
            texte(live, s)
            Spacer(minLength: 12)
            Button(action: loesche) {
                Image(systemName: "trash").font(.system(size: 14)).foregroundStyle(FensterFarben.leise).frame(width: 28, height: 28).contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .opacity(drueber && !live ? 1 : 0)
            .disabled(live)
            .help(L("Partie löschen", "Delete game", s))
            .accessibilityLabel(L("Partie löschen", "Delete game", s))
            .padding(.trailing, 10)
            if !live { analyseKnopf(s) }
            vorschau(s).padding(.leading, 12)
        }
        .frame(height: Self.hoehe)
        .contentShape(Rectangle())
        .onHover { drueber = $0 }
        .marke("zeile.\(p.id)")
    }

    @ViewBuilder private func eintraege(_ s: Sprache) -> some View {
        ForEach(1...8, id: \.self) { n in Button(platzText(n, s)) { speicher.setzePlatz(n, fuer: partie.id) } }
        if partie.platz != nil { Button(L("Unbekannt", "Unknown", s)) { speicher.setzePlatz(nil, fuer: partie.id) } }
    }

    private func platz(_ live: Bool, _ s: Sprache) -> some View {
        Menu {
            eintraege(s)
        } label: {
            Text(live ? "Live" : platzText(partie.platz, s))
                .font(ZugStil.breit(live ? 14 : 17))
                .foregroundStyle(live ? .white : platzSchrift(partie.platz))
                .frame(width: Self.hoehe, height: Self.hoehe)
                .background(live ? ZugFarben.violett : platzFarbe(partie.platz), in: RoundedRectangle(cornerRadius: 8))
                .contentShape(Rectangle())
        }
        .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden).fixedSize()
        .disabled(live)
        .help(L("Platzierung ändern", "Change placement", s))
        .accessibilityLabel(L("Platzierung ändern", "Change placement", s))
        .accessibilityValue(platzText(partie.platz, s))
    }

    private func texte(_ live: Bool, _ s: Sprache) -> some View {
        let p = partie
        let tipp = "\(p.comps.map { $0.titel(s) }.joined(separator: " → "))\n" + L("Bis \(p.runde.text), \(p.minuten) Minuten", "Until \(p.runde.text), \(p.minuten) minutes", s)
        return VStack(alignment: .leading, spacing: 3) {
            HStack(spacing: 0) {
                ForEach(Array(p.comps.dropLast().compactMap(\.carry).suffix(3).enumerated()), id: \.offset) { _, u in
                    ZugStil.bild(u.bild, 20, 5)
                    Text("→").font(ZugStil.normal(13, .medium)).foregroundStyle(FensterFarben.leise).padding(.leading, 5).padding(.trailing, 6)
                }
                Text(p.comp?.titel(s) ?? "").font(ZugStil.normal(16)).lineLimit(1)
            }
            if p.platz == nil, !live {
                Menu {
                    eintraege(s)
                } label: {
                    Text(L("Platz eintragen", "Set your place", s)).font(ZugStil.normal(13, .halb)).foregroundStyle(FensterFarben.rot).contentShape(Rectangle())
                }
                .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden).fixedSize()
            } else {
                Text(details(s)).font(ZugStil.normal(13, .medium)).foregroundStyle(FensterFarben.leise).lineLimit(1)
            }
        }
        .contentShape(Rectangle())
        .help(tipp)
    }

    private func details(_ s: Sprache) -> String {
        let p = partie
        let f = DateFormatter()
        f.locale = Locale(identifier: s == .de ? "de_AT" : "en_GB")
        f.dateFormat = s == .de ? "d. MMM, HH:mm" : "d MMM, HH:mm"
        var t = [f.string(from: p.beginn)]
        if let l = p.level { t.append("Level \(l)") }
        if let c = p.coaches, c.contains(where: { $0 != CoachStil.normal.rawValue }) { t.append(c.compactMap { CoachStil(rawValue: $0)?.titel }.joined(separator: " + ")) }
        return t.joined(separator: "  ·  ")
    }

    @ViewBuilder private func analyseKnopf(_ s: Sprache) -> some View {
        if analysen.laufend == partie.id {
            ProgressView().controlSize(.small).padding(.trailing, 8)
            Text(L("Analyse läuft", "Analyzing", s)).font(ZugStil.normal(13, .medium)).foregroundStyle(FensterFarben.leise).fixedSize()
        } else {
            let mitschnitt = rekorder.lade(partie.id) != nil
            if mitschnitt || z.chancenAn && PrognoseKurve.hat(partie.prognose) {
                Button(!mitschnitt ? PrognoseTexte.reiter(s) : analysen.analyse(partie.id) == nil ? L("Mitschnitt", "Recording", s) : L("Analyse", "Review", s), action: oeffne)
                    .buttonStyle(FensterKnopf(art: .hell, hoehe: 32, schrift: 13))
                    .marke("oeffnen.\(partie.id)")
            }
        }
    }

    @ViewBuilder private func vorschau(_ s: Sprache) -> some View {
        if let (datei, runde, bild) = letztesBild() {
            Button { zeige(datei) } label: {
                Image(nsImage: bild).resizable().aspectRatio(contentMode: .fill).frame(width: 100, height: Self.hoehe).clipShape(RoundedRectangle(cornerRadius: 8))
                    .overlay(alignment: .bottomLeading) {
                        if let runde {
                            Text(runde).font(ZugStil.normal(11)).foregroundStyle(.white).padding(EdgeInsets(top: 1, leading: 5, bottom: 2, trailing: 5))
                                .background(Color.black.opacity(166 / 255), in: RoundedRectangle(cornerRadius: 4)).padding(4)
                        }
                    }
                    .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .help(L("Alle Screenshots", "All screenshots", s))
            .accessibilityLabel(L("Alle Screenshots", "All screenshots", s))
            .marke("bild.\(partie.id)")
        } else {
            Color.clear.frame(width: 100, height: Self.hoehe)
        }
    }

    private func letztesBild() -> (String, String?, NSImage)? {
        for a in partie.aufnahmen.reversed() {
            if let b = speicher.bild(a.datei, breite: 320) { return (a.datei, a.runde, b) }
        }
        if let e = partie.endbild, let b = speicher.bild(e, breite: 320) { return (e, nil, b) }
        return nil
    }
}

struct BildAnsicht: View {
    let speicher: PartienSpeicher
    let partie: Partie
    let sprache: Sprache
    @State var auswahl: String
    @Environment(\.dismiss) private var zu

    private var bilder: [String] { partie.aufnahmen.map(\.datei) + (partie.endbild.map { [$0] } ?? []) }

    private func name(_ datei: String) -> String {
        partie.aufnahmen.first { $0.datei == datei }.map { "\($0.comp.titel(sprache)) \($0.runde)" } ?? L("Ende", "End", sprache)
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack(spacing: 8) {
                Text("\(partie.comps.last?.titel(sprache) ?? "")\(partie.platz.map { _ in "  \(platzText(partie.platz, sprache))" } ?? "")").font(ZugStil.breit(24)).lineLimit(1)
                Spacer()
                Auswahlfeld(name: L("Screenshot", "Screenshot", sprache), werte: bilder, wahl: $auswahl, breite: 260) { name($0) }
                Button(L("Im Finder zeigen", "Show in Finder", sprache)) { NSWorkspace.shared.activateFileViewerSelecting([speicher.bildUrl(auswahl)]) }
                    .buttonStyle(FensterKnopf())
                Button(L("Schließen", "Close", sprache)) { zu() }.keyboardShortcut(.cancelAction)
                    .buttonStyle(FensterKnopf())
            }
            if let b = speicher.bild(auswahl, breite: 1440) {
                Image(nsImage: b).resizable().aspectRatio(contentMode: .fit).frame(maxWidth: .infinity, maxHeight: .infinity)
            } else {
                Spacer()
            }
        }
        .padding(20).frame(width: 1040, height: 700).foregroundStyle(ZugFarben.tinte).background(Color.white).environment(\.colorScheme, .light)
    }
}
