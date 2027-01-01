import Foundation

enum Planwahl {
    static func engineAlsStandard(_ d: UserDefaults) {
        guard !d.bool(forKey: "engineStandard") else { return }
        if d.string(forKey: "coachStil") != CoachStil.sologesang.rawValue { d.set(CoachStil.engine.rawValue, forKey: "coachStil") }
        d.set(true, forKey: "engineStandard")
    }

    private static func finde(_ plan: Plan, _ quelle: String?) -> Int? {
        quelle.flatMap { q in plan.comps.firstIndex { $0.quelle == q } }
    }

    private static func begrenzt(_ i: Int, _ plan: Plan) -> Int { min(max(0, i), max(0, plan.comps.count - 1)) }

    private static func schluessel(_ engine: Bool) -> String { engine ? "engineWechsel" : "wechsel" }

    static func lade(_ d: UserDefaults, _ plan: Plan, engine: Bool) -> (index: Int, wechsel: Wechsel?) {
        let w = d.data(forKey: schluessel(engine))
            .flatMap { try? JSONDecoder().decode(Wechsel.self, from: $0) }
            .flatMap { $0.gilt(comps: plan.comps.count) ? $0 : nil }
        guard engine else { return w.map { ($0.zu, $0) } ?? (begrenzt(d.integer(forKey: "comp"), plan), nil) }
        let i = finde(plan, d.string(forKey: "engineComp")) ?? 0
        return (i, w?.zu == i ? w : nil)
    }

    static func merke(_ d: UserDefaults, _ plan: Plan, engine: Bool, index: Int) {
        guard engine else { return d.set(index, forKey: "comp") }
        if plan.comps.indices.contains(index) { d.set(plan.comps[index].quelle, forKey: "engineComp") }
    }

    static func merkeWechsel(_ d: UserDefaults, engine: Bool, _ wechsel: Wechsel?) {
        if let wechsel, let raw = try? JSONEncoder().encode(wechsel) { d.set(raw, forKey: schluessel(engine)) } else { d.removeObject(forKey: schluessel(engine)) }
    }

    static func umschalten(_ d: UserDefaults, bisher: Comp, neu: Plan, engine: Bool) -> Int {
        if let w = d.data(forKey: schluessel(false)).flatMap({ try? JSONDecoder().decode(Wechsel.self, from: $0) }), w.zu >= 0 { d.set(w.zu, forKey: "comp") }
        d.removeObject(forKey: schluessel(false))
        d.removeObject(forKey: schluessel(true))
        return finde(neu, bisher.quelle) ?? lade(d, neu, engine: engine).index
    }

    static func anfang(_ d: UserDefaults, _ plan: Plan, uebernommen: String?) -> String? {
        if finde(plan, uebernommen) != nil { return uebernommen }
        let gemerkt = d.string(forKey: "engineComp")
        return finde(plan, gemerkt) != nil ? gemerkt : nil
    }

    static func nachUpdate(_ d: UserDefaults, vorher: Plan, neu: Plan) {
        let alt = d.integer(forKey: "comp")
        let name = vorher.comps.isEmpty ? nil : vorher.comps[begrenzt(alt, vorher)].name
        d.set(neu.comps.firstIndex { $0.name == name } ?? begrenzt(alt, neu), forKey: "comp")
        d.removeObject(forKey: schluessel(false))
    }
}

enum CompListe {
    private static let stufen = ["S", "A", "B", "C", "X"]

    static func stufe(_ c: Comp) -> String? { c.quelle.flatMap { StrategieBasis.basis.comps[$0]?.stufe } }

    static func engine(_ plan: Plan, rang: Rang, suche: String) -> [Int] {
        let frage = suche.trimmingCharacters(in: .whitespaces)
        func schnitt(_ c: Comp) -> Double { c.raenge?[rang.statistik] ?? Double(c.schnitt) ?? 9 }
        func rangfolge(_ c: Comp) -> Int { stufe(c).flatMap { stufen.firstIndex(of: $0) } ?? stufen.count }
        func passt(_ c: Comp) -> Bool {
            frage.isEmpty || [c.fuer(.de).name, c.fuer(.en).name, c.stil].contains { $0.localizedCaseInsensitiveContains(frage) }
        }
        return plan.comps.indices.filter { passt(plan.comps[$0]) }.sorted {
            (rangfolge(plan.comps[$0]), schnitt(plan.comps[$0]), $0) < (rangfolge(plan.comps[$1]), schnitt(plan.comps[$1]), $1)
        }
    }
}
