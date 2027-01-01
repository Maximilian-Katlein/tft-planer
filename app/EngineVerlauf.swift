import Foundation

struct VerlaufKarte: Hashable {
    let platz: Int
    let unit: String
    let wert: Double
    let grund: String
    let spaeter: Bool
}

struct VerlaufRat: Hashable {
    let zug: EngineZug
    let comp: String
    let wechsel: Bool
    let von: String?
    let boden, teil, noch, ziellevel: Int
    let karten: [VerlaufKarte]
    let erledigt: Bool
    let marker: [EngineMarker]
    let faelle: EngineFaelle
    let kompass: [EngineAnteil]
    let ziel: EngineZiel
    let offen: Bool
    let anteil: Double
    var fahrplan: ZugDann? = nil
}

struct EngineVerlauf {
    static let tipp = 0.2

    private struct Beginn {
        let gold, level, xp: Int
        let xpStand: Int?
    }

    let engine: Engine
    private let nurStark: Bool
    private var comp: String?
    private var runde: Runde?
    private var beginn: Beginn?
    private var urteil: EngineUrteil?
    private var wunsch: (comp: String, runde: Runde)?
    private var gewechselt: Runde?
    private var letzte: [(name: String, wert: Double)]?
    private var verlassen: Set<String> = []
    private var erbe = false
    private var fertig = false
    private var leer = false
    private var hp = 0
    private var brett = false

    init(engine: Engine, start: String? = nil, nurStark: Bool = false) {
        self.engine = engine
        self.nurStark = nurStark
        comp = start
        erbe = start != nil
    }

    mutating func vergiss() {
        self = EngineVerlauf(engine: engine, nurStark: nurStark)
    }

    private static func xpGesamt(_ st: EngineLage) -> Int {
        Engine.xps[2..<max(2, min(st.level, Engine.xps.count))].reduce(0, +) + (st.xp ?? 0)
    }

    mutating func neu(_ st: EngineLage, bonus: [String: Double] = [:], fest: String? = nil) -> VerlaufRat {
        let r = st.runde
        var neueRunde = r != runde
        if let alte = runde, Engine.zeit(r) < Engine.zeit(alte) - 6 {
            vergiss()
            neueRunde = true
        }
        let nur = nurStark ? engine.auswahl(dazu: [comp, fest]) : nil
        let ko = letzte.flatMap { l in r.stage >= 3 && st.brett.isEmpty && (fest == nil || l.contains { $0.name == fest }) ? l : nil } ?? engine.kompass(st, bonus: bonus, nur: nur)
        letzte = ko
        let p = Dictionary(ko.map { ($0.name, $0.wert) }) { a, _ in a }
        let top = ko[0].name, alt = comp, erst = erbe && !st.brett.isEmpty
        var aktuell: String
        if let fest, p[fest] != nil {
            aktuell = fest
            wunsch = nil
        } else if let c = comp, p[c] != nil {
            aktuell = c
            if top != c, gewechselt != r {
                let frueh = r.stage == 2, schwelle = frueh ? engine.modell.offen : engine.modell.wechsel
                let vor = p[top]! - p[c]! - (verlassen.contains(top) ? engine.modell.zurueck : 0), gesperrt = frueh && (bonus[c] ?? 0) <= -1 && (bonus[top] ?? 0) > -1
                let gewuenscht = wunsch.map { $0.comp == top && $0.runde != r } ?? false
                if vor >= 0.3 || gesperrt || (vor >= schwelle && (erst || frueh || gewuenscht)) {
                    aktuell = top
                    wunsch = nil
                } else if vor >= schwelle {
                    if wunsch?.comp != top { wunsch = (top, r) }
                } else {
                    wunsch = nil
                }
            } else if top == c {
                wunsch = nil
            }
        } else {
            aktuell = top
            erbe = st.brett.isEmpty
        }
        comp = aktuell
        let dreht = alt != nil && aktuell != alt
        if dreht, let alt {
            gewechselt = r
            if r.stage >= 3, !erst { verlassen.insert(alt) }
        }
        if erst { erbe = false }
        let jetzt = engine.urteil(st, comp: aktuell, bonus: bonus, fest: true, nur: nur)
        if neueRunde || dreht || urteil == nil || st.gold >= beginn!.gold {
            runde = r
            beginn = Beginn(gold: st.gold, level: st.level, xp: Self.xpGesamt(st), xpStand: st.xp ?? 0)
            urteil = jetzt
            fertig = false
            leer = false
            hp = st.hp
            brett = !st.brett.isEmpty
        } else if !fertig && (abs(st.hp - hp) >= 5 || !st.brett.isEmpty && !brett) {
            var damals = st
            damals.gold = beginn!.gold
            damals.level = beginn!.level
            damals.xp = beginn!.xpStand
            urteil = engine.urteil(damals, comp: aktuell, bonus: bonus, fest: true, nur: nur)
            hp = st.hp
            brett = !st.brett.isEmpty
        }
        let u = urteil!, start = beginn!, z = u.zug
        let hoch = st.level > start.level
        let genug = !Engine.notfall(r.stage, st.hp) && jetzt.ziel.unit == u.ziel.unit && u.ziel.habe < u.ziel.will && u.ziel.will <= jetzt.ziel.habe
        if z == .level && hoch
            || z == .xpTeil && (hoch || Self.xpGesamt(st) >= start.xp + 4 * u.teil)
            || genug && (z == .rollen || z == .levelRollen && hoch) {
            fertig = true
        }
        if z == .rollen || z == .levelRollen && hoch { leer = st.gold <= u.boden + (leer ? 9 : 1) }
        let erledigt = fertig || leer
        let zug: EngineZug = erledigt ? .sparen : z == .levelRollen && hoch ? .rollen : z
        let noch = zug == .level || zug == .levelRollen ? Engine.xpgold(Engine.xprest(st.level, st.xp ?? 0)) : 0
        let teil = zug == .xpTeil ? min(u.teil, max(0, Int((Double(start.xp + 4 * u.teil - Self.xpGesamt(st)) / 4).rounded(.up)))) : 0
        var karten: [VerlaufKarte] = []
        var frei = st.gold - noch - 4 * teil
        let plan = engine.buch.plaene[aktuell]!
        for k in jetzt.karten {
            let n = engine.stueck(st, k.unit)
            let stern = n % 3 == 2 && n < 9 && (plan.hat(k.unit) || (st.brett[k.unit] ?? 0) > 0.6)
            let wert = stern ? max(k.wert, 0.8) : k.wert
            if wert < Self.tipp { continue }
            let kosten = engine.buch.kosten(k.unit)
            let spaeter = kosten > frei && !(stern && kosten <= st.gold) || kosten > st.gold
            karten.append(VerlaufKarte(platz: k.platz, unit: k.unit, wert: wert, grund: stern ? "upgrade" : k.grund == "upgrade" ? "stark" : k.grund, spaeter: spaeter))
            if kosten <= frei { frei -= kosten }
        }
        karten.sort { (-$0.wert, $0.platz) < (-$1.wert, $1.platz) }
        return VerlaufRat(zug: zug, comp: aktuell, wechsel: dreht, von: dreht ? alt : nil, boden: u.boden, teil: teil, noch: noch,
                          ziellevel: zug == .level || zug == .levelRollen ? start.level + 1 : st.level, karten: karten, erledigt: erledigt,
                          marker: erledigt ? jetzt.marker : u.marker, faelle: u.faelle,
                          kompass: ko.prefix(3).map { EngineAnteil(comp: $0.name, wert: Engine.rund($0.wert, 3)) }, ziel: jetzt.ziel,
                          offen: r.stage == 2 || p[aktuell]! < 0.25, anteil: p[aktuell]!,
                          fahrplan: engine.fahrplan(aktuell, st.level + 1).flatMap { f in
                              f.ueblich > Engine.zeit(r) ? ZugDann(level: st.level + 1, bei: Runde(stage: (f.ueblich - 1) / 7, round: (f.ueblich - 1) % 7 + 1)) : nil
                          })
    }
}
