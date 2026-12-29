import SwiftUI

struct Freischaltung: Codable, Hashable {
    let unit: String
    let level: Int
    let art: String
    let ziel: Int
    let units: [String]
    let de, en: String
    var bis: String? = nil

    func text(_ s: Sprache) -> String { L(de, en, s) }
}

struct FreischaltTipp: Hashable {
    let unit: UnitInfo
    let regel: Freischaltung
    let helfer: [UnitInfo]
    let da: Set<String>
    var traits: TraitPlan? = nil

    func text(_ s: Sprache) -> String {
        guard let t = traits else { return regel.text(s) }
        let raus = (t.weg?.raus ?? []).map(Daten.unitName)
        return regel.text(s) + (raus.isEmpty ? "" : L(". Nur für diesen Kampf raus: \(raus.joined(separator: ", "))", ". Bench for that fight only: \(raus.joined(separator: ", "))", s))
            + L(". Mit Emblem reicht oft eine Unit.", ". With an emblem, one unit is often enough.", s)
    }

    var zeile: String {
        guard let t = traits else { return "" }
        var z = " Gezählt werden nur Traits, die mehrere Champions haben. Das Endboard ohne \(unit.name) hat \(t.aktiv.count) davon aktiv: \(t.aktiv.joined(separator: ", "))."
        if !t.fast.isEmpty { z += " Eine Unit fehlt zu: \(t.fast.map { "\($0.trait) (\($0.units.map(Daten.unitName).joined(separator: ", ")))" }.joined(separator: "; "))." }
        if let w = t.weg {
            z += " Weg ohne Emblem für genau einen Kampf auf Level \(regel.level): \(w.rein.map(Daten.unitName).joined(separator: ", ")) rein\(w.raus.isEmpty ? "" : ", \(w.raus.map(Daten.unitName).joined(separator: ", ")) raus")."
        }
        return z + " Zähle zuerst die aktiven Traits links im Bild: Ein Emblem bringt oft einen davon. Fehlt nur noch einer, nimm die billigste Unit, die ihn aktiv macht, nicht die stärkere."
    }
}

enum Freischalt {
    private struct Datei: Codable { let patch: String, units: [Freischaltung] }

    private static let datei: Datei? = (try? Data(contentsOf: Daten.ordner.appending(path: "freischalt.json"))).flatMap { try? JSONDecoder().decode(Datei.self, from: $0) }
    private static let nach: [String: Freischaltung] = Dictionary((datei?.units ?? []).map { ($0.unit, $0) }) { a, _ in a }

    static func fuer(_ patch: String) -> [String: Freischaltung] {
        patch.split(separator: ".").first == datei?.patch.split(separator: ".").first ? nach : [:]
    }

    static var alle: [String: Freischaltung] { fuer(Daten.plan.patch) }

    static func offen(_ comp: Comp, phaseIndex: Int, level: Int?, runde: Runde?, da: Set<String>, gekauft: Set<String>) -> [FreischaltTipp] {
        let alle = alle
        guard !comp.phasen.isEmpty, !alle.isEmpty else { return [] }
        let jetzt = min(max(0, phaseIndex), comp.phasen.count - 1)
        var gesehen = Set<String>()
        return comp.phasen.enumerated().dropFirst(jetzt).prefix(3).flatMap { i, p in p.board.map { (i, $0) } }.compactMap { i, u in
            guard let r = alle[u.bild], !da.contains(u.bild), !gekauft.contains(u.bild), gesehen.insert(u.bild).inserted else { return nil }
            let traits = r.art == "traits"
            if traits, (level ?? 0) < r.level - 1 { return nil }
            if !traits, r.units.isEmpty, i > jetzt, r.bis == nil { return nil }
            if let runde, let bis = r.bis.flatMap(Runde.lesen), runde > bis { return nil }
            guard r.level == 0 || (level ?? 0) >= r.level - 1 || runde.map({ $0 >= Runde(stage: 3, round: 5) }) == true else { return nil }
            if traits {
                let plan = Traits.plan(comp, ohne: u.bild, ziel: r.ziel, plaetze: r.level, gesperrt: Set(alle.keys), gekauft: gekauft)
                return FreischaltTipp(unit: u, regel: r, helfer: (plan.weg?.rein ?? []).compactMap(Daten.unitOderStart), da: gekauft, traits: plan)
            }
            return FreischaltTipp(unit: u, regel: r, helfer: helfer(r, comp, jetzt, gekauft), da: gekauft)
        }
    }

    private static func helfer(_ r: Freischaltung, _ comp: Comp, _ jetzt: Int, _ gekauft: Set<String>) -> [UnitInfo] {
        let plan = comp.phasen.prefix(jetzt + 2).reversed().flatMap(\.board).map(\.bild)
        func rang(_ u: UnitInfo) -> (Int, Int, Int) { (gekauft.contains(u.bild) ? 0 : 1, plan.contains(u.bild) ? 0 : 1, u.kosten) }
        let units = r.units.compactMap { b in Daten.unitOderStart(b) }.filter { $0.kosten < 5 || gekauft.contains($0.bild) }
        let sortiert = units.enumerated().sorted { a, b in
            let x = rang(a.element), y = rang(b.element)
            return x == y ? a.offset < b.offset : x < y
        }.map(\.element)
        if r.art == "anzahl" { return Array(sortiert.prefix(r.ziel)) }
        var summe = 0, aus: [UnitInfo] = []
        for u in sortiert where summe < r.ziel + 2 && aus.count < 6 {
            aus.append(u)
            summe += u.kosten <= 2 ? 2 : 1
        }
        return aus
    }

    static func schutz(_ t: [FreischaltTipp]) -> Set<String> { Set(t.flatMap(\.helfer).map(\.bild)) }

    static func zeilen(_ tipps: [FreischaltTipp]) -> [String] {
        tipps.map { t in
            var z = "GESPERRT: \(t.unit.name) war noch nie im Shop und ist wahrscheinlich nicht freigeschaltet. Bedingung: \(t.regel.de)."
            if t.traits != nil { z += t.zeile } else if !t.helfer.isEmpty { z += " Dafür behalten und zusammen aufstellen: \(t.helfer.map(\.name).joined(separator: ", "))." }
            return z + " Das hat Vorrang vor dem Rollen nach \(t.unit.name). Steht \(t.unit.name) schon auf Board oder Bank, ist das erledigt."
        }
    }

    static func block(_ units: [String], patch: String) -> String {
        let regeln = fuer(patch)
        var gesehen = Set<String>()
        let zeilen = units.filter { regeln[$0] != nil && gesehen.insert($0).inserted }.map { u in
            let r = regeln[u]!
            return "- \(Daten.unitName(u)): \(r.de)" + (r.units.isEmpty ? "" : " (\(r.units.map(Daten.unitName).joined(separator: ", ")))")
        }
        return zeilen.isEmpty ? "" : "\n\nFREISCHALTUNG (diese Units sind anfangs gesperrt und kommen erst nach der Bedingung in den Shop):\n" + zeilen.joined(separator: "\n")
    }

    static func block(alleFuer patch: String) -> String { block(nach.keys.sorted(), patch: patch) }

    static func saeubere(_ rat: LiveRat, _ tipps: [FreischaltTipp]) -> LiveRat {
        let zu = Set(tipps.map(\.unit.bild))
        guard !zu.isEmpty else { return rat }
        var r = rat
        r.ablauf = rat.ablauf.filter { t in AblaufSchritt(t).map { !($0.art == .suchen && zu.contains($0.unit!.bild)) } ?? true }
        r.fehlt = rat.fehlt.filter { n in Daten.unit(fuer: n).map { !zu.contains($0.bild) } ?? true }
        return r
    }
}

struct FreischaltPunkt: View {
    let tipps: [FreischaltTipp]
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    var body: some View {
        Punkt(symbol: "lock.open.fill", titel: L("Freischalten", "Unlock", sprache), farbe: stil.orange, f: f) {
            VStack(alignment: .leading, spacing: 9 * f) {
                ForEach(tipps, id: \.self) { t in
                    VStack(alignment: .leading, spacing: 5 * f) {
                        FlowLayout(spacing: 7 * f, lineSpacing: 6 * f) {
                            ForEach(t.helfer, id: \.self) { u in
                                UnitBild(unit: u, groesse: 34 * f)
                                    .overlay(alignment: .bottomTrailing) {
                                        if t.da.contains(u.bild) { Image(systemName: "checkmark.circle.fill").font(.system(size: 16 * f, weight: .bold)).symbolRenderingMode(.palette).foregroundStyle(.white, stil.gruen).offset(x: 5 * f, y: 5 * f) }
                                    }
                                    .accessibilityLabel(u.name)
                            }
                            if !t.helfer.isEmpty { Image(systemName: "arrow.right").font(.system(size: 14 * f, weight: .bold)).foregroundStyle(stil.zweit).frame(height: 34 * f).modifier(Lesbar(stil: stil)) }
                            UnitMarke(unit: t.unit, f: f)
                        }
                        Text(t.text(sprache)).font(.system(size: 13.5 * f, weight: .semibold)).foregroundStyle(stil.text).fixedSize(horizontal: false, vertical: true).modifier(Lesbar(stil: stil))
                    }
                }
            }
        }
    }
}
