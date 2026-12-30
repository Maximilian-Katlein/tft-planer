import SwiftUI

enum AblaufArt: String {
    case kaufen = "KAUFEN", rollen = "ROLLEN", level = "LEVEL", sparen = "SPAREN", suchen = "SUCHEN", stellen = "STELLEN", verkaufen = "VERKAUFEN", scouten = "SCOUTEN", xp = "XP"

    var symbol: String {
        switch self {
        case .kaufen: "cart.fill"
        case .rollen: "arrow.triangle.2.circlepath"
        case .level: "arrow.up"
        case .sparen: "banknote.fill"
        case .suchen: "magnifyingglass"
        case .stellen: "square.grid.2x2.fill"
        case .verkaufen: "minus.circle.fill"
        case .scouten: "eye.fill"
        case .xp: "arrow.up.circle.fill"
        }
    }

    var mitUnit: Bool { [.kaufen, .suchen, .stellen, .verkaufen].contains(self) }
}

struct AblaufSchritt: Hashable {
    let art: AblaufArt
    var unit: UnitInfo? = nil
    var zahl: Int? = nil
    var runde: String? = nil

    init?(_ text: String, engine: Bool = false) {
        var teile = text.split(whereSeparator: \.isWhitespace).map(String.init)
        guard let wort = teile.first, let art = AblaufArt(rawValue: wort.uppercased()), engine || art != .xp else { return nil }
        self.art = art
        teile.removeFirst()
        if let l = teile.last, l.hasPrefix("@") {
            guard let m = l.dropFirst().wholeMatch(of: /[1-7]-[1-7]/) else { return nil }
            runde = String(m.output)
            teile.removeLast()
        }
        if art.mitUnit {
            if let l = teile.last, let n = Int(l) {
                guard (2...3).contains(n) else { return nil }
                zahl = n
                teile.removeLast()
            }
            guard let u = Daten.unitOderStart(teile.joined(separator: " ")) else { return nil }
            unit = u
        } else if art == .scouten {
            guard teile.isEmpty else { return nil }
        } else {
            guard teile.count == 1, let n = Int(teile[0]), (art == .level ? 2...10 : art == .xp ? 1...20 : 0...100).contains(n) else { return nil }
            zahl = n
        }
    }

    func text(_ s: Sprache) -> String {
        let n = zahl ?? 0, name = unit?.name ?? "", sterne = zahl.map { " " + String(repeating: "★", count: $0) } ?? ""
        let t = switch art {
        case .kaufen: L("\(name)\(sterne) kaufen", "Buy \(name)\(sterne)", s)
        case .rollen: L("Rollen bis \(n)", "Roll to \(n)", s)
        case .level: "Level \(n)"
        case .sparen: L("Sparen bis \(n)", "Save to \(n)", s)
        case .suchen: L("\(name)\(sterne) suchen", "Find \(name)\(sterne)", s)
        case .stellen: L("\(name) aufstellen", "Field \(name)", s)
        case .verkaufen: L("\(name) verkaufen", "Sell \(name)", s)
        case .scouten: L("Gegner ansehen", "Scout", s)
        case .xp: L("\(n)-mal XP", "XP \(n) times", s)
        }
        return runde.map { L("\(t) auf \($0)", "\(t) on \($0)", s) } ?? t
    }
}

struct ItemZeichen: Hashable {
    let item: String
    var unit: UnitInfo? = nil
    var teile: [String] = []
    var halten = false
}

enum Bildsprache {
    static func lies(_ roh: [String], engine: Bool = false) -> [AblaufSchritt] { Array(roh.compactMap { AblaufSchritt($0, engine: engine) }.prefix(engine ? 5 : 4)) }

    static func notiz(_ rat: LiveRat) -> String {
        let s = lies(rat.ablauf, engine: rat.rechnung != nil).map { $0.text(.de) }.joined(separator: ", dann ")
        return s.isEmpty ? rat.empfehlung : "\(s). \(rat.empfehlung)"
    }

    static func offen(_ rat: LiveRat, level: Int?) -> [AblaufSchritt] {
        var s = lies(rat.ablauf, engine: rat.rechnung != nil).filter { !($0.art == .level && $0.zahl! <= (level ?? rat.level ?? 0)) }
        let gekauft = Set(rat.kaufUnits.map(\.bild))
        while let e = s.first, e.runde == nil {
            let imTitel = e.zahl.map { n in (rat.rechnung?.titel ?? rat.schritt)?.split { !$0.isNumber }.contains { Int($0) == n } == true } ?? false
            let doppelt = switch e.art {
            case .kaufen: gekauft.contains(e.unit!.bild)
            case .rollen: rat.aktion == .rollen && imTitel
            case .level, .xp: rat.aktion == .leveln && imTitel
            case .sparen: rat.aktion == .halten && imTitel
            default: false
            }
            guard doppelt else { break }
            s.removeFirst()
        }
        return s
    }

    private static let halten: Set<String> = ["halte", "halten", "behalte", "behalten", "aufheben", "hold", "keep", "save"]
    private static let fuellwoerter: Set<String> = halten.union(["2x", "baue", "bauen", "bau", "auf", "an", "aus", "für", "und", "mit", "als", "item", "erstes", "zweites", "drittes", "jetzt", "dann", "danach", "sofort", "gib", "lege", "der", "die", "das", "den", "dem",
        "build", "on", "onto", "from", "for", "and", "with", "to", "give", "put", "now", "then", "the", "a", "as", "first", "second", "third", "slam", "using"])

    static func items(_ text: String?) -> [ItemZeichen]? {
        guard let text, !text.isEmpty else { return nil }
        let sachen = ItemSperre.orte(text, ItemBuch.alle.map { (name: $0.name, was: $0.bild) })
        let klar = sachen.filter { a in !sachen.contains { $0.ort != a.ort && $0.ort.lowerBound <= a.ort.lowerBound && $0.ort.upperBound >= a.ort.upperBound } }
        let units = ItemSperre.orte(text, StrategieBasis.basis.units.map { (name: $0.value.name, was: $0.key) })
        let namen = klar.map(\.ort) + units.map(\.ort)
        var saetze: [Range<String.Index>] = [], ab = text.startIndex
        for i in text.indices where ".;!,".contains(text[i]) && !namen.contains(where: { $0.contains(i) }) {
            saetze.append(ab..<i)
            ab = text.index(after: i)
        }
        saetze.append(ab..<text.endIndex)
        var aus: [ItemZeichen] = []
        for satz in saetze where text[satz].contains(where: { !$0.isWhitespace }) {
            var rest = "", i = satz.lowerBound
            while i < satz.upperBound {
                if let n = namen.first(where: { $0.contains(i) }) { rest += " "; i = n.upperBound } else { rest.append(text[i]); i = text.index(after: i) }
            }
            let woerter = rest.lowercased().split { !$0.isLetter && !$0.isNumber }.map(String.init)
            guard woerter.allSatisfy(fuellwoerter.contains) else { return nil }
            let hier = klar.filter { satz.contains($0.ort.lowerBound) }.sorted { $0.ort.lowerBound < $1.ort.lowerBound }
            let wer = units.filter { satz.contains($0.ort.lowerBound) }.sorted { $0.ort.lowerBound < $1.ort.lowerBound }
            let fertig = hier.filter { ItemBuch.nach[$0.was]?.art == .fertig }, teile = hier.filter { ItemBuch.nach[$0.was]?.art == .komponente }.flatMap { t in
                Array(repeating: t.was, count: text[satz.lowerBound..<t.ort.lowerBound].lowercased().hasSuffix("2x ") ? 2 : 1)
            }
            guard fertig.count + Set(teile).count == hier.count, fertig.count <= 1, wer.count <= 1, !hier.isEmpty else { return nil }
            let unit = wer.first.flatMap { Daten.unitOderStart($0.was) }, haelt = woerter.contains(where: halten.contains)
            if let f = fertig.first {
                let rezept = ItemBuch.rezept(f.was) ?? []
                guard unit != nil, rezept.enthaelt(teile) else { return nil }
                aus.append(ItemZeichen(item: f.was, unit: unit, teile: haelt ? teile : rezept, halten: haelt))
            } else {
                guard haelt else { return nil }
                aus += teile.map { ItemZeichen(item: $0, unit: unit, halten: true) }
            }
        }
        return aus.isEmpty ? nil : aus
    }
}

struct AblaufZeile: View {
    let schritte: [AblaufSchritt]
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    private func farbe(_ a: AblaufArt) -> Color {
        switch a {
        case .kaufen, .stellen: stil.gruen
        case .rollen: LiveAktion.rollen.farbe
        case .level, .xp: LiveAktion.leveln.farbe
        case .sparen: stil.grau
        case .suchen, .scouten: stil.violett
        case .verkaufen: stil.rot
        }
    }

    private func zeichen(_ s: AblaufSchritt) -> some View {
        HStack(spacing: 0) {
            HStack(spacing: 4 * f) {
                Image(systemName: s.art.symbol).font(.system(size: 14 * f, weight: .bold))
                if s.unit == nil, let z = s.zahl { Text("\(z)").font(.system(size: 18 * f, weight: .heavy).monospacedDigit()) }
            }
            .foregroundStyle(.white).padding(.horizontal, 8 * f).frame(height: 34 * f).background(farbe(s.art))
            if let u = s.unit { Image(nsImage: Daten.bild(u.bild)).resizable().frame(width: 34 * f, height: 34 * f) }
        }
        .clipShape(RoundedRectangle(cornerRadius: 7))
    }

    var body: some View {
        FlowLayout(spacing: 8 * f, lineSpacing: 7 * f) {
            ForEach(Array(schritte.enumerated()), id: \.offset) { i, s in
                HStack(alignment: .top, spacing: 8 * f) {
                    if i > 0, s.art != schritte[i - 1].art || s.runde != schritte[i - 1].runde { Image(systemName: "arrow.right").font(.system(size: 14 * f, weight: .bold)).foregroundStyle(stil.zweit).frame(height: 34 * f).modifier(Lesbar(stil: stil)) }
                    VStack(alignment: .leading, spacing: 3 * f) {
                        zeichen(s)
                        Text(s.text(sprache)).font(.system(size: 12.5 * f, weight: .semibold)).foregroundStyle(stil.text).fixedSize().modifier(Lesbar(stil: stil))
                    }
                }
            }
        }
    }
}

struct ItemBilder: View {
    let zeichen: [ItemZeichen]
    let sprache: Sprache
    let f: CGFloat
    @Environment(\.overlayStil) private var stil

    private func bild(_ n: String, _ g: CGFloat) -> some View {
        Image(nsImage: Daten.bild(n)).resizable().frame(width: g * f, height: g * f).clipShape(RoundedRectangle(cornerRadius: 5)).accessibilityLabel(ItemBuch.name(n))
    }

    private func wort(_ t: String) -> some View { Text(t).font(.system(size: 14 * f, weight: .bold)).foregroundStyle(stil.text).modifier(Lesbar(stil: stil)) }
    private var pfeil: some View { Image(systemName: "arrow.right").font(.system(size: 12 * f, weight: .bold)).foregroundStyle(stil.zweit).modifier(Lesbar(stil: stil)) }

    var body: some View {
        let bauen = zeichen.filter { !$0.halten }, halten = zeichen.filter(\.halten)
        FlowLayout(spacing: 22 * f, lineSpacing: 8 * f) {
            if !bauen.isEmpty { Punkt(symbol: "hammer.fill", titel: L("Bauen", "Build", sprache), farbe: stil.blau, f: f) { reihe(bauen) } }
            if !halten.isEmpty { Punkt(symbol: "hand.raised.fill", titel: L("Aufheben", "Keep", sprache), farbe: stil.grau, f: f) { reihe(halten) } }
        }
    }

    private func reihe(_ z: [ItemZeichen]) -> some View {
        FlowLayout(spacing: 18 * f, lineSpacing: 6 * f) {
            ForEach(Array(z.enumerated()), id: \.offset) { _, e in
                HStack(spacing: 5 * f) {
                    ForEach(Array(e.teile.enumerated()), id: \.offset) { i, t in
                        if i > 0 { wort("+") }
                        bild(t, 26)
                    }
                    if !e.teile.isEmpty { pfeil }
                    bild(e.item, 34)
                    if let u = e.unit { pfeil; UnitBild(unit: u, groesse: 34 * f) }
                }
            }
        }
    }
}
