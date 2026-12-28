import Foundation

struct AkademieUnit: Hashable {
    let key: String
    let sterne: Int
    let items: [String]
    let platz: Int?
    var reihe: Int { (platz ?? 0) / 7 }
    var spalte: Int { (platz ?? 0) % 7 }
}

struct AkademieComp: Hashable {
    let slug, titel, stufe: String
    let platz: Int
    let stil: String
    let haupt: String?
    let final, frueh: [AkademieUnit]
    let karussell, spaet: [String]
    let tipps: String

    var traeger: [AkademieUnit] {
        Array(final.enumerated().filter { $0.element.items.count >= 2 }.sorted { a, b in
            func rang(_ x: (offset: Int, element: AkademieUnit)) -> [Int] { [x.element.key == haupt ? 0 : 1, -x.element.items.count, -x.element.reihe, x.offset] }
            return rang(a).lexicographicallyPrecedes(rang(b))
        }.map(\.element).prefix(3))
    }
}

struct Champion: Hashable {
    let name: String
    let kosten: Int
    let bildpfad: String
}

enum Akademie {
    static let seite = "https://tftacademy.com/tierlist/comps"
    static let standard = ["set-19-draven-kaisa", "set-19-ahri-yuumi"]

    static func schluessel(_ api: String) -> String {
        api.lowercased()
            .replacingOccurrences(of: #"^da_(19_)?"#, with: "", options: .regularExpression)
            .replacingOccurrences(of: #"19(_indie)?$"#, with: "", options: .regularExpression)
    }

    static func lies(_ html: String, champions: Set<String>) -> (patch: String, comps: [AkademieComp]) {
        let patch = html.firstMatch(of: /Patch (\d+\.\d+[a-z]?)/).map { String($0.1) } ?? ""
        guard let anfang = html.range(of: #"<script type="application/json"[^>]*data-url="/api/tierlist/comps[^"]*"[^>]*>"#, options: .regularExpression),
              let ende = html.range(of: "</script>", range: anfang.upperBound..<html.endIndex),
              let huelle = try? JSONSerialization.jsonObject(with: Data(html[anfang.upperBound..<ende.lowerBound].utf8)) as? [String: Any],
              let body = huelle["body"] as? String,
              let inhalt = try? JSONSerialization.jsonObject(with: Data(body.utf8)) as? [String: Any] else { return (patch, []) }
        var gesehen = Set<String>()
        let comps = liste(inhalt, "guides").compactMap { liesComp($0, champions) }
            .sorted { ("SAB".firstIndex(of: Character($0.stufe))!, $0.platz) < ("SAB".firstIndex(of: Character($1.stufe))!, $1.platz) }
            .filter { gesehen.insert($0.slug).inserted }
        return (patch, comps)
    }

    static func waehle(_ comps: [AkademieComp], fest: [String], anzahl: Int) -> [AkademieComp] {
        let pflicht = comps.filter { fest.contains($0.slug) }
        let wahl = Set((pflicht + comps.filter { !fest.contains($0.slug) }.prefix(max(0, anzahl - pflicht.count))).map(\.slug))
        return comps.filter { wahl.contains($0.slug) }
    }

    private static func liesComp(_ g: [String: Any], _ champions: Set<String>) -> AkademieComp? {
        let slug = text(g, "compSlug"), stufe = text(g, "tier")
        guard !slug.isEmpty, ["S", "A", "B"].contains(stufe), g["isPublic"] as? Bool == true else { return nil }
        func units(_ feld: String) -> [AkademieUnit] {
            var gesehen = Set<String>()
            return liste(g, feld).compactMap { u in
                let k = schluessel(text(u, "apiName"))
                guard champions.contains(k), gesehen.insert(k).inserted else { return nil }
                let platz = (u["boardIndex"] as? Int).flatMap { (0..<28).contains($0) ? $0 : nil }
                return AkademieUnit(key: k, sterne: min(max(u["stars"] as? Int ?? 2, 1), 3), items: (u["items"] as? [Any] ?? []).compactMap { ($0 as? String)?.lowercased() }, platz: platz)
            }
        }
        let final = units("finalComp").filter { $0.platz != nil }
        guard (6...10).contains(final.count), final.contains(where: { $0.items.count >= 2 }) else { return nil }
        var spaet: [String] = []
        for k in (units("levelUpUnits") + units("maxCap")).map(\.key) where !spaet.contains(k) { spaet.append(k) }
        let tipps = (liste(g, "tips").map { "\(text($0, "stage")): \(text($0, "tip"))" } + [text(g, "augmentsTip")]).joined(separator: " ")
        return AkademieComp(slug: slug, titel: text(g, "metaTitle").isEmpty ? text(g, "title") : text(g, "metaTitle"), stufe: stufe, platz: g["displayIndex"] as? Int ?? 9999, stil: text(g, "style"),
                            haupt: (g["mainChampion"] as? [String: Any]).map { schluessel(text($0, "apiName")) }, final: final, frueh: units("earlyComp"),
                            karussell: liste(g, "carousel").map { text($0, "apiName").lowercased() }, spaet: spaet, tipps: String(tipps.prefix(1500)))
    }

    private static func liste(_ e: [String: Any], _ feld: String) -> [[String: Any]] { (e[feld] as? [Any] ?? []).compactMap { $0 as? [String: Any] } }
    private static func text(_ e: [String: Any], _ feld: String) -> String { (e[feld] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines) }

    static func liesChampions(_ html: String, bildOrdner: String) -> [String: Champion] {
        var erg: [String: Champion] = [:]
        for m in html.matches(of: /\/art\/(da_[a-z0-9_]+?)-wide-popart\.webp(?s:.*?)grade cost-(\d)(?s:.*?)<h3[^>]*>(?s:(.*?))<\/h3>/) where erg[schluessel(String(m.1))] == nil {
            let name = String(m.3).replacing(/<[^>]+>/, with: " ").replacingOccurrences(of: "&#x27;", with: "'").replacingOccurrences(of: "&amp;", with: "&")
                .split(whereSeparator: \.isWhitespace).joined(separator: " ")
            erg[schluessel(String(m.1))] = Champion(name: name, kosten: Int(m.2) ?? 1, bildpfad: "\(bildOrdner)/\(m.1).webp")
        }
        return erg
    }

    static func mitFesten(_ neu: [Comp], fest: [String], quellen: [Plan]) -> [Comp] {
        let fehlend = fest.filter { f in !neu.contains { $0.quelle == f } }.compactMap { f -> (plan: Plan, comp: Comp)? in
            for p in quellen { if let c = p.comps.first(where: { $0.quelle == f }) { return (p, c) } }
            return nil
        }
        var alle = neu + fehlend.map(\.comp)
        if alle.count > 1 { for i in neu.indices where alle[i].pivotZu == i { alle[i].pivotZu = (i + 1) % alle.count } }
        for i in neu.count..<alle.count {
            let (plan, comp) = fehlend[i - neu.count]
            let ziel = plan.comps.indices.contains(comp.pivotZu) ? plan.comps[comp.pivotZu] : nil
            if let z = ziel, let nr = alle.firstIndex(where: { $0.name == z.name || ($0.quelle != nil && $0.quelle == z.quelle) }), nr != i {
                alle[i].pivotZu = nr
                continue
            }
            let nr = i == 0 ? alle.count - 1 : 0
            let de = alle[nr].name, en = alle[nr].fuer(.en).name
            alle[i].pivotZu = nr
            alle[i].pivot = "Ist die Comp umkämpft, wechsle auf \(de)."
            alle[i].pivotKurz = "Umkämpft: \(de)"
            let t = comp.en
            alle[i].en = CompText(name: t?.name, stil: t?.stil, start: t?.start, pivot: "If the comp is contested, switch to \(en).", pivotKurz: "Contested: \(en)")
        }
        return alle
    }
}
