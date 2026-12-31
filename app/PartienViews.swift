import SwiftUI

enum Seite: String, CaseIterable, Identifiable {
    case comps
    case partien
    case analyse
    case chancen
    var id: String { rawValue }
    func titel(_ s: Sprache) -> String {
        switch self {
        case .comps: "Comps"
        case .partien: L("Verlauf", "History", s)
        case .analyse: L("Analyse", "Reviews", s)
        case .chancen: PrognoseTexte.reiter(s)
        }
    }
}

struct TaschenLeiste: View {
    @ObservedObject var z: Zustand
    @ObservedObject var speicher: PartienSpeicher

    var body: some View {
        VStack(spacing: 14) {
            ForEach(Seite.allCases.filter { $0 != .chancen || z.chancenAn }) { seite in
                Button { z.seite = seite } label: {
                    VStack(spacing: 4) {
                        fach(seite)
                        Text(seite.titel(z.sprache)).font(.system(size: 11, weight: z.seite == seite ? .bold : .medium))
                            .foregroundStyle(z.seite == seite ? tinte : .secondary)
                    }
                }
                .buttonStyle(.plain)
                .accessibilityLabel(seite.titel(z.sprache))
                .accessibilityAddTraits(z.seite == seite ? .isSelected : [])
            }
            Spacer()
        }
        .padding(.top, 24).frame(width: 78).frame(maxHeight: .infinity)
        .background(Color(red: 0.945, green: 0.953, blue: 0.965))
    }

    private func fach(_ seite: Seite) -> some View {
        let gewaehlt = z.seite == seite
        return ZStack {
            RoundedRectangle(cornerRadius: 9).fill(Color.white)
            inhalt(seite).clipShape(RoundedRectangle(cornerRadius: 6)).padding(4)
        }
        .frame(width: 52, height: 52)
        .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(gewaehlt ? Color(red: 0.11, green: 0.37, blue: 0.82) : Color(white: 0.76), lineWidth: gewaehlt ? 3 : 1.5))
        .overlay(alignment: .bottomTrailing) {
            if seite == .partien, !speicher.partien.isEmpty {
                Text("\(speicher.partien.count)").font(.system(size: 11, weight: .bold).monospacedDigit()).foregroundStyle(.white)
                    .padding(.horizontal, 5).padding(.vertical, 1).background(tinte).clipShape(RoundedRectangle(cornerRadius: 5)).offset(x: 4, y: 4)
            }
        }
        .contentShape(Rectangle())
    }

    @ViewBuilder private func inhalt(_ seite: Seite) -> some View {
        switch seite {
        case .comps:
            if let u = z.comp.items.first?.unit { Image(nsImage: Daten.bild(u.bild)).resizable() }
        case .partien:
            Image(systemName: "trophy.fill").font(.system(size: 22)).foregroundStyle(Color(red: 0.76, green: 0.53, blue: 0.08))
        case .analyse:
            Image(systemName: "scope").font(.system(size: 23, weight: .semibold)).foregroundStyle(Color(red: 0.11, green: 0.37, blue: 0.82))
        case .chancen:
            Image(systemName: "chart.line.uptrend.xyaxis").font(.system(size: 22, weight: .semibold)).foregroundStyle(Color(red: 0.10, green: 0.48, blue: 0.26))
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
    case .some(1): Color(red: 0.72, green: 0.49, blue: 0.05)
    case .some(2...4): Color(red: 0.23, green: 0.47, blue: 0.27)
    case .some: Color(red: 0.42, green: 0.46, blue: 0.52)
    case .none: Color(red: 0.68, green: 0.30, blue: 0.08)
    }
}

struct GrossesBild: Identifiable {
    let partie: Partie
    let start: String
    var id: String { partie.id + start }
}

struct PartienSeite: View {
    @ObservedObject var z: Zustand
    @ObservedObject var speicher: PartienSpeicher
    @ObservedObject var analysen: AnalyseSpeicher
    @ObservedObject var rekorder: Rekorder
    @State private var offen: Partie?
    @State private var filter: String?
    @State private var gross: GrossesBild?
    @State private var loeschen: Partie?

    private var gezeigt: [Partie] {
        guard let filter else { return speicher.partien }
        return speicher.partien.filter { p in p.comps.contains { $0.name == filter } }
    }

    private var gespielteComps: [(kopf: CompKopf, anzahl: Int)] {
        var erg: [(kopf: CompKopf, anzahl: Int)] = []
        for p in speicher.partien {
            var schon = Set<String>()
            for c in p.comps where schon.insert(c.name).inserted {
                if let i = erg.firstIndex(where: { $0.kopf.name == c.name }) { erg[i].anzahl += 1 } else { erg.append((c, 1)) }
            }
        }
        return erg.sorted { $0.anzahl > $1.anzahl }
    }

    var body: some View {
        let s = z.sprache
        let liste = gezeigt
        VStack(alignment: .leading, spacing: 18) {
            HStack(alignment: .firstTextBaseline) {
                Text(L("Partien", "Match History", s)).font(.system(size: 26, weight: .bold))
                Spacer()
                if !liste.isEmpty { bilanz(PartienBilanz(liste), s) }
            }
            if speicher.partien.isEmpty {
                Spacer()
                VStack(spacing: 8) {
                    Text(L("Noch keine Partien", "No games yet", s)).font(.system(size: 20, weight: .bold))
                    Text(L("Starte vor deiner nächsten Partie die Leiste. Comp, Screenshot und Platzierung erscheinen dann hier.",
                           "Start the overlay before your next game. The comp, a screenshot and your placement will show up here.", s))
                        .font(.system(size: 15)).foregroundStyle(.secondary).multilineTextAlignment(.center).frame(maxWidth: 440)
                }.frame(maxWidth: .infinity)
                Spacer()
            } else {
                FlowLayout(spacing: 8, lineSpacing: 8) {
                    chip(L("Alle", "All", s), nil, speicher.partien.count, nil)
                    ForEach(gespielteComps, id: \.kopf.name) { c in chip(c.kopf.titel(s), c.kopf.carry, c.anzahl, c.kopf.name) }
                }
                let vergleich = CoachVergleich.von(liste)
                if !vergleich.isEmpty {
                    HStack(spacing: 28) { ForEach(vergleich) { Text($0.text(s)).font(.system(size: 14, weight: .semibold)) } }
                }
                ScrollView {
                    LazyVStack(spacing: 0) {
                        ForEach(liste) { p in
                            zeile(p, s)
                            Divider()
                        }
                    }
                }
            }
        }
        .padding(24)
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

    private func bilanz(_ b: PartienBilanz, _ s: Sprache) -> some View {
        let schnitt = b.schnitt.map { String(format: "%.1f", $0).replacingOccurrences(of: ".", with: s == .de ? "," : ".") } ?? "–"
        return HStack(spacing: 24) {
            zahl("\(b.spiele)", L("Partien", b.spiele == 1 ? "Game" : "Games", s))
            zahl(schnitt, L("Schnitt", "Avg place", s))
            zahl(b.gewertet == 0 ? "–" : "\(Int((Double(b.top4) / Double(b.gewertet) * 100).rounded()))%", "Top 4")
            zahl("\(b.siege)", L("Siege", b.siege == 1 ? "Win" : "Wins", s))
        }
    }

    private func zahl(_ wert: String, _ name: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 5) {
            Text(wert).font(.system(size: 20, weight: .bold).monospacedDigit())
            Text(name).font(.system(size: 13)).foregroundStyle(.secondary)
        }
    }

    private func chip(_ titel: String, _ carry: UnitInfo?, _ anzahl: Int, _ wert: String?) -> some View {
        Button { filter = wert } label: {
            HStack(spacing: 6) {
                if let carry { UnitBild(unit: carry, groesse: 22) }
                Text(titel).font(.system(size: 13, weight: .semibold))
                Text("\(anzahl)").font(.system(size: 13).monospacedDigit()).foregroundStyle(.secondary)
            }
            .padding(.horizontal, 10).frame(height: 32)
            .background(filter == wert ? Color(red: 0.87, green: 0.92, blue: 1) : Color(red: 0.945, green: 0.953, blue: 0.965))
            .clipShape(RoundedRectangle(cornerRadius: 8)).contentShape(Rectangle())
        }.buttonStyle(.plain)
    }

    private func zeile(_ p: Partie, _ s: Sprache) -> some View {
        let laeuft = speicher.aktive?.id == p.id
        return HStack(spacing: 18) {
            Menu {
                ForEach(1...8, id: \.self) { n in Button(platzText(n, s)) { speicher.setzePlatz(n, fuer: p.id) } }
                if p.platz != nil { Button(L("Unbekannt", "Unknown", s)) { speicher.setzePlatz(nil, fuer: p.id) } }
            } label: {
                Text(laeuft ? "Live" : platzText(p.platz, s)).font(.system(size: 20, weight: .bold)).foregroundStyle(.white)
                    .frame(width: 58, height: 44).background(laeuft ? Color(red: 0.11, green: 0.37, blue: 0.82) : platzFarbe(p.platz)).clipShape(RoundedRectangle(cornerRadius: 8))
            }
            .buttonStyle(.plain).menuIndicator(.hidden).disabled(laeuft)
            .help(L("Platzierung ändern", "Change placement", s))
            if let c = p.comp?.carry { UnitBild(unit: c, groesse: 44) }
            VStack(alignment: .leading, spacing: 4) {
                Text(p.comps.map { $0.titel(s) }.joined(separator: " → ")).font(.system(size: 16, weight: .semibold)).fixedSize(horizontal: false, vertical: true)
                Text(details(p, s)).font(.system(size: 13)).foregroundStyle(.secondary)
                if p.platz == nil, !laeuft {
                    Text(L("Platzierung nicht erkannt, links anklicken", "Placement not detected, click ? to set it", s)).font(.system(size: 13, weight: .medium)).foregroundStyle(platzFarbe(nil))
                }
            }
            Spacer(minLength: 12)
            if !laeuft { analyseKnopf(p, s) }
            ForEach(p.aufnahmen.suffix(2), id: \.datei) { a in vorschau(p, a.datei, "\(a.runde)") }
            if let e = p.endbild { vorschau(p, e, L("Ende", "End", s)) }
            Button { loeschen = p } label: { Image(systemName: "trash").font(.system(size: 14)).foregroundStyle(.secondary).frame(width: 28, height: 28).contentShape(Rectangle()) }
                .buttonStyle(.plain).disabled(laeuft).opacity(laeuft ? 0 : 1).help(L("Partie löschen", "Delete game", s))
        }.padding(.vertical, 12)
    }

    @ViewBuilder private func analyseKnopf(_ p: Partie, _ s: Sprache) -> some View {
        if analysen.laufend == p.id {
            ProgressView().controlSize(.small)
            Text(L("Analyse läuft", "Analyzing", s)).font(.system(size: 13)).foregroundStyle(.secondary)
        } else if rekorder.lade(p.id) != nil {
            Button { offen = p } label: {
                Text(analysen.analyse(p.id) == nil ? L("Mitschnitt", "Recording", s) : L("Analyse", "Review", s)).font(.system(size: 13, weight: .semibold))
                    .padding(.horizontal, 12).frame(height: 32).background(Color(red: 0.87, green: 0.92, blue: 1)).clipShape(RoundedRectangle(cornerRadius: 8)).contentShape(Rectangle())
            }.buttonStyle(.plain)
        } else if z.chancenAn, PrognoseKurve.hat(p.prognose) {
            Button { offen = p } label: {
                Text(PrognoseTexte.reiter(s)).font(.system(size: 13, weight: .semibold))
                    .padding(.horizontal, 12).frame(height: 32).background(Color(red: 0.87, green: 0.92, blue: 1)).clipShape(RoundedRectangle(cornerRadius: 8)).contentShape(Rectangle())
            }.buttonStyle(.plain)
        }
    }

    private func details(_ p: Partie, _ s: Sprache) -> String {
        let f = DateFormatter()
        f.locale = Locale(identifier: s == .de ? "de_AT" : "en_GB")
        f.dateFormat = "d MMM, HH:mm"
        var t = [f.string(from: p.beginn), L("bis \(p.runde.text)", "until \(p.runde.text)", s)]
        if let l = p.level { t.append("Level \(l)") }
        t.append("\(p.minuten) min")
        if let c = p.coaches, c.contains(where: { $0 != CoachStil.normal.rawValue }) { t.append("Coach " + c.compactMap { CoachStil(rawValue: $0)?.titel }.joined(separator: " + ")) }
        return t.joined(separator: "  ·  ")
    }

    @ViewBuilder private func vorschau(_ p: Partie, _ datei: String, _ titel: String) -> some View {
        if let b = speicher.bild(datei, breite: 320) {
            Button { gross = GrossesBild(partie: p, start: datei) } label: {
                Image(nsImage: b).resizable().aspectRatio(contentMode: .fill).frame(width: 128, height: 76).clipShape(RoundedRectangle(cornerRadius: 7))
                    .overlay(alignment: .bottomLeading) {
                        Text(titel).font(.system(size: 11, weight: .bold)).foregroundStyle(.white).padding(.horizontal, 5).padding(.vertical, 2)
                            .background(Color.black.opacity(0.65)).clipShape(RoundedRectangle(cornerRadius: 4)).padding(4)
                    }.contentShape(Rectangle())
            }.buttonStyle(.plain).help(L("Screenshot vergrößern", "Enlarge screenshot", z.sprache))
        }
    }
}

struct BildAnsicht: View {
    let speicher: PartienSpeicher
    let partie: Partie
    let sprache: Sprache
    @State var auswahl: String
    @Environment(\.dismiss) private var zu

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Text("\(partie.comps.last?.titel(sprache) ?? "")\(partie.platz.map { _ in "  \(platzText(partie.platz, sprache))" } ?? "")").font(.system(size: 20, weight: .bold))
                Spacer()
                if partie.aufnahmen.count + (partie.endbild == nil ? 0 : 1) > 1 {
                    Picker("", selection: $auswahl) {
                        ForEach(partie.aufnahmen, id: \.datei) { Text("\($0.comp.titel(sprache)) \($0.runde)").tag($0.datei) }
                        if let e = partie.endbild { Text(L("Ende", "End", sprache)).tag(e) }
                    }.pickerStyle(.segmented).fixedSize()
                }
                Button(L("Im Finder zeigen", "Show in Finder", sprache)) { NSWorkspace.shared.activateFileViewerSelecting([speicher.bildUrl(auswahl)]) }
                Button(L("Schließen", "Close", sprache)) { zu() }.keyboardShortcut(.cancelAction)
            }
            if let b = speicher.bild(auswahl, breite: 1440) {
                Image(nsImage: b).resizable().aspectRatio(contentMode: .fit).frame(maxWidth: .infinity, maxHeight: .infinity)
            }
        }
        .padding(20).frame(width: 1040, height: 700).foregroundStyle(tinte).background(Color.white).environment(\.colorScheme, .light)
    }
}
