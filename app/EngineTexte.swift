import Foundation

struct EngineTexte {
    private struct Datei: Decodable {
        let marker: [String: ZweiText]
        let zuege: [String: ZweiText]
    }

    private let datei: Datei
    private let buch: EngineBuch

    init?(ordner: URL, buch: EngineBuch) {
        guard let d = (try? Data(contentsOf: ordner.appending(path: "engine_texte.json"))).flatMap({ try? JSONDecoder().decode(Datei.self, from: $0) }) else { return nil }
        datei = d
        self.buch = buch
    }

    private func name(_ s: String) -> String { buch.units[s]?.name ?? buch.plaene[s]?.comp.titel ?? s }

    private func setze(_ text: ZweiText?, _ sprache: Sprache, _ werte: [String: String]) -> String? {
        text.map { t in werte.reduce(t.fuer(sprache)) { $0.replacingOccurrences(of: "{\($1.key)}", with: $1.value) } }
    }

    func satz(_ m: EngineMarker, _ sprache: Sprache, comp: (String) -> String? = { _ in nil }) -> String? {
        let anteile: Set = ["chance", "jetzt", "danach"]
        return setze(datei.marker[m.id], sprache, Dictionary(uniqueKeysWithValues: m.werte.map { ($0.key, text($0.value, anteil: anteile.contains($0.key))) }))

        func text(_ wert: EngineWert, anteil: Bool) -> String {
            switch wert {
            case .zahl(let n): anteil && n < 1 ? L("unter 1", "under 1", sprache) : String(n)
            case .text(let s): comp(s) ?? name(s)
            case .liste(let l): l.map { comp($0) ?? name($0) }.joined(separator: ", ")
            }
        }
    }

    func zug(_ u: EngineUrteil, _ sprache: Sprache) -> String? { zug(u.zug, boden: u.boden, teil: u.teil, sprache) }

    func zug(_ zug: EngineZug, boden: Int, teil: Int, _ sprache: Sprache) -> String? {
        setze(datei.zuege[zug.rawValue], sprache, ["boden": String(boden), "zahl": String(teil)])
    }

    func wechsel(_ u: EngineUrteil, _ sprache: Sprache) -> String? {
        u.wechsel ? setze(datei.zuege["WECHSEL"], sprache, ["comp": name(u.plan)]) : nil
    }

    static func anteil(_ zug: EngineZug, _ f: EngineFaelle) -> (id: String, zahl: Int)? {
        switch zug {
        case .level, .xpTeil: ("BELEG_XP", f.xp)
        case .rollen, .levelRollen: ("BELEG_ROLL", f.roll)
        case .sparen: ("BELEG_SPAREN", f.sparen)
        }
    }

    func beleg(_ u: EngineUrteil, _ sprache: Sprache) -> String? { beleg(u.zug, u.faelle, sprache) }

    func beleg(_ zug: EngineZug, _ f: EngineFaelle, _ sprache: Sprache) -> String? {
        guard f.n > 0, let art = Self.anteil(zug, f) else { return nil }
        return setze(datei.zuege[art.id], sprache, ["n": String(f.n), "p": String(Int((Double(art.zahl) * 100 / Double(f.n)).rounded()))])
    }
}
