import Foundation

struct EngineAnfrage: Equatable {
    let lage: EngineLage
    let bonus: [String: Double]
    let fest: String?
    let hp: Int?
    var start: String? = nil
}

struct EngineErgebnis {
    let anfrage: EngineAnfrage
    let rat: VerlaufRat
    let stand: Int
}

private actor EngineKern {
    private let engine: Engine
    private var verlauf: EngineVerlauf?
    private var partie = 0

    init(_ engine: Engine) { self.engine = engine }

    func rechne(_ a: EngineAnfrage, partie neu: Int) -> VerlaufRat {
        if neu != partie { verlauf = nil }
        partie = neu
        var v = verlauf ?? EngineVerlauf(engine: engine, start: a.lage.runde.stage >= 3 ? a.start : nil, nurStark: true)
        let rat = v.neu(a.lage, bonus: a.bonus, fest: a.fest)
        verlauf = v
        return rat
    }
}

@MainActor final class EngineRechner {
    private let kern: EngineKern
    private let sammeln: Duration
    private var letzte: EngineAnfrage?
    private var stand = 0
    private var partie = 0
    private var lauf: Task<Void, Never>?

    init(_ engine: Engine, sammeln: Duration = .milliseconds(80)) {
        kern = EngineKern(engine)
        self.sammeln = sammeln
    }

    func aktuell(_ s: Int) -> Bool { s == stand }

    func rechne(_ anfrage: EngineAnfrage, fertig: @escaping @MainActor (EngineErgebnis) -> Void) {
        guard anfrage != letzte else { return }
        letzte = anfrage
        stand += 1
        let s = stand, p = partie, pause = sammeln, kern = kern
        lauf = Task.detached(priority: .userInitiated) { [weak self] in
            if pause > .zero { try? await Task.sleep(for: pause) }
            guard await self?.aktuell(s) == true else { return }
            let rat = await kern.rechne(anfrage, partie: p)
            await MainActor.run { [weak self] in
                if self?.aktuell(s) == true { fertig(EngineErgebnis(anfrage: anfrage, rat: rat, stand: s)) }
            }
        }
    }

    func ruhe() async {
        while let l = lauf {
            await l.value
            if l == lauf { return }
        }
    }

    func vergiss() {
        letzte = nil
        stand += 1
        partie += 1
    }
}
