import Foundation

struct Paarung: Hashable {
    let runde: Runde
    let name: String
    let eigen: [StellungUnit]
    let gegner: [StellungUnit]
}

struct Lobbyspieler: Hashable {
    var name: String
    var gesehen = 1
    var hp: [Int: [Int: Int]] = [:]
    var level: [Int: [Int: Int]] = [:]
}

struct Lobbybuch: Hashable {
    static let gegnerzahl = 7, aehnlichAb = 0.7, groessterAbfall = 20

    private(set) var spieler: [Int: Lobbyspieler] = [:]
    private(set) var markiert: Set<Int> = []
    private(set) var zeichen: [Int: [Bool: Int]] = [:]

    static func modus(_ zahlen: [Int: Int]) -> Int? {
        zahlen.max { $0.value != $1.value ? $0.value < $1.value : $0.key > $1.key }?.key
    }

    func hp(_ i: Int) -> [Int: Int] { spieler[i]?.hp.compactMapValues(Self.modus) ?? [:] }

    func level(_ i: Int) -> [Int: Int] { spieler[i]?.level.compactMapValues(Self.modus) ?? [:] }

    private func letzteHp(_ i: Int) -> Int {
        let h = hp(i)
        return h.keys.max().flatMap { h[$0] } ?? 100
    }

    func finde(_ name: String) -> Int? {
        let namen = spieler.filter { $0.key > 0 }
        guard let treffer = Namensabgleich.bester(name, namen.map(\.value.name), Self.aehnlichAb) else { return nil }
        return namen.filter { $0.value.name == treffer }.map(\.key).min()
    }

    mutating func rundeBeginnt() { markiert = [] }

    mutating func zeichen(_ sieg: Bool, _ runde: Int) { zeichen[runde, default: [:]][sieg, default: 0] += 1 }

    private static func lesbar(_ name: String) -> Bool {
        let k = Namensabgleich.kurz(name)
        return k.count >= 2 && k.contains(where: \.isLetter)
    }

    func berichtigt(_ liste: [ListenZeile]) -> [ListenZeile] {
        guard let i = liste.firstIndex(where: \.eigen), liste[i].hp == 10 else { return liste }
        let andere = liste.filter { !$0.eigen }.compactMap(\.hp)
        guard !liste[..<i].contains(where: { ($0.hp ?? 100) < 100 }), andere.contains(where: { $0 > 10 }),
              letzteHp(0) == 100 || !andere.contains(where: { $0 <= 0 }) else { return liste }
        var neu = liste
        neu[i].hp = 100
        return neu
    }

    mutating func lies(_ gelesen: [ListenZeile], _ runde: Int) {
        let liste = berichtigt(gelesen)
        var wer: [Int: Int] = [:]
        if let i = liste.firstIndex(where: \.eigen) {
            wer[i] = 0
            if spieler[0] == nil {
                spieler[0] = Lobbyspieler(name: liste[i].name)
            } else if Self.lesbar(liste[i].name) && !Self.lesbar(spieler[0]!.name) {
                spieler[0]!.name = liste[i].name
            }
        }
        var paare: [(zeile: Int, spieler: Int, wert: Double)] = []
        for (i, z) in liste.enumerated() where !z.eigen && Self.lesbar(z.name) {
            for (n, s) in spieler where n > 0 {
                let w = Namensabgleich.aehnlich(z.name, s.name)
                if w >= Self.aehnlichAb { paare.append((i, n, w)) }
            }
        }
        for p in paare.sorted(by: { $0.wert != $1.wert ? $0.wert > $1.wert : ($0.zeile, $0.spieler) < ($1.zeile, $1.spieler) })
        where wer[p.zeile] == nil && !wer.values.contains(p.spieler) {
            wer[p.zeile] = p.spieler
            spieler[p.spieler]!.gesehen += 1
        }
        for (i, z) in liste.enumerated() where !z.eigen && wer[i] == nil && Self.lesbar(z.name) {
            if let frei = (1...Self.gegnerzahl).first(where: { spieler[$0] == nil }) {
                spieler[frei] = Lobbyspieler(name: z.name)
                wer[i] = frei
            } else if let einmal = (1...Self.gegnerzahl).first(where: { spieler[$0]!.gesehen <= 1 && !wer.values.contains($0) }) {
                spieler[einmal]!.name = z.name
                wer[i] = einmal
            }
        }
        for _ in 0..<2 {
            for stufe in [0...0, 0...Self.groessterAbfall] {
                let offen = liste.indices.filter { wer[$0] == nil }
                let fehlt = spieler.keys.filter { !wer.values.contains($0) }.sorted()
                if offen.count == 1 && fehlt.count == 1 {
                    wer[offen[0]] = fehlt[0]
                    continue
                }
                let kandidaten = Dictionary(uniqueKeysWithValues: offen.map { i in
                    (i, liste[i].hp.map { h in fehlt.filter { stufe.contains(letzteHp($0) - h) } } ?? [])
                })
                for i in offen where kandidaten[i]!.count == 1 {
                    let k = kandidaten[i]![0]
                    if !offen.contains(where: { $0 != i && kandidaten[$0]!.contains(k) }) { wer[i] = k }
                }
            }
        }
        for (i, n) in wer {
            if let h = liste[i].hp { spieler[n]!.hp[runde, default: [:]][max(0, h), default: 0] += 1 }
            if let l = liste[i].level, (1...10).contains(l) { spieler[n]!.level[runde, default: [:]][l, default: 0] += 1 }
        }
        markiert = Set(liste.indices.filter { liste[$0].marke }.compactMap { wer[$0] }.filter { $0 > 0 })
    }

    func gewonnen(_ runde: Int) -> Bool? {
        guard Rundenfolge.kampf(runde) else { return nil }
        let h = hp(0)
        if let a = h[runde], let naechste = h.keys.filter({ $0 > runde }).min(), !((runde + 1)..<naechste).contains(where: Rundenfolge.kampf) {
            return h[naechste]! >= a
        }
        let z = zeichen[runde] ?? [:]
        let g = z[true] ?? 0, r = z[false] ?? 0
        return g > r ? true : r > g ? false : nil
    }
}

final class PrognoseStand {
    private(set) var buch = Lobbybuch()
    private(set) var runde: Runde?
    private(set) var verlauf: [PrognosePunkt] = []
    private(set) var ergebnis: Prognose?
    private(set) var imKampf = false
    private(set) var planungVorbei = false
    private var geplant = false
    private(set) var paarung: Paarung?
    private var gegnername: String?
    private var rechnung: PrognoseRechnung?
    private var zuletzt: PrognoseEingabe?
    var lesungen = 0
    var naechsteLesung = Date.distantPast

    func neueRunde(_ r: Runde) {
        guard r != runde else { return }
        if let alt = runde, r < alt { vergiss() }
        runde = r
        imKampf = false
        planungVorbei = false
        geplant = false
        paarung = nil
        gegnername = nil
        lesungen = 0
        naechsteLesung = .distantPast
        buch.rundeBeginnt()
        ergebnis?.ohneKampf()
        ergebnis?.runde = r
    }

    func vergiss() {
        buch = Lobbybuch()
        runde = nil
        verlauf = []
        ergebnis = nil
        imKampf = false
        planungVorbei = false
        geplant = false
        paarung = nil
        gegnername = nil
        rechnung = nil
        zuletzt = nil
        lesungen = 0
        naechsteLesung = .distantPast
    }

    func lies(_ liste: [ListenZeile], _ r: Runde) {
        neueRunde(r)
        guard !liste.isEmpty, !planungVorbei else { return }
        geplant = true
        buch.lies(liste, Rundenfolge.index(r))
        pruefeErgebnisse()
    }

    func kampf(_ r: Runde, zeichen: Bool?) {
        neueRunde(r)
        imKampf = true
        if geplant { planungVorbei = true }
        guard let zeichen, StellungRegeln.kampfrunde(r) else { return }
        buch.zeichen(zeichen, Rundenfolge.index(r))
        pruefeErgebnisse()
    }

    func gegner(_ name: String) { gegnername = name }

    func merke(_ p: Paarung) {
        guard p.runde == runde else { return }
        paarung = p
    }

    private func pruefeErgebnisse() {
        for i in verlauf.indices {
            if let g = buch.gewonnen(verlauf[i].index) { verlauf[i].gewonnen = g }
        }
        ergebnis?.verlauf = verlauf
    }

    func eingabe() -> PrognoseEingabe? {
        guard let runde, buch.spieler[0] != nil else { return nil }
        var e = PrognoseEingabe(runde: runde, namen: (0..<8).map { buch.spieler[$0]?.name }, hp: (0..<8).map(buch.hp), level: (0..<8).map(buch.level), markiert: buch.markiert)
        guard imKampf else { return e }
        if let p = paarung, let j = buch.finde(p.name) {
            e.gegner = j
            if let a = Brettwert(p.eigen), let b = Brettwert(p.gegner) { (e.eigenes, e.fremdes) = (a, b) }
        } else if let name = gegnername, let j = buch.finde(name) {
            e.gegner = j
        } else if buch.markiert.count == 1 {
            e.gegner = buch.markiert.first
        }
        return e
    }

    func auftrag() -> (PrognoseEingabe, PrognoseRechnung?)? {
        guard let e = eingabe(), e != zuletzt else { return nil }
        zuletzt = e
        return (e, rechnung)
    }

    func uebernimm(_ r: PrognoseRechnung) {
        var p = r.prognose
        guard p.runde == runde else { return }
        rechnung = r
        let neu = PrognosePunkt(runde: p.runde.text, top4: p.top4, sieg: p.sieg, platz: p.platz, chance: p.kampf?.chance ?? p.chance)
        if neu.top4 != nil || neu.chance != nil {
            if let i = verlauf.firstIndex(where: { $0.runde == neu.runde }) {
                verlauf[i] = neu.ergaenzt(verlauf[i])
            } else {
                verlauf.append(neu)
            }
        }
        for i in verlauf.indices {
            if let g = buch.gewonnen(verlauf[i].index) { verlauf[i].gewonnen = g }
        }
        p.verlauf = verlauf
        ergebnis = p
    }
}
