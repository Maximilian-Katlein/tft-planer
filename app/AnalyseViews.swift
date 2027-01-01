import SwiftUI

private let goldFarbe = FensterFarben.gold
private let lebenFarbe = FensterFarben.gruen
private let fehlerFarbe = FensterFarben.rot
private let coachFarbe = FensterFarben.coach
private let akzent = ZugFarben.violett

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
            Text(t).font(ZugStil.normal(13.5, .medium)).foregroundStyle(FensterFarben.leise)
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
                ctx.draw(Text(r.id).font(ZugStil.normal(12.5, .halb)).foregroundStyle(ZugFarben.tinte), at: CGPoint(x: mitte, y: g.height - 8))
            }
            if let l = r.level, l != levelZuletzt {
                ctx.draw(Text("L\(l)").font(ZugStil.normal(12.5)).foregroundStyle(akzent), at: CGPoint(x: mitte, y: g.height - 23))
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
                Text(platzText(partie.platz, s)).font(ZugStil.breit(18)).foregroundStyle(platzSchrift(partie.platz)).frame(width: 50, height: 36).background(platzFarbe(partie.platz), in: RoundedRectangle(cornerRadius: 8))
                Text(partie.comps.map { $0.titel(s) }.joined(separator: " → ")).font(ZugStil.breit(24)).lineLimit(1)
                Spacer()
                Button(L("Schließen", "Close", s)) { zu() }.keyboardShortcut(.cancelAction).buttonStyle(FensterKnopf())
            }
            if let m = z.rekorder.lade(partie.id), !m.runden.isEmpty {
                let i = min(auswahl, m.runden.count - 1)
                GeometryReader { g in
                    let links = max(480, (g.size.width - 26) * 0.6)
                    HStack(alignment: .top, spacing: 26) {
                        VStack(alignment: .leading, spacing: 0) {
                            Group {
                                if let spieler, spieler.hatFilm {
                                    FilmAnsicht(spieler: spieler, mitschnitt: m, auswahl: $auswahl, sprache: s)
                                } else {
                                    bild(m.runden[i], s)
                                }
                            }
                            .frame(maxWidth: .infinity, minHeight: 180, maxHeight: .infinity)
                            rundenText(m, i, s).padding(.top, 12).frame(height: 108, alignment: .topLeading).clipped()
                            RundenLeiste(mitschnitt: m, fehler: a?.fehler ?? [], sprache: s, auswahl: Binding(get: { i }, set: { waehle($0, m) })).frame(height: 154)
                        }
                        .frame(width: links)
                        ScrollView {
                            VStack(alignment: .leading, spacing: 20) {
                                if z.chancenAn, PrognoseKurve.hat(partie.prognose) { PartieChancen(punkte: partie.prognose ?? [], sprache: s) }
                                bericht(a, m, s)
                            }.frame(maxWidth: .infinity, alignment: .leading).padding(.leading, 8).padding(.trailing, 8)
                        }
                    }
                }
            } else if z.chancenAn, PrognoseKurve.hat(partie.prognose) {
                PartieChancen(punkte: partie.prognose ?? [], sprache: s, hoehe: 320)
                Spacer(minLength: 0)
            }
        }
        .padding(22)
        .frame(minWidth: 850, idealWidth: 1096, maxWidth: .infinity, minHeight: 600, idealHeight: 800, maxHeight: .infinity, alignment: .topLeading)
        .font(ZugStil.normal(15, .medium))
        .foregroundStyle(ZugFarben.tinte).background(Color.white).environment(\.colorScheme, .light)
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
            Image(nsImage: b).resizable().aspectRatio(contentMode: .fit).clipShape(RoundedRectangle(cornerRadius: 8))
        } else {
            Text(L("Kein Bild zu \(r.id)", "No picture for \(r.id)", s)).font(ZugStil.normal(15.5, .medium)).foregroundStyle(FensterFarben.leise)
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
                Text(r.id).font(ZugStil.breit(24))
                wert("Level", spanne(r.levelStart, r.level))
                wert("Gold", spanne(r.goldStart, r.goldEnde))
                wert("HP", r.hp.map(String.init) ?? "–")
                if r.shopGelesen { wert("Rolls", "\(r.rolls)") }
            }
            .lineLimit(1)
            if let c = r.raete.last {
                HStack(alignment: .firstTextBaseline, spacing: 8) {
                    Text("Coach").font(ZugStil.normal(14.5)).foregroundStyle(akzent)
                    Text("\(LiveAktion(aus: c.aktion).titel(fuer: s)): \(c.schritt ?? c.empfehlung)").font(ZugStil.normal(14.5, .medium)).lineLimit(2)
                    Spacer(minLength: 0)
                    if let ja = m.befolgt(i) {
                        Text((ja ? "✓ " : "✕ ") + (ja ? L("befolgt", "followed", s) : L("nicht befolgt", "not followed", s)))
                            .font(ZugStil.normal(13.5, .halb)).foregroundStyle(ja ? lebenFarbe : fehlerFarbe).fixedSize()
                    }
                }
            }
            if !r.gekauft.isEmpty { Text(L("Gekauft: ", "Bought: ", s) + r.gekauft.joined(separator: ", ")).font(ZugStil.normal(14.5, .medium)).foregroundStyle(FensterFarben.leise).lineLimit(1) }
        }
    }

    private func wert(_ name: String, _ w: String) -> some View {
        HStack(alignment: .firstTextBaseline, spacing: 5) {
            Text(name).font(ZugStil.normal(14.5, .medium)).foregroundStyle(FensterFarben.leise)
            Text(w).font(ZugStil.normal(15, .halb)).monospacedDigit()
        }
    }

    @ViewBuilder private func bericht(_ a: PartieAnalyse?, _ m: Mitschnitt, _ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 20) {
            if let a {
                Text(a.fazit.text(s)).font(ZugStil.normal(17, .halb)).fixedSize(horizontal: false, vertical: true)
                abschnitt(L("Für die nächste Partie", "For your next game", s)) { Text(a.fokus.text(s)).font(ZugStil.normal(15, .medium)).fixedSize(horizontal: false, vertical: true) }
                abschnitt(L("Fehler", "Mistakes", s)) {
                    if a.fehler.isEmpty { Text(L("Keine belegbaren Fehler gefunden.", "No provable mistakes found.", s)).font(ZugStil.normal(15.5, .medium)).foregroundStyle(FensterFarben.leise) }
                    ForEach(Array(a.fehler.enumerated()), id: \.offset) { _, f in fehler(f, m, s) }
                }
                if !a.staerken.isEmpty {
                    abschnitt(L("Das war gut", "What went well", s)) {
                        ForEach(Array(a.staerken.enumerated()), id: \.offset) { _, x in
                            HStack(alignment: .firstTextBaseline, spacing: 8) {
                                Text(x.runde ?? "").font(ZugStil.normal(15.5)).foregroundStyle(lebenFarbe).frame(width: 34, alignment: .leading)
                                Text(x.text.text(s)).font(ZugStil.normal(15.5, .medium)).fixedSize(horizontal: false, vertical: true)
                            }
                        }
                    }
                }
            } else if analysen.laufend == partie.id {
                HStack(spacing: 10) {
                    ProgressView().controlSize(.small)
                    Text(L("Die Analyse läuft, das dauert ein paar Minuten.", "The review is running, this takes a few minutes.", s))
                }
            } else {
                Text(m.reicht ? L("Noch nicht ausgewertet", "Not reviewed yet", s) : L("Zu kurz für eine Analyse", "Too short to review", s)).font(ZugStil.normal(17, .halb))
                if let f = analysen.fehler[partie.id] { Text(f).font(ZugStil.normal(14.5, .medium)).foregroundStyle(fehlerFarbe).fixedSize(horizontal: false, vertical: true) }
                if m.reicht {
                    Button(L("Jetzt analysieren", "Review now", s)) { Task { await z.analysiere(partie) } }
                        .buttonStyle(FensterKnopf(art: .primaer)).disabled(analysen.beschaeftigt || !z.anbieterBereit(z.anbieter))
                }
            }
        }
    }

    private func abschnitt(_ titel: String, @ViewBuilder _ inhalt: () -> some View) -> some View {
        VStack(alignment: .leading, spacing: 10) {
            Text(titel).font(ZugStil.normal(15.5)).foregroundStyle(akzent)
            inhalt()
        }
    }

    private func fehler(_ f: Fehler, _ m: Mitschnitt, _ s: Sprache) -> some View {
        let gewaehlt = m.runden.indices.contains(auswahl) && m.runden[auswahl].id == f.runde
        return Button { if let i = m.runden.firstIndex(where: { $0.id == f.runde }) { auswahl = i; spieler?.springe(m.runden[i].zeit) } } label: {
            HStack(alignment: .top, spacing: 8) {
                Text(f.runde).font(ZugStil.normal(15.5)).foregroundStyle(fehlerFarbe).frame(width: 34, alignment: .leading)
                VStack(alignment: .leading, spacing: 4) {
                    HStack(spacing: 8) {
                        Text(f.art.titel(s)).font(ZugStil.normal(15.5))
                        if f.urheber == .coach { Text(L("lag am Coach", "coach's fault", s)).font(ZugStil.normal(13.5, .halb)).foregroundStyle(coachFarbe) }
                    }
                    Text(f.was.text(s)).font(ZugStil.normal(15.5, .medium))
                    Text(L("Besser: ", "Better: ", s) + f.besser.text(s)).font(ZugStil.normal(15.5, .medium)).foregroundStyle(lebenFarbe)
                }.multilineTextAlignment(.leading).fixedSize(horizontal: false, vertical: true)
            }
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(8)
            .background(gewaehlt ? FensterFarben.spur : .clear, in: RoundedRectangle(cornerRadius: 8))
            .contentShape(Rectangle())
        }.buttonStyle(.plain).padding(.horizontal, -8).padding(.vertical, -3)
    }
}

private struct FilmAnsicht: View {
    @ObservedObject var spieler: FilmSpieler
    let mitschnitt: Mitschnitt
    @Binding var auswahl: Int
    let sprache: Sprache

    var body: some View {
        VStack(alignment: .trailing, spacing: 6) {
            FilmFenster(player: spieler.player).clipShape(RoundedRectangle(cornerRadius: 8))
            Button(L("Video im Finder zeigen", "Show video in Finder", sprache)) { if let u = spieler.datei { NSWorkspace.shared.activateFileViewerSelecting([u]) } }
                .buttonStyle(.plain).font(ZugStil.normal(14.5)).foregroundStyle(ZugFarben.violett)
        }
        .onChange(of: spieler.stelle) { _, d in
            guard let d, let i = mitschnitt.runden.lastIndex(where: { $0.zeit <= d }), i != auswahl else { return }
            auswahl = i
        }
    }
}

func groesseText(_ bytes: Int64, _ s: Sprache) -> String {
    let z = NumberFormatter()
    z.locale = Locale(identifier: s == .de ? "de_AT" : "en_GB")
    z.numberStyle = .decimal
    func text(_ w: Double, _ stellen: Int) -> String {
        z.maximumFractionDigits = stellen
        return z.string(from: w as NSNumber) ?? ""
    }
    return bytes >= 1_000_000_000 ? "\(text(Double(bytes) / 1e9, 2)) GB" : bytes >= 1_000_000 ? "\(text(Double(bytes) / 1e6, 1)) MB" : "\(text(Double(bytes / 1000), 0)) KB"
}

struct VideoZeile: View {
    @ObservedObject var z: Zustand
    @ObservedObject var film: FilmRekorder

    var body: some View {
        let s = z.sprache
        FlowLayout(spacing: 14, lineSpacing: 4, mittig: true) {
            Toggle(L("Partien als Video aufnehmen", "Record games as video", s), isOn: $z.videoAktiv).toggleStyle(Haekchen()).marke("schalter.video")
            HStack(spacing: 8) {
                Text(L("Behalten", "Keep", s))
                Auswahlfeld(name: L("Behalten", "Keep", s), werte: [1, 3, 5, 10, 20], wahl: $z.videosFuer, breite: 150) { L("die letzten \($0)", "last \($0)", s) }
                    .disabled(!z.videoAktiv)
            }
            Text(groesseText(Int64(film.belegt()), s)).foregroundStyle(FensterFarben.leise)
            Button(L("Ordner öffnen", "Open folder", s)) {
                try? FileManager.default.createDirectory(at: film.ordner, withIntermediateDirectories: true)
                NSWorkspace.shared.open(film.ordner)
            }.buttonStyle(.plain).foregroundStyle(ZugFarben.violett).padding(.horizontal, 6).padding(.vertical, 2)
            if film.laeuft {
                HStack(spacing: 6) {
                    Circle().fill(fehlerFarbe).frame(width: 9, height: 9)
                    Text(L("Aufnahme läuft", "Recording", s)).font(ZugStil.normal(15, .halb)).foregroundStyle(fehlerFarbe)
                }
            }
            if let f = film.fehler { Text(f).foregroundStyle(fehlerFarbe).lineLimit(3).frame(maxWidth: 420, alignment: .leading) }
        }
    }
}

struct AnalyseSeite: View {
    @ObservedObject var z: Zustand
    @ObservedObject var analysen: AnalyseSpeicher
    @ObservedObject var film: FilmRekorder
    @State private var offen: Partie?

    private var letzte: (PartieAnalyse, Partie)? {
        guard let a = analysen.akte.analysen.max(by: { $0.zeit < $1.zeit }), let p = z.partien.partien.first(where: { $0.id == a.id }) else { return nil }
        return (a, p)
    }

    var body: some View {
        let s = z.sprache
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .center) {
                Text(L("Analyse", "Reviews", s)).font(ZugStil.breit(30))
                Spacer()
                Toggle(L("Partien automatisch analysieren", "Review games automatically", s), isOn: $z.analyseAktiv).toggleStyle(Haekchen()).marke("schalter.analyse")
            }
            .padding(.trailing, 8).padding(.bottom, 22)
            VideoZeile(z: z, film: film).padding(.bottom, 22)
            if let stand = stand(s) {
                HStack(spacing: 10) {
                    Text(stand).font(ZugStil.normal(16, .medium)).fixedSize(horizontal: false, vertical: true)
                    if analysen.beschaeftigt { ProgressView().controlSize(.small) }
                }
                .padding(.bottom, 22)
            }
            if let (_, p) = letzte { held(p, s).padding(.trailing, 8).padding(.bottom, 20) }
            HStack(alignment: .top, spacing: 0) {
                ScrollView {
                    VStack(alignment: .leading, spacing: 0) {
                        if let (a, _) = letzte { letzteAnalyse(a, s) }
                    }
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.trailing, 8).padding(.bottom, 30)
                }
                if !analysen.bilanz.isEmpty { bilanz(s).frame(width: 290).padding(.leading, 40).padding(.trailing, 8) }
            }
        }
        .padding(.top, 22).padding(.leading, 26).padding(.trailing, 18)
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .topLeading)
        .sheet(item: $offen) { PartieAnsicht(z: z, speicher: z.partien, analysen: analysen, partie: $0) }
    }

    private func held(_ p: Partie, _ s: Sprache) -> some View {
        ZStack(alignment: .topLeading) {
            LinearGradient(colors: [FensterFarben.nacht, ZugFarben.violett], startPoint: .leading, endPoint: .trailing)
            if let c = p.comps.last?.carry {
                Ausschnitt(c.bild, 0, 0.08, 1, 0.456)
                    .frame(width: 430)
                    .mask(LinearGradient(stops: [.init(color: .clear, location: 0), .init(color: .black.opacity(150 / 255), location: 0.28), .init(color: .black, location: 0.55)], startPoint: .leading, endPoint: .trailing))
                    .frame(maxWidth: .infinity, alignment: .trailing)
            }
            VStack(alignment: .leading, spacing: 4) {
                Text(L("Deine letzte Partie", "Your last game", s)).font(ZugStil.normal(17, .halb))
                Text(p.comps.last?.titel(s) ?? "").font(ZugStil.breit(34)).lineLimit(1).frame(maxWidth: 560, alignment: .leading)
            }
            .foregroundStyle(.white)
            .padding(.leading, 26).padding(.top, 20)
            HStack(spacing: 10) {
                Text(platzText(p.platz, s)).font(ZugStil.breit(20)).foregroundStyle(platzSchrift(p.platz))
                    .padding(.horizontal, 16).frame(height: 46)
                    .background(platzFarbe(p.platz), in: RoundedRectangle(cornerRadius: 9))
                Button(L("Ganze Analyse öffnen", "Open full review", s)) { offen = p }
                    .buttonStyle(FensterKnopf(art: .gelb, hoehe: 46, schrift: 17))
                    .marke("analyse.oeffnen")
            }
            .padding(.leading, 26).padding(.bottom, 22)
            .frame(maxHeight: .infinity, alignment: .bottomLeading)
        }
        .frame(height: 196)
        .clipShape(RoundedRectangle(cornerRadius: 12))
    }

    private func letzteAnalyse(_ a: PartieAnalyse, _ s: Sprache) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(a.fazit.text(s)).font(ZugStil.normal(20))
            ForEach(Array(a.fehler.prefix(3).enumerated()), id: \.offset) { _, f in
                HStack(alignment: .firstTextBaseline, spacing: 0) {
                    Text(f.runde).font(ZugStil.normal(16)).foregroundStyle(fehlerFarbe).frame(width: 48, alignment: .leading)
                    Text(f.besser.text(s)).font(ZugStil.normal(16, .medium))
                }
            }
            Text(L("Nächstes Mal: ", "Next time: ", s) + a.fokus.text(s)).font(ZugStil.normal(16, .medium)).foregroundStyle(lebenFarbe)
        }
        .fixedSize(horizontal: false, vertical: true)
    }

    private func stand(_ s: Sprache) -> String? {
        if analysen.laufend != nil { return L("Letzte Partie wird analysiert", "Reviewing your last game", s) }
        if !z.analyseAktiv { return L("Automatische Analyse ist aus", "Automatic review is off", s) }
        return analysen.akte.analysen.isEmpty ? L("Nach deiner nächsten Partie steht hier die Analyse.", "Your review shows up here after your next game.", s) : nil
    }

    private func bilanz(_ s: Sprache) -> some View {
        let l = analysen.bilanz, vergleich = l.contains { $0.vorher > 0 }
        return VStack(alignment: .leading, spacing: 0) {
            Text(L("Fehler in den letzten \(AnalyseSpeicher.takt) Partien", "Mistakes in your last \(AnalyseSpeicher.takt) games", s)).font(ZugStil.normal(20)).fixedSize(horizontal: false, vertical: true)
            ForEach(l) { b in
                VStack(alignment: .leading, spacing: 5) {
                    HStack(spacing: 8) {
                        Text(b.art.titel(s)).font(ZugStil.normal(16, .medium))
                        Spacer(minLength: 0)
                        Text("\(b.jetzt)").font(ZugStil.normal(16)).monospacedDigit()
                        if vergleich { Text(L("vorher \(b.vorher)", "was \(b.vorher)", s)).font(ZugStil.normal(15, .medium)).monospacedDigit().foregroundStyle(b.jetzt < b.vorher ? lebenFarbe : FensterFarben.leise) }
                    }
                    ZStack(alignment: .leading) {
                        RoundedRectangle(cornerRadius: 3).fill(FensterFarben.seite).frame(height: 7)
                        RoundedRectangle(cornerRadius: 3).fill(ZugFarben.pink).frame(width: 290 * CGFloat(b.jetzt) / CGFloat(AnalyseSpeicher.takt), height: 7)
                    }
                }
                .padding(.top, 16)
            }
        }
    }
}
