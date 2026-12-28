import SwiftUI

private let goldFarbe = Color(red: 0.88, green: 0.62, blue: 0.13)
private let lebenFarbe = Color(red: 0.16, green: 0.55, blue: 0.33)
private let fehlerFarbe = Color(red: 0.80, green: 0.18, blue: 0.20)
private let coachFarbe = Color(red: 0.42, green: 0.27, blue: 0.75)
private let akzent = Color(red: 0.11, green: 0.37, blue: 0.82)

struct RundenLeiste: View {
    let mitschnitt: Mitschnitt
    let fehler: [Fehler]
    let sprache: Sprache
    @Binding var auswahl: Int

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 14) {
                legende(goldFarbe, "Gold")
                legende(lebenFarbe, "HP")
                if !fehler.isEmpty { legende(fehlerFarbe, L("Fehler", "Mistake", sprache)) }
            }
            GeometryReader { g in
                Canvas { ctx, groesse in zeichne(ctx, groesse) }
                    .contentShape(Rectangle())
                    .gesture(DragGesture(minimumDistance: 0).onChanged { v in
                        auswahl = min(max(0, Int(v.location.x / g.size.width * CGFloat(mitschnitt.runden.count))), mitschnitt.runden.count - 1)
                    })
            }
        }
        .accessibilityElement(children: .ignore)
        .accessibilityLabel(L("Verlauf der Partie", "Game timeline", sprache))
        .accessibilityValue(mitschnitt.runden[auswahl].id)
        .accessibilityAdjustableAction { r in auswahl = min(max(0, auswahl + (r == .increment ? 1 : -1)), mitschnitt.runden.count - 1) }
    }

    private func legende(_ f: Color, _ t: String) -> some View {
        HStack(spacing: 5) {
            Circle().fill(f).frame(width: 8, height: 8)
            Text(t).font(.system(size: 12)).foregroundStyle(.secondary)
        }
    }

    private func zeichne(_ ctx: GraphicsContext, _ g: CGSize) {
        let n = mitschnitt.runden.count
        let schritt = g.width / CGFloat(n), oben: CGFloat = 16, unten = g.height - 34, hoehe = unten - oben
        func y(_ w: Int) -> CGFloat { unten - CGFloat(min(100, max(0, w))) / 100 * hoehe }
        ctx.fill(Path(roundedRect: CGRect(x: CGFloat(auswahl) * schritt, y: 0, width: schritt, height: g.height), cornerRadius: 5), with: .color(akzent.opacity(0.13)))
        for w in [0, 50, 100] {
            ctx.stroke(Path { $0.move(to: CGPoint(x: 0, y: y(w))); $0.addLine(to: CGPoint(x: g.width, y: y(w))) }, with: .color(.black.opacity(0.08)))
        }
        var leben = Path(), begonnen = false, levelZuletzt: Int?
        let markiert = Set(fehler.map(\.runde))
        for (i, r) in mitschnitt.runden.enumerated() {
            let x = CGFloat(i) * schritt, mitte = x + schritt / 2
            if let gold = r.goldEnde ?? r.goldStart {
                ctx.fill(Path(roundedRect: CGRect(x: x + schritt * 0.2, y: y(gold), width: schritt * 0.6, height: max(1, unten - y(gold))), cornerRadius: 2), with: .color(goldFarbe.opacity(0.75)))
            }
            if let hp = r.hp {
                let p = CGPoint(x: mitte, y: y(hp))
                if begonnen { leben.addLine(to: p) } else { leben.move(to: p); begonnen = true }
            }
            if markiert.contains(r.id) { ctx.fill(Path(ellipseIn: CGRect(x: mitte - 4.5, y: 2, width: 9, height: 9)), with: .color(fehlerFarbe)) }
            if i == 0 || mitschnitt.runden[i - 1].stage != r.stage {
                ctx.draw(Text(r.id).font(.system(size: 11, weight: .semibold)).foregroundStyle(tinte), at: CGPoint(x: mitte, y: g.height - 8))
            }
            if let l = r.level, l != levelZuletzt {
                ctx.draw(Text("L\(l)").font(.system(size: 11, weight: .bold)).foregroundStyle(akzent), at: CGPoint(x: mitte, y: g.height - 23))
                levelZuletzt = l
            }
        }
        ctx.stroke(leben, with: .color(lebenFarbe), style: StrokeStyle(lineWidth: 2.5, lineCap: .round, lineJoin: .round))
    }
}

struct PartieAnsicht: View {
    @ObservedObject var z: Zustand
    let speicher: PartienSpeicher
    @ObservedObject var analysen: AnalyseSpeicher
    let partie: Partie
    @State private var auswahl = 0
    @State private var spieler: FilmSpieler?
    @Environment(\.dismiss) private var zu

    var body: some View {
        let s = z.sprache, a = analysen.analyse(partie.id)
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 12) {
                Text(platzText(partie.platz, s)).font(.system(size: 18, weight: .bold)).foregroundStyle(.white).frame(width: 50, height: 36).background(platzFarbe(partie.platz)).clipShape(RoundedRectangle(cornerRadius: 8))
                Text(partie.comps.map { $0.titel(s) }.joined(separator: " → ")).font(.system(size: 20, weight: .bold)).lineLimit(1)
                Spacer()
                Button(L("Schließen", "Close", s)) { zu() }.keyboardShortcut(.cancelAction)
            }
            if let m = z.rekorder.lade(partie.id), !m.runden.isEmpty {
                let i = min(auswahl, m.runden.count - 1)
                HStack(alignment: .top, spacing: 26) {
                    VStack(alignment: .leading, spacing: 14) {
                        if let spieler, spieler.hatFilm {
                            FilmAnsicht(spieler: spieler, mitschnitt: m, auswahl: $auswahl, sprache: s)
                        } else {
                            bild(m.runden[i], s)
                        }
                        rundenText(m, i, s)
                        Spacer(minLength: 0)
                        RundenLeiste(mitschnitt: m, fehler: a?.fehler ?? [], sprache: s, auswahl: Binding(get: { i }, set: { waehle($0, m) })).frame(height: 158)
                    }.frame(width: 590)
                    ScrollView { bericht(a, m, s).frame(maxWidth: .infinity, alignment: .leading).padding(.trailing, 8) }
                }
            }
        }
        .padding(22).frame(width: 1080, height: 760).foregroundStyle(tinte).background(Color.white).environment(\.colorScheme, .light)
        .onAppear {
            if let f = a?.fehler.first, let i = z.rekorder.lade(partie.id)?.runden.firstIndex(where: { $0.id == f.runde }) { auswahl = i }
            guard spieler == nil, let m = z.rekorder.lade(partie.id), !m.filme.isEmpty else { return }
            let neu = FilmSpieler(filme: m.filme, ordner: z.film.ordner)
            spieler = neu
            neu.springe(m.runden[min(auswahl, m.runden.count - 1)].zeit)
        }
        .onDisappear { spieler?.schliesse() }
    }

    private func waehle(_ i: Int, _ m: Mitschnitt) {
        guard i != auswahl else { return }
        auswahl = i
        spieler?.springe(m.runden[i].zeit)
    }

    @ViewBuilder private func bild(_ r: RundenNotiz, _ s: Sprache) -> some View {
        if let b = r.bild.flatMap({ speicher.bild($0, breite: 1280) }) {
            Image(nsImage: b).resizable().aspectRatio(contentMode: .fit).frame(width: 590, height: 332).clipShape(RoundedRectangle(cornerRadius: 8))
        } else {
            Text(L("Kein Bild zu \(r.id)", "No picture for \(r.id)", s)).font(.system(size: 14)).foregroundStyle(.secondary).frame(width: 590, height: 332)
        }
    }

    private func spanne(_ a: Int?, _ b: Int?) -> String {
        guard let e = b ?? a else { return "–" }
        return a == nil || a == e ? "\(e)" : "\(a!) → \(e)"
    }

    private func rundenText(_ m: Mitschnitt, _ i: Int, _ s: Sprache) -> some View {
        let r = m.runden[i]
        return VStack(alignment: .leading, spacing: 8) {
            HStack(spacing: 20) {
                Text(r.id).font(.system(size: 20, weight: .bold))
                wert("Level", spanne(r.levelStart, r.level))
                wert("Gold", spanne(r.goldStart, r.goldEnde))
                wert("HP", r.hp.map(String.init) ?? "–")
                if r.shopGelesen { wert("Rolls", "\(r.rolls)") }
            }
            if let c = r.raete.last {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text("Coach").font(.system(size: 13, weight: .bold)).foregroundStyle(akzent)
                    Text("\(LiveAktion(aus: c.aktion).titel(fuer: s)): \(c.schritt ?? c.empfehlung)").font(.system(size: 13, weight: .medium)).lineLimit(2)
                    if let ja = m.befolgt(i) {
                        Label(ja ? L("befolgt", "followed", s) : L("nicht befolgt", "not followed", s), systemImage: ja ? "checkmark" : "xmark")
                            .font(.system(size: 12, weight: .semibold)).foregroundStyle(ja ? lebenFarbe : fehlerFarbe).fixedSize()
                    }
                }
            }
            if !r.gekauft.isEmpty { Text(L("Gekauft: ", "Bought: ", s) + r.gekauft.joined(separator: ", ")).font(.system(size: 13)).foregroundStyle(.secondary).lineLimit(1) }
        }
    }

    private func wert(_ name: String, _ w: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 5) {
            Text(name).font(.system(size: 13)).foregroundStyle(.secondary)
            Text(w).font(.system(size: 15, weight: .semibold).monospacedDigit())
        }
    }

    @ViewBuilder private func bericht(_ a: PartieAnalyse?, _ m: Mitschnitt, _ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 20) {
            if let a {
                Text(a.fazit.text(s)).font(.system(size: 17, weight: .semibold)).fixedSize(horizontal: false, vertical: true)
                abschnitt(L("Für die nächste Partie", "For your next game", s)) { Text(a.fokus.text(s)).font(.system(size: 15)).fixedSize(horizontal: false, vertical: true) }
                abschnitt(L("Fehler", "Mistakes", s)) {
                    if a.fehler.isEmpty { Text(L("Keine belegbaren Fehler gefunden.", "No provable mistakes found.", s)).font(.system(size: 14)).foregroundStyle(.secondary) }
                    ForEach(Array(a.fehler.enumerated()), id: \.offset) { _, f in fehler(f, m, s) }
                }
                if !a.staerken.isEmpty {
                    abschnitt(L("Das war gut", "What went well", s)) {
                        ForEach(Array(a.staerken.enumerated()), id: \.offset) { _, x in
                            HStack(alignment: .firstTextBaseline, spacing: 8) {
                                Text(x.runde ?? "").font(.system(size: 14, weight: .bold)).foregroundStyle(lebenFarbe).frame(width: 34, alignment: .leading)
                                Text(x.text.text(s)).font(.system(size: 14)).fixedSize(horizontal: false, vertical: true)
                            }
                        }
                    }
                }
            } else if analysen.laufend == partie.id {
                HStack(spacing: 10) {
                    ProgressView().controlSize(.small)
                    Text(L("Die Analyse läuft, das dauert ein paar Minuten.", "The review is running, this takes a few minutes.", s)).font(.system(size: 15))
                }
            } else {
                Text(m.reicht ? L("Noch nicht ausgewertet", "Not reviewed yet", s) : L("Zu kurz für eine Analyse", "Too short to review", s)).font(.system(size: 17, weight: .semibold))
                if let f = analysen.fehler[partie.id] { Text(f).font(.system(size: 13)).foregroundStyle(fehlerFarbe).fixedSize(horizontal: false, vertical: true) }
                if m.reicht {
                    Button(L("Jetzt analysieren", "Review now", s)) { Task { await z.analysiere(partie) } }
                        .buttonStyle(.borderedProminent).disabled(analysen.beschaeftigt || !z.anbieterBereit(z.anbieter))
                }
            }
        }
    }

    private func abschnitt(_ titel: String, @ViewBuilder _ inhalt: () -> some View) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(titel).font(.system(size: 14, weight: .bold)).foregroundStyle(akzent)
            inhalt()
        }
    }

    private func fehler(_ f: Fehler, _ m: Mitschnitt, _ s: Sprache) -> some View {
        Button { if let i = m.runden.firstIndex(where: { $0.id == f.runde }) { auswahl = i; spieler?.springe(m.runden[i].zeit) } } label: {
            HStack(alignment: .top, spacing: 8) {
                Text(f.runde).font(.system(size: 14, weight: .bold)).foregroundStyle(fehlerFarbe).frame(width: 34, alignment: .leading)
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 8) {
                        Text(f.art.titel(s)).font(.system(size: 14, weight: .bold))
                        if f.urheber == .coach { Text(L("lag am Coach", "coach's fault", s)).font(.system(size: 12, weight: .semibold)).foregroundStyle(coachFarbe) }
                    }
                    Text(f.was.text(s)).font(.system(size: 14))
                    Text(L("Besser: ", "Better: ", s) + f.besser.text(s)).font(.system(size: 14, weight: .medium)).foregroundStyle(lebenFarbe)
                }.multilineTextAlignment(.leading).fixedSize(horizontal: false, vertical: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading).contentShape(Rectangle())
        }.buttonStyle(.plain)
    }
}

private struct FilmAnsicht: View {
    @ObservedObject var spieler: FilmSpieler
    let mitschnitt: Mitschnitt
    @Binding var auswahl: Int
    let sprache: Sprache

    var body: some View {
        VStack(alignment: .trailing, spacing: 6) {
            FilmFenster(player: spieler.player).frame(width: 590, height: 332).clipShape(RoundedRectangle(cornerRadius: 8))
            Button(L("Video im Finder zeigen", "Show video in Finder", sprache)) { if let u = spieler.datei { NSWorkspace.shared.activateFileViewerSelecting([u]) } }
                .buttonStyle(.link).font(.system(size: 13))
        }
        .onChange(of: spieler.stelle) { _, d in
            guard let d, let i = mitschnitt.runden.lastIndex(where: { $0.zeit <= d }), i != auswahl else { return }
            auswahl = i
        }
    }
}

struct VideoZeile: View {
    @ObservedObject var z: Zustand
    @ObservedObject var film: FilmRekorder

    var body: some View {
        let s = z.sprache
        HStack(spacing: 14) {
            Toggle(L("Partien als Video aufnehmen", "Record games as video", s), isOn: $z.videoAktiv).toggleStyle(.switch).controlSize(.small)
            Picker(L("Behalten", "Keep", s), selection: $z.videosFuer) {
                ForEach([1, 3, 5, 10, 20], id: \.self) { Text(L("die letzten \($0)", "last \($0)", s)).tag($0) }
            }.fixedSize().disabled(!z.videoAktiv)
            Text(ByteCountFormatter.string(fromByteCount: film.belegt(), countStyle: .file)).foregroundStyle(.secondary)
            Button(L("Ordner öffnen", "Open folder", s)) {
                try? FileManager.default.createDirectory(at: film.ordner, withIntermediateDirectories: true)
                NSWorkspace.shared.open(film.ordner)
            }.buttonStyle(.link)
            if film.laeuft {
                HStack(spacing: 6) {
                    Circle().fill(fehlerFarbe).frame(width: 9, height: 9)
                    Text(L("Aufnahme läuft", "Recording", s)).fontWeight(.semibold).foregroundStyle(fehlerFarbe)
                }
            }
            if let f = film.fehler { Text(f).foregroundStyle(fehlerFarbe).lineLimit(2) }
        }.font(.system(size: 13))
    }
}

struct TrainingSeite: View {
    @ObservedObject var z: Zustand
    @ObservedObject var analysen: AnalyseSpeicher
    @State private var offen: Partie?

    var body: some View {
        let s = z.sprache
        let neue = min(analysen.neue.count, AnalyseSpeicher.takt)
        VStack(alignment: .leading, spacing: 22) {
            HStack(alignment: .firstTextBaseline) {
                Text("Training").font(.system(size: 26, weight: .bold))
                Spacer()
                Toggle(L("Partien automatisch analysieren", "Review games automatically", s), isOn: $z.analyseAktiv)
                Toggle(L("Coach nutzt die Anweisungen", "Coach uses the instructions", s), isOn: $z.anweisungenAktiv).padding(.leading, 14)
            }.toggleStyle(.switch).controlSize(.small).font(.system(size: 13))
            VideoZeile(z: z, film: z.film)
            HStack(spacing: 8) {
                ForEach(0..<AnalyseSpeicher.takt, id: \.self) { i in
                    RoundedRectangle(cornerRadius: 3).fill(i < neue ? akzent : Color(red: 0.89, green: 0.91, blue: 0.94)).frame(width: 40, height: 9)
                }
                Text(stand(neue, s)).font(.system(size: 14, weight: .medium)).padding(.leading, 8)
                if analysen.beschaeftigt { ProgressView().controlSize(.small) }
                Spacer()
                Button(L("Jetzt auswerten", "Update now", s)) { Task { await z.trainiere(); z.uebernimmAnweisungen() } }
                    .disabled(analysen.akte.analysen.count < 2 || analysen.beschaeftigt || z.partien.laeuft || !z.anbieterBereit(z.anbieter))
                if !analysen.anweisungen.isEmpty { Button(L("Alle löschen", "Remove all", s)) { analysen.vergissAnweisungen(); z.uebernimmAnweisungen() } }
            }
            if let f = analysen.fehler[AnalyseSpeicher.trainingId] { Text(f).font(.system(size: 13)).foregroundStyle(fehlerFarbe) }
            HStack(alignment: .top, spacing: 40) {
                ScrollView {
                    VStack(alignment: .leading, spacing: 30) {
                        letzteAnalyse(s)
                        anweisungen(s)
                    }
                }
                if !analysen.bilanz.isEmpty { bilanz(s).frame(width: 290) }
            }
        }
        .padding(24).frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .sheet(item: $offen) { PartieAnsicht(z: z, speicher: z.partien, analysen: analysen, partie: $0) }
    }

    @ViewBuilder private func letzteAnalyse(_ s: Sprache) -> some View {
        if let a = analysen.akte.analysen.max(by: { $0.zeit < $1.zeit }), let p = z.partien.partien.first(where: { $0.id == a.id }) {
            VStack(alignment: .leading, spacing: 12) {
                HStack {
                    Text(L("Deine letzte Partie", "Your last game", s)).font(.system(size: 17, weight: .bold))
                    Spacer()
                    Button(L("Ganze Analyse öffnen", "Open full review", s)) { offen = p }.buttonStyle(.borderedProminent)
                }
                Text(a.fazit.text(s)).font(.system(size: 15, weight: .semibold))
                ForEach(Array(a.fehler.prefix(3).enumerated()), id: \.offset) { _, f in
                    HStack(alignment: .firstTextBaseline, spacing: 8) {
                        Text(f.runde).font(.system(size: 14, weight: .bold)).foregroundStyle(fehlerFarbe).frame(width: 34, alignment: .leading)
                        Text(f.besser.text(s)).font(.system(size: 14))
                    }
                }
                Text(L("Nächstes Mal: ", "Next time: ", s) + a.fokus.text(s)).font(.system(size: 14, weight: .medium)).foregroundStyle(lebenFarbe)
            }.fixedSize(horizontal: false, vertical: true)
        }
    }

    private func stand(_ neue: Int, _ s: Sprache) -> String {
        if analysen.trainiert { return L("Der Coach wird angepasst", "Tuning the coach", s) }
        if analysen.laufend != nil { return L("Letzte Partie wird analysiert", "Reviewing your last game", s) }
        if !z.analyseAktiv { return L("Automatische Analyse ist aus", "Automatic review is off", s) }
        return L("\(neue) von \(AnalyseSpeicher.takt) Partien bis zur nächsten Anpassung", "\(neue) of \(AnalyseSpeicher.takt) games until the next update", s)
    }

    private func anweisungen(_ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 18) {
            Text(L("Darauf achtet dein Coach", "What your coach watches for", s)).font(.system(size: 17, weight: .bold))
            if analysen.anweisungen.isEmpty {
                Text(analysen.akte.training == nil
                     ? L("Nach \(AnalyseSpeicher.takt) analysierten Partien stehen hier deine wiederkehrenden Fehler und was der Coach dagegen sagt.", "After \(AnalyseSpeicher.takt) reviewed games, your recurring mistakes and what the coach does about them show up here.", s)
                     : L("Zurzeit gibt es keine persönlichen Anweisungen.", "There are no personal instructions right now.", s))
                    .font(.system(size: 15)).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
            }
            ForEach(analysen.anweisungen) { a in
                HStack(alignment: .top, spacing: 14) {
                    Toggle("", isOn: Binding(get: { a.aktiv }, set: { analysen.schalte(a.id, $0); z.uebernimmAnweisungen() })).labelsHidden().toggleStyle(.switch).controlSize(.small)
                        .accessibilityLabel(a.text.text(s))
                    VStack(alignment: .leading, spacing: 5) {
                        Text(a.text.text(s)).font(.system(size: 15, weight: .semibold))
                        Text(a.grund.text(s)).font(.system(size: 14))
                        Text("\(a.bedingung(s))  ·  \(a.art.titel(s))  ·  \(L("aus \(a.belege.count) Partien", "from \(a.belege.count) games", s))\(a.urheber == .coach ? L("  ·  Korrektur am Coach", "  ·  coach correction", s) : "")").font(.system(size: 13)).foregroundStyle(.secondary)
                    }.fixedSize(horizontal: false, vertical: true).opacity(a.aktiv ? 1 : 0.45)
                }
            }
        }.frame(maxWidth: .infinity, alignment: .leading)
    }

    private func bilanz(_ s: Sprache) -> some View {
        let l = analysen.bilanz, vergleich = l.contains { $0.vorher > 0 }
        return VStack(alignment: .leading, spacing: 14) {
            Text(L("Fehler in den letzten \(AnalyseSpeicher.takt) Partien", "Mistakes in your last \(AnalyseSpeicher.takt) games", s)).font(.system(size: 17, weight: .bold)).fixedSize(horizontal: false, vertical: true)
            ForEach(l) { b in
                VStack(alignment: .leading, spacing: 5) {
                    HStack {
                        Text(b.art.titel(s)).font(.system(size: 14, weight: .medium))
                        Spacer()
                        Text("\(b.jetzt)").font(.system(size: 14, weight: .bold).monospacedDigit())
                        if vergleich { Text(L("vorher \(b.vorher)", "was \(b.vorher)", s)).font(.system(size: 13).monospacedDigit()).foregroundStyle(b.jetzt < b.vorher ? lebenFarbe : .secondary) }
                    }
                    ZStack(alignment: .leading) {
                        RoundedRectangle(cornerRadius: 3).fill(Color(red: 0.93, green: 0.94, blue: 0.96)).frame(height: 7)
                        RoundedRectangle(cornerRadius: 3).fill(fehlerFarbe.opacity(0.8)).frame(width: 290 * CGFloat(b.jetzt) / CGFloat(AnalyseSpeicher.takt), height: 7)
                    }
                }
            }
        }
    }
}
