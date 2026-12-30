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

    func satz(_ m: EngineMarker, _ sprache: Sprache) -> String? {
        setze(datei.marker[m.id], sprache, m.werte.mapValues {
            switch $0 {
            case .zahl(let n): String(n)
            case .text(let s): name(s)
            case .liste(let l): l.map(name).joined(separator: ", ")
            }
        })
    }

    func zug(_ u: EngineUrteil, _ sprache: Sprache) -> String? {
        setze(datei.zuege[u.zug.rawValue], sprache, ["boden": String(u.boden), "zahl": String(u.teil)])
    }

    func wechsel(_ u: EngineUrteil, _ sprache: Sprache) -> String? {
        u.wechsel ? setze(datei.zuege["WECHSEL"], sprache, ["comp": name(u.plan)]) : nil
    }

    func beleg(_ u: EngineUrteil, _ sprache: Sprache) -> String? {
        let f = u.faelle
        let art: (schluessel: String, zahl: Int) = switch u.zug {
        case .level, .xpTeil: ("BELEG_XP", f.xp)
        case .rollen, .levelRollen: ("BELEG_ROLL", f.roll)
        case .sparen: ("BELEG_SPAREN", f.sparen)
        }
        guard f.n > 0 else { return nil }
        return setze(datei.zuege[art.schluessel], sprache, ["n": String(f.n), "p": String(Int((Double(art.zahl) * 100 / Double(f.n)).rounded()))])
    }
}
