import WebKit

@MainActor protocol StellungRechnerArt: AnyObject {
    var beiAntwort: ((StellungAntwort) -> Void)? { get set }
    var beiAusfall: ((RechnerAus) -> Void)? { get set }
    var aus: Bool { get }
    func vorbereite()
    func rechne(_ anfrage: StellungAnfrage)
    func stopp()
    func gibFrei()
}

private final class StellungBote: NSObject, WKScriptMessageHandler {
    weak var ziel: StellungRechner?

    func userContentController(_ c: WKUserContentController, didReceive m: WKScriptMessage) {
        guard let text = m.body as? String else { return }
        MainActor.assumeIsolated { ziel?.empfange(text) }
    }
}

@MainActor final class StellungRechner: NSObject, StellungRechnerArt, WKNavigationDelegate {
    static let neustarts = 2
    private static let seite = #"<!DOCTYPE html><html><head><meta charset="utf-8"><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline' 'unsafe-eval' 'wasm-unsafe-eval' blob:; worker-src blob:; connect-src 'none'"></head><body></body></html>"#
    private static let sperren = #"[{"trigger":{"url-filter":"^https?:"},"action":{"type":"block"}},{"trigger":{"url-filter":"^wss?:"},"action":{"type":"block"}},{"trigger":{"url-filter":"^ftp:"},"action":{"type":"block"}}]"#

    var beiAntwort: ((StellungAntwort) -> Void)?
    var beiAusfall: ((RechnerAus) -> Void)?
    private(set) var aus = false
    private(set) var ausfaelle = 0
    private(set) var bereit = false
    private(set) var sicht: WKWebView?
    private var auftrag: StellungAnfrage?
    private let skript: String
    private let daten: String
    private let kerne: Int
    private let frist: Duration
    private var generation = 0
    private var aufbau: Task<Void, Never>?
    private var wache: Task<Void, Never>?
    private var taetigkeit: NSObjectProtocol?

    init(skript: String, daten: String, kerne: Int = StellungRechner.kerne, frist: Duration = .seconds(15)) {
        self.skript = skript
        self.daten = daten
        self.kerne = kerne
        self.frist = frist
        super.init()
    }

    nonisolated static var kerne: Int { StellungRegeln.kerne(ProcessInfo.processInfo.activeProcessorCount) }

    static func mitgeliefert(_ ordner: URL = Daten.ordner) -> StellungRechner? {
        let o = ordner.appending(path: "stellung", directoryHint: .isDirectory)
        guard let skript = try? String(contentsOf: o.appending(path: "rechner.js"), encoding: .utf8),
              let daten = try? String(contentsOf: o.appending(path: "spiel.json"), encoding: .utf8) else { return nil }
        return StellungRechner(skript: skript, daten: daten)
    }

    func vorbereite() {
        if !aus && sicht == nil && aufbau == nil { baue() }
    }

    func rechne(_ anfrage: StellungAnfrage) {
        guard !aus else { return }
        auftrag = anfrage
        if taetigkeit == nil { taetigkeit = ProcessInfo.processInfo.beginActivity(options: [.userInitiatedAllowingIdleSystemSleep, .latencyCritical], reason: "Aufstellung") }
        stelleWache()
        if sicht == nil && aufbau == nil { baue() } else { sende() }
    }

    func stopp() {
        auftrag = nil
        ruhe()
        if bereit { sicht?.evaluateJavaScript("stellung.stopp(); true", completionHandler: nil) }
    }

    func gibFrei() {
        auftrag = nil
        ruhe()
        raeume()
    }

    private func ruhe() {
        wache?.cancel()
        wache = nil
        if let t = taetigkeit { ProcessInfo.processInfo.endActivity(t) }
        taetigkeit = nil
    }

    private func raeume() {
        generation += 1
        bereit = false
        aufbau?.cancel()
        aufbau = nil
        sicht?.navigationDelegate = nil
        sicht?.configuration.userContentController.removeAllScriptMessageHandlers()
        sicht?.stopLoading()
        sicht?.removeFromSuperview()
        sicht = nil
    }

    private func stelleWache() {
        wache?.cancel()
        let nr = auftrag?.nr, frist = frist
        wache = Task { [weak self] in
            try? await Task.sleep(for: frist)
            guard !Task.isCancelled, let self, self.auftrag != nil, self.auftrag?.nr == nr else { return }
            self.scheitere(self.generation)
        }
    }

    private func scheitere(_ g: Int) {
        guard g == generation, !aus else { return }
        raeume()
        ausfaelle += 1
        if ausfaelle > Self.neustarts {
            aus = true
            auftrag = nil
            ruhe()
            beiAusfall?(.absturz)
        } else if auftrag != nil {
            stelleWache()
            baue()
        }
    }

    private func baue() {
        let g = generation
        aufbau = Task { [weak self] in
            let regeln = try? await WKContentRuleListStore.default().compileContentRuleList(forIdentifier: "stellung-ohne-netz", encodedContentRuleList: Self.sperren)
            guard let self, g == self.generation else { return }
            guard let regeln else { return self.scheitere(g) }
            self.oeffne(regeln)
        }
    }

    private func oeffne(_ regeln: WKContentRuleList) {
        let k = WKWebViewConfiguration()
        k.websiteDataStore = .nonPersistent()
        k.preferences.inactiveSchedulingPolicy = .none
        Self.ungedrosselt(k.preferences)
        let bote = StellungBote()
        bote.ziel = self
        k.userContentController.add(bote, name: "stellung")
        k.userContentController.add(regeln)
        k.userContentController.addUserScript(WKUserScript(source: "window.stellungRueckruf = t => window.webkit.messageHandlers.stellung.postMessage(t)", injectionTime: .atDocumentStart, forMainFrameOnly: true))
        k.userContentController.addUserScript(WKUserScript(source: skript, injectionTime: .atDocumentEnd, forMainFrameOnly: true))
        let w = WKWebView(frame: CGRect(x: 0, y: 0, width: 2, height: 2), configuration: k)
        w.navigationDelegate = self
        sicht = w
        w.loadHTMLString(Self.seite, baseURL: nil)
    }

    private static func ungedrosselt(_ p: WKPreferences) {
        for n in ["pageVisibilityBasedProcessSuppressionEnabled", "hiddenPageDOMTimerThrottlingEnabled"] {
            guard p.responds(to: NSSelectorFromString("_set" + n.prefix(1).uppercased() + n.dropFirst() + ":")) else { continue }
            p.setValue(false, forKey: n)
        }
    }

    func webView(_ w: WKWebView, didFinish n: WKNavigation!) {
        guard w === sicht else { return }
        let g = generation
        aufbau = Task { [weak self] in
            guard let self else { return }
            do {
                _ = try await w.callAsyncJavaScript("await stellung.start(daten, { kerne }); return true", arguments: ["daten": self.daten, "kerne": self.kerne], contentWorld: .page)
            } catch { return self.scheitere(g) }
            guard g == self.generation else { return }
            self.bereit = true
            self.sende()
        }
    }

    func webView(_ w: WKWebView, didFail n: WKNavigation!, withError e: Error) {
        if w === sicht { scheitere(generation) }
    }

    func webView(_ w: WKWebView, didFailProvisionalNavigation n: WKNavigation!, withError e: Error) {
        if w === sicht { scheitere(generation) }
    }

    func webView(_ w: WKWebView, decidePolicyFor a: WKNavigationAction, decisionHandler: @escaping @MainActor (WKNavigationActionPolicy) -> Void) {
        let ziel = a.request.url?.absoluteString ?? ""
        decisionHandler(ziel == "about:blank" ? .allow : .cancel)
    }

    func webViewWebContentProcessDidTerminate(_ w: WKWebView) {
        if w === sicht { scheitere(generation) }
    }

    private func sende() {
        guard bereit, let w = sicht, let a = auftrag,
              let o = try? JSONSerialization.jsonObject(with: Data(a.json.utf8)) else { return }
        let g = generation, nr = a.nr
        w.callAsyncJavaScript("await stellung.rechne(anfrage); return true", arguments: ["anfrage": o], in: nil, in: .page) { [weak self] ergebnis in
            if case .failure = ergebnis, self?.auftrag?.nr == nr { self?.scheitere(g) }
        }
    }

    func empfange(_ text: String) {
        guard let a = StellungAntwort.lesen(text), let offen = auftrag, a.nr == offen.nr else { return }
        if a.art == "fertig" || a.art == "fehler" {
            auftrag = nil
            ruhe()
        }
        beiAntwort?(a)
    }
}
