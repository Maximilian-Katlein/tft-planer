import SwiftUI

struct KontoUndMetaSheet: View {
    @ObservedObject var z: Zustand

    private var claude: Bool {
        z.anbieter == .claude || (z.anbieter == .api && z.apiKey.trimmingCharacters(in: .whitespaces).hasPrefix("sk-ant-"))
    }

    var body: some View {
        let s = z.sprache
        VStack(alignment: .leading, spacing: 0) {
            HStack(alignment: .center) {
                Text(L("Konto & KI-Meta-Agent", "Account & AI Meta Agent", s)).font(ZugStil.breit(26))
                Spacer()
                Button(L("Schließen", "Close", s)) { z.zeigeKontoSheet = false }
                    .buttonStyle(FensterKnopf())
                    .keyboardShortcut(.cancelAction)
            }
            .padding(.bottom, 18)

            Text(L("KI-Subscription / Anbieter verbinden", "Connect AI Subscription / Provider", s)).font(ZugStil.normal(15, .halb)).padding(.bottom, 10)
            Auswahlfeld(name: L("Anbieter", "Provider", s), werte: AboAnbieter.allCases.map { $0 }, wahl: $z.anbieter, breite: 568) { $0.titel }
                .padding(.bottom, 10)
            HStack(spacing: 8) {
                Circle().fill(z.anbieterBereit(z.anbieter) ? FensterFarben.gruen : FensterFarben.gold).frame(width: 10, height: 10)
                Text(z.anbieterBereit(z.anbieter)
                     ? L("\(z.anbieter.titel) ist bereit.", "\(z.anbieter.titel) is ready.", s)
                     : L("\(z.anbieter.titel) nicht gefunden. CLI installieren und einloggen.", "\(z.anbieter.titel) not found. Install the CLI and sign in.", s))
                    .fixedSize(horizontal: false, vertical: true)
                Spacer()
                if z.anbieter != .api {
                    Button(L("Abo verbinden (Login)", "Connect Subscription (Login)", s)) { CliSuche.oeffneLoginImTerminal(fuer: z.anbieter) }
                        .buttonStyle(FensterKnopf())
                }
            }
            .frame(minHeight: 38)
            .padding(.bottom, 10)
            if claude {
                HStack(spacing: 10) {
                    Text(L("Claude-Modell:", "Claude model:", s))
                    Auswahlfeld(name: L("Claude-Modell", "Claude model", s), werte: CoachModell.live.map { $0 }, wahl: $z.modell, breite: 140) { $0.titel }
                }
            }
            if z.anbieter == .api {
                Text(L("Anthropic (sk-ant-…), Gemini (AIza…) oder OpenAI (sk-…) Key:", "Anthropic (sk-ant-…), Gemini (AIza…) or OpenAI (sk-…) key:", s))
                    .font(ZugStil.normal(14, .medium)).foregroundStyle(FensterFarben.leise).padding(.top, 8).padding(.bottom, 4)
                SecureField("", text: $z.apiKey)
                    .textFieldStyle(.plain)
                    .padding(.horizontal, 12).frame(height: 36)
                    .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(FensterFarben.rand))
                    .accessibilityLabel("API-Key")
            }
            if z.mitEngine {
                hinweis(L("Ohne KI funktioniert der Engine-Coach vollständig, nur Verkaufsmarker und Trägernamen fehlen.", "Without AI the engine coach works fully, only sell markers and carrier names are missing.", s))
                    .padding(.top, 10)
            }

            Text(L("KI-Meta-Research-Agent", "AI Meta Research Agent", s)).font(ZugStil.normal(15, .halb)).padding(.top, 24).padding(.bottom, 10)
            hinweis(L("Der Agent lädt die besten Comps von TFTAcademy, ergänzt Schnitt und Positionen von tft.build und baut daraus mit deinem KI-Abo neue Spielpläne. Angeheftete Comps bleiben immer dabei.",
                      "The agent loads the best comps from TFTAcademy, adds average placement and positions from tft.build, and builds new game plans with your AI subscription. Pinned comps always stay.", s))
                .padding(.bottom, 10)
            if claude {
                HStack(spacing: 10) {
                    Text(L("Modell für den Meta-Check:", "Meta check model:", s))
                    Auswahlfeld(name: L("Modell für den Meta-Check", "Meta check model", s), werte: CoachModell.meta.map { $0 }, wahl: $z.metaModell, breite: 140) { $0.titel }
                        .disabled(z.metaLaedt)
                }
                .padding(.bottom, 10)
            }
            HStack(spacing: 8) {
                Button(z.metaLaedt ? L("Agent recherchiert…", "Agent researching…", s) : L("Meta jetzt per KI aktualisieren", "Update Meta with AI now", s)) { z.aktualisiereMetaMitAgent() }
                    .buttonStyle(FensterKnopf(art: .primaer))
                    .disabled(z.metaLaedt || !z.anbieterBereit(z.anbieter))
                Button(L("Standard-Meta wiederherstellen", "Restore default meta", s)) { z.stelleStandardMetaWiederHer() }
                    .buttonStyle(FensterKnopf())
                    .disabled(z.metaLaedt)
            }
            if !z.metaStatus.isEmpty {
                Text(z.metaStatus).font(ZugStil.normal(14, .medium)).fixedSize(horizontal: false, vertical: true).padding(.top, 8)
            }
        }
        .padding(26)
        .frame(width: 620, alignment: .leading)
        .fixedSize(horizontal: false, vertical: true)
        .font(ZugStil.normal(15, .medium))
        .foregroundStyle(ZugFarben.tinte)
        .background(Color.white)
        .environment(\.colorScheme, .light)
    }

    private func hinweis(_ t: String) -> some View {
        Text(t).font(ZugStil.normal(14, .medium)).foregroundStyle(FensterFarben.leise).fixedSize(horizontal: false, vertical: true)
    }
}
