import AppKit
import SwiftUI

struct GeseheneUnit: Hashable {
    let unit: String
    let gegner: Bool
    let sterne: Int
    let sicher: Int
    var kopien: Int { [1, 3, 9][min(max(sterne, 1), 3) - 1] }
}

struct Sichtung: Hashable {
    let gegner: String?
    let runde: Runde
    let units: [GeseheneUnit]
}

struct RivalenWarnung: Hashable {
    enum Rat: Hashable { case rollen, wechseln, halten }
    let rat: Rat
    let gegner: Int
    let units: [GeseheneUnit]
    let runde: Runde
    let eigene: Int
    let fremde: Int
    var ziel: Int

    private func liste(_ s: Sprache) -> String {
        units.map { u in "\(Daten.unit(fuer: u.unit)?.name ?? u.unit) \(String(repeating: "★", count: u.sterne))" }.joined(separator: ", ")
    }

    func titel(_ s: Sprache) -> String {
        gegner > 1 ? L("\(gegner) Gegner auf deiner Reroll-Comp", "\(gegner) rivals on your reroll comp", s) : L("Ein Gegner spielt deine Reroll-Comp", "A rival is on your reroll comp", s)
    }

    func kurz(_ s: Sprache) -> String {
        titel(s) + {
            switch rat {
            case .rollen: L(": jetzt rollen", ": roll now", s)
            case .wechseln: L(": wechseln", ": switch", s)
            case .halten: L(": Kopien halten", ": hold your copies", s)
            }
        }()
    }

    func text(_ comps: [Comp], _ s: Sprache) -> String {
        let gesehen = L("Gesehen auf \(runde.text): \(liste(s)).", "Seen on \(runde.text): \(liste(s)).", s)
        let name = comps.indices.contains(ziel) ? comps[ziel].fuer(s).name : ""
        let was = switch rat {
        case .rollen: L("Du liegst vorn. Rolle jetzt, bevor die Kopien weg sind.", "You are ahead. Roll now, before the copies are gone.", s)
        case .wechseln: L("Wechsle jetzt auf \(name).", "Switch to \(name) now.", s)
        case .halten: L("Halte alle Kopien. Zum Wechseln fehlt Gold oder Zeit.", "Hold every copy. You lack the gold or time to switch.", s)
        }
        return gesehen + " " + was
    }

    func engineText(comp: String, carry: String, alternative: String?, rollt: Bool, _ s: Sprache) -> String {
        var text = gegner > 1
            ? L("\(gegner) Gegner spielen \(comp).", "\(gegner) rivals are playing \(comp).", s)
            : L("Ein Gegner spielt \(comp).", "A rival is playing \(comp).", s)
        text += " " + L("Deine Chance auf \(carry) sinkt.", "Your chance of hitting \(carry) drops.", s)
        if rat == .wechseln, let alternative { text += " Alternative: \(alternative)." }
        if rat == .rollen && rollt { text += " " + L("Rolle jetzt.", "Roll now.", s) }
        return text
    }

    func zeile(_ comp: Comp, _ comps: [Comp]) -> String {
        "RIVALEN: \(gegner == 1 ? "Ein Gegner spielt" : "\(gegner) Gegner spielen") auch \(comp.name). \(text(comps, .de)) Kopien der Kernunits, die auf den Boards zu sehen waren: du \(eigene), stärkster Gegner \(fremde). Entscheide in dieser Runde zwischen PIVOT und sofortigem ROLLEN, zähle dafür auch deine Bank, und nenne den Rivalen in der empfehlung."
    }
}

enum Rivalen {
    static let ab = Runde(stage: 2, round: 5), bis = Runde(stage: 5, round: 1)

    static func istReroll(_ c: Comp) -> Bool { SpielLage.stilSchluessel(c.stil).hasPrefix("reroll") }

    static func kern(_ c: Comp) -> [UnitInfo] {
        let drei = (c.aufstellung ?? []).filter { $0.sterne == 3 }.map { UnitInfo(name: $0.name, bild: $0.bild, kosten: $0.kosten) }
        let traeger = c.items.map(\.unit)
        guard !drei.isEmpty else { return traeger }
        return traeger.filter { t in drei.contains { $0.bild == t.bild } } + drei.filter { d in !traeger.contains { $0.bild == d.bild } }
    }

    static func faellig(_ r: Runde?, _ c: Comp) -> Bool {
        guard let r, istReroll(c) else { return false }
        return r >= ab && r <= bis && r.round != 4 && r.round != 7
    }

    static let auftrag = """
    Du bekommst das vergrößerte Spielbrett aus Teamfight Tactics. Lebensbalken des Gegners sind rot, die des Spielers grün. Darunter stehen Portraits mit Namen: die gesuchten Units.
    Geh jede Figur mit Lebensbalken einzeln durch und vergleiche Haarfarbe, Bart, Haut, Körperbau, Kleidung und Waffe mit den Portraits und mit dem, was du über diese Champions weißt. Die Figuren tragen ihren Skin aus dem Portrait. Viele Figuren gehören zu keinem Portrait, die lässt du weg.
    Das Zeichen links am Lebensbalken zeigt die Sterne: ein kleiner bronzener Pfeil ist 1, eine silberne Raute 2, ein großer goldener Pfeil 3.
    Antworte ausschließlich mit JSON: {"gegner": "Name über der großen Figur am oberen oder rechten Rand" oder null, "units": [{"unit": "Name", "seite": "gegner" | "spieler", "sterne": 1, "sicher": 0 bis 100}]}
    Der Name links unten gehört dem Spieler selbst und ist nie der Gegner.
    Jede gefundene Figur ist ein eigener Eintrag. "sicher" ist 85 oder mehr, wenn mindestens zwei auffällige Merkmale passen, sonst unter 60.
    """

    static func brett(_ bild: CGImage) -> CGImage? {
        let b = Double(bild.width), h = Double(bild.height), ziel = 1900
        guard let teil = bild.cropping(to: CGRect(x: b * 0.2, y: h * 0.17, width: b * 0.62, height: h * 0.6)) else { return nil }
        let hoehe = ziel * teil.height / max(1, teil.width)
        guard let c = CGContext(data: nil, width: ziel, height: hoehe, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { return nil }
        c.interpolationQuality = .high
        c.draw(teil, in: CGRect(x: 0, y: 0, width: ziel, height: hoehe))
        return c.makeImage()
    }

    static func bogen(_ bild: CGImage, _ c: Comp) -> CGImage? { brett(bild).flatMap { Bank.bogen($0, behalten: kern(c).map(\.bild)) } }

    static func lies(_ antwort: String, runde: Runde, comp: Comp) -> Sichtung? {
        guard let d = LiveRat.extrahiereJsonObjekt(aus: antwort), let o = try? JSONSerialization.jsonObject(with: Data(d.utf8)) as? [String: Any], let roh = o["units"] as? [Any] else { return nil }
        let gesucht = Set(kern(comp).map(\.bild))
        let units = roh.compactMap { e -> GeseheneUnit? in
            guard let u = e as? [String: Any], let b = (u["unit"] as? String).flatMap({ Daten.unit(fuer: $0)?.bild }), gesucht.contains(b), let seite = u["seite"] as? String,
                  let sicher = LiveRat.ganzzahl(u["sicher"]), sicher >= 75 else { return nil }
            return GeseheneUnit(unit: b, gegner: seite.lowercased() == "gegner", sterne: min(3, max(1, LiveRat.ganzzahl(u["sterne"]) ?? 1)), sicher: sicher)
        }
        let name = (o["gegner"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
        return Sichtung(gegner: name.flatMap { $0.isEmpty || $0.lowercased() == "null" ? nil : $0.lowercased() }, runde: runde, units: units)
    }

    static func merke(_ s: Sichtung, in alle: [Sichtung]) -> [Sichtung] {
        alle.filter { $0.runde != s.runde && (s.gegner == nil || $0.gegner != s.gegner || !s.units.contains(where: \.gegner)) } + [s]
    }

    private static func abstand(_ a: Runde, _ b: Runde) -> Int { (b.stage - a.stage) * 7 + b.round - a.round }

    private static func rivale(_ s: Sichtung, _ kern: [UnitInfo]) -> Bool {
        let da = s.units.filter(\.gegner)
        return Set(da.map(\.unit)).count >= 2 && da.reduce(0) { $0 + $1.kopien } >= 4 || da.contains { $0.sterne >= 2 && $0.unit == kern.first?.bild }
    }

    static func warnung(_ alle: [Sichtung], comp: Comp, runde: Runde?, gold: Int?, gewechselt: Bool = false) -> RivalenWarnung? {
        guard let runde, istReroll(comp), runde <= bis else { return nil }
        let k = kern(comp), namen = Set(k.map(\.bild))
        let frisch = alle.filter { abstand($0.runde, runde) <= 7 }.map { s in Sichtung(gegner: s.gegner, runde: s.runde, units: s.units.filter { namen.contains($0.unit) }) }
        let rivalen = frisch.filter { rivale($0, k) }
        func kopien(_ s: Sichtung, gegner: Bool) -> Int { s.units.filter { $0.gegner == gegner }.reduce(0) { $0 + $1.kopien } }
        guard let staerkster = rivalen.max(by: { kopien($0, gegner: true) < kopien($1, gegner: true) }) else { return nil }
        let eigen = frisch.max { $0.runde < $1.runde }!
        if let c = k.first, eigen.units.contains(where: { !$0.gegner && $0.unit == c.bild && $0.sterne == 3 }) { return nil }
        let zahl = Set(rivalen.map { $0.gegner ?? "" }).count
        let meine = kopien(eigen, gegner: false), seine = kopien(staerkster, gegner: true)
        let kannWechseln = !gewechselt && runde <= Runde(stage: 4, round: 2) && (gold ?? 30) >= 30
        return RivalenWarnung(rat: zahl == 1 && meine >= seine ? .rollen : kannWechseln ? .wechseln : .halten, gegner: zahl, units: staerkster.units.filter(\.gegner), runde: staerkster.runde, eigene: meine, fremde: seine, ziel: comp.pivotZu)
    }
}

struct RivalenPunkt: View {
    let warnung: RivalenWarnung
    let sprache: Sprache
    let f: CGFloat
    var engine: String? = nil
    @Environment(\.overlayStil) private var stil

    var body: some View {
        Punkt(symbol: "exclamationmark.triangle.fill", titel: warnung.titel(sprache), farbe: stil.rot, f: f) {
            Text(engine ?? warnung.text(Daten.plan.comps, sprache) + (warnung.rat == .wechseln ? " ⌃⌥P" : ""))
                .font(.system(size: 14.5 * f, weight: .semibold)).fixedSize(horizontal: false, vertical: true).modifier(Lesbar(stil: stil))
        }
    }
}
