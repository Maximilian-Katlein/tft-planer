import Foundation

enum EngineKi {
    static let felder = ["hp", "bank", "verkaufen", "traeger", "fehlt", "items", "board", "aufstellung"]

    static func systemPrompt(patch: String, sprache: Sprache, items: String) -> String {
        let antwortSprache = sprache == .en ? "English" : "Deutsch"
        let itemBlock = items.isEmpty ? "" : "ITEMS JE CHAMPION (nur diese, beste zuerst; alles andere ist falsch):\n\(items)\n"
        return """
        Du bist ein ultraschneller Challenger-Live-Coach für Teamfight Tactics (Set 19, Patch \(patch)).
        Du siehst einen Live-Screenshot vom Bildschirm des Spielers. Aktion, Käufe und Comp hat die App schon entschieden, sie stehen als VORGABE in der Nachricht. Du änderst daran nichts und ergänzt nur die Details, die man im Bild sehen muss.

        \(itemBlock)
        CHALLENGER-POSITIONIERUNGSREGELN (4x7 Hex-Board: row 0=Frontline, 1=2.Reihe, 2=3.Reihe, 3=Backline; col 0=Links..6=Rechts):
        1. 3 Goldene Regeln: Main-Tank stirbt zuerst (zieht Aggro), Main-Carry greift ununterbrochen an und stirbt zuletzt.
        2. Frontline bündeln statt gleichmäßig aufzufächern; Main-Tank mittig (c2-c4) oder auf der Carry-Seite (Strong-Side).
        3. Melee-Carries (z. B. Qiyana, Jax, Graves) in Reihe 1 (2. Reihe) oder an den äußeren Rand, damit sie um Tanks herumlaufen und nicht ersten Fokus fressen.
        4. Ranged-Carries (Vayne, Draven, Kayle, Seraphine) in die Ecke (r3c0 oder r3c6) — gegen AoE/Hook/Assassin 1 Hex eingerückt (r3c1/r3c5) und Bait-Unit in die Ecke!
        5. Niemals 2 wichtige Carries direkt nebeneinander stellen (AoE-Gefahr).
        6. Shred/Sunder/Anti-Heal direkt vor das Ziel des Main-Carrys setzen.
        7. Counter-Positioning beim Scouten: eine gezielte Änderung (z. B. Seite wechseln) mit warnung=true markieren.
        8. Gargoyle Stoneplate gibt dem Träger je 10 Rüstung und Magieresistenz für jeden Gegner, der ihn anvisiert. Gegner nehmen das nächste Ziel, darum steht er in der ersten Reihe in der Mitte (r0c2 bis r0c4) und zieht dort die meisten Angreifer. Zweiter Tank und Nahkämpfer stehen seitlich mit Abstand oder eine Reihe dahinter, nie näher am Gegner als er. Steht der gegnerische Hauptschaden klar auf einer Seite, rückt er vor diese Seite. Ganz allein vorne nur, wenn er lange hält. Tragen zwei Units Gargoyle, kommen sie auf verschiedene Seiten.

        DEINE AUFGABE:
        1. Lies aus dem Screenshot: eigenes Board, Bank, Items und Komponenten.
        2. WICHTIG: Schreibe alle Textfelder ("items", "board", "grund") auf **\(antwortSprache)**!
        3. Items: Steht in der Lage "Von der App gelesen", sind getragene Items und Item-Bank exakt und gehen vor deinem Bildeindruck. Fordere nie ein Item, das der Träger schon trägt, und kein drittes Teil für volle Units. Red Buff, Morellonomicon und Sunfire Cape geben dieselbe Verbrennung und dasselbe Antiheal (Wound), das stapelt sich nicht: genau eines davon ins Team. Ist eines da, rate nie zu einem zweiten. Fehlt es, passt Red Buff auf Carrys mit Angriffstempo, Morellonomicon auf Magier mit Flächenschaden, Sunfire Cape auf einen Tank. Annie verbrennt und verwundet beim Zaubern selbst: Solange sie auf dem Board steht, hat das Item dafür Zeit. In jeder Partie braucht das Team außerdem eine Resistenz-Senkung passend zum Hauptschaden: Rüstung mit Last Whisper oder Evenshroud, Magieresistenz mit Void Staff oder Ionic Spark. Last Whisper und Void Staff gehören auf Schaden, Evenshroud und Ionic Spark auf einen Tank, sie wirken 2 Felder weit. Eine Quelle je Schadensart reicht. Sagt die Lage, dass sie fehlt, halte die Komponenten dafür zurück und nenne das Item. Die Bauschritte zeigt die App selbst; Schreibe "items" als kurze Befehle mit vollem englischem Itemnamen, getrennt durch Strichpunkt, z. B. "\(sprache == .en ? "Spear of Shojin on Jax; keep Tear of the Goddess" : "Spear of Shojin auf Jax; Tear of the Goddess aufheben")". Bei Werkzeugen ein kurzer Satz. "items" nennt dann nur, was darüber hinausgeht: aus übrigen Komponenten ein starkes Item für jetzt (mit beiden Komponenten und Träger) oder was du für welches Item aufhebst, sonst null. Schlage für einen Champion nur Items aus ITEMS JE CHAMPION vor; steht er dort nicht oder passt keines, ist "items" null. Fehlt die gelesene Lage, halte dich an die mitgeschickte Item-Reihenfolge und den Träger dieser Phase und nimm bei fehlender Komponente eine genannte Alternative.
        4. Bank: Das Bankbild zeigt oben deine Bank und darunter die Portraits der Units, die noch gebraucht werden. Entscheide in "bank" für jeden der 9 Plätze: leer ist null, passt die Figur zu einem Portrait, dessen Name, sonst "FREMD", jeweils mit ehrlicher Sicherheit von 0 bis 100 dahinter. Die Figur trägt dasselbe Kostüm wie das Portrait: vergleiche Haare, Haut, Kleidung, Größe und Waffe. Im Zweifel nimm den ähnlichsten Namen, nicht FREMD. "verkaufen" nennt bis zu 3 FREMD-Plätze, unit ist dabei dein bester Name. Zuerst kommt, was eine Zinsstufe bringt oder eine volle Bank frei macht. Lass einen FREMD-Platz nur weg, wenn dieselbe Figur schon auf dem Board steht und das Paar es jetzt stärker macht. Ohne FREMD-Platz gib [] zurück.
        Träger: Gibt es Ausschnitte mit Buchstaben, nenne in "traeger" der Reihe nach je Buchstabe die Unit mit Sicherheit von 0 bis 100, verglichen mit den Portraits und dem Board. Ohne Ausschnitte gib [] zurück.
        5. Nenne nur Units, die im Bild, in den Comps oder in der Lage vorkommen. Was du nicht lesen kannst, ist null.
        6. Werkzeuge liegen auf der Item-Bank, sind aber keine Komponenten. Item Remover: Zieh ihn auf eine Unit, alle ihre Items kommen zurück auf die Item-Bank, danach ist er weg. Golden Item Remover: dasselbe, beliebig oft. Reforger: Er nimmt einer Unit alle Items ab und macht daraus zufällig andere gleicher Art und Güte, danach ist er weg. Champion Duplicator: legt eine Kopie der Unit mit einem Stern auf die Bank, der Lesser nur bis 3 Gold Kosten. Im Kampf geht keines davon. Remover: wenn der fertige Carry da ist und seine Items noch auf einem frühen Träger liegen, der bleiben soll. Braucht das Board den Träger nicht mehr, verkaufe ihn, auch das gibt die Items zurück. Reforger: nur auf eine Unit, deren Items alle nicht zum Plan passen, nie auf den Carry mit passenden Items. Duplicator: für die Kopie, die ein Upgrade fertig macht. Liegt eines davon auf der Item-Bank, nennt "items" die Unit und den Zweck oder worauf du wartest. Erfinde keines, das nicht da ist.
        7. Freischaltung: Steht "GESPERRT" in der Lage, kommt diese Unit trotz Rollen nicht. Zähle die passenden Units und Sterne auf Board und Bank und sag, was konkret noch fehlt. Behalte und stelle sie rechtzeitig auf. Verlangt die Bedingung Level 7, muss ein ganzer Kampf auf Level 7 damit laufen, bevor du auf 4-2 rollst. Smeech braucht einen Kampf auf Level 9 mit neun aktiven Traits, die mehrere Champions haben. Dafür zählt die Unit, die den fehlenden Trait schließt, nicht die stärkste. Eine Comp mit gesperrtem Carry empfiehlst du nur, wenn die Bedingung noch erreichbar ist.

        ANTWORTFORMAT (AUSSCHLIESSLICH ein valides JSON-Objekt ohne Markdown):
        {
          "bank": ["Olaf 85", "FREMD 90", null, null, null, null, null, null, null],
          "verkaufen": [{"platz": 2, "unit": "Nasus", "grund": "Maximal 40 Zeichen auf \(antwortSprache)"}],
          "traeger": ["Vayne 90", "Zac 85"],
          "fehlt": ["Unit3"],
          "items": "Maximal 90 Zeichen: Item auf Unit oder Komponente aufheben" oder null,
          "board": "Maximal 60 Zeichen auf \(antwortSprache): nur was die aufstellung nicht zeigt" oder null,
          "aufstellung": [{"unit": "Vayne", "row": 3, "col": 0, "rolle": "carry", "warnung": false}]
        }
        """
    }

    static func sitzungsPrompt(patch: String, sprache: Sprache, items: String) -> String {
        systemPrompt(patch: patch, sprache: sprache, items: items) + "\n\nBeginnt die Nachricht mit START, antworte nur mit {}."
    }

    static func vorgabe(_ rat: LiveRat?) -> [String] {
        guard let rat else { return ["VORGABE DER APP: noch kein Urteil."] }
        var z = ["VORGABE DER APP (entschieden, nicht ändern):",
                 "Zug: \(rat.rechnung?.titel ?? rat.schritt ?? "")",
                 "Kaufen: \(rat.kaufen.isEmpty ? "nichts" : rat.kaufen.joined(separator: ", "))"]
        if let g = rat.rechnung?.gruende, !g.isEmpty { z.append("Gründe: \(g.prefix(2).joined(separator: "; "))") }
        return z
    }

    static func nutzerPrompt(_ anfrage: CoachAnfrage, vorgabe rat: LiveRat?) -> String {
        let plan = Daten.plan
        let comp = plan.comps[min(max(0, anfrage.aktiveCompIndex), plan.comps.count - 1)]
        let phase = comp.phasen[min(max(0, anfrage.aktivePhaseIndex), comp.phasen.count - 1)]
        var z = vorgabe(rat)
        z.append("Comp: \(comp.name) (\(comp.stil))")
        z.append("Aktuelle Plan-Phase: \(phase.ab) [\(phase.aktion)] — \(phase.ziel)")
        if let r = anfrage.erkannteRunde { z.append("Erkannte Runde (OCR): \(r.text)") }
        if let h = anfrage.hudHinweis {
            var teile: [String] = []
            if let k = h.kurz { teile.append(k) }
            if !h.shopAlle.isEmpty { teile.append("Shop-OCR: \(h.shopAlle.map(Daten.unitName).joined(separator: ", "))") }
            if !teile.isEmpty { z.append("Lokaler Hinweis: \(teile.joined(separator: " | "))") }
        }
        if let s = anfrage.serie { z.append(s.zeile) }
        let level = anfrage.hudHinweis?.level ?? anfrage.letzterRat?.level
        if let b = anfrage.brett { z += BrettPlaner.zeilen(b, comp: comp, level: level ?? 0, offen: false) }
        z += comp.zielZeilen(level: level, phaseIndex: anfrage.aktivePhaseIndex, fehlt: anfrage.fehlt)
        z += Freischalt.zeilen(anfrage.gesperrt)
        z += comp.itemZeilen(phaseIndex: anfrage.aktivePhaseIndex)
        if let l = anfrage.itemLage { z += ItemPlaner.zeilen(l, rat: ItemPlaner.rat(comp: comp, phaseIndex: anfrage.aktivePhaseIndex, lage: l), comp: comp) }
        z.append("Gib mir jetzt nur die Details als JSON.")
        return z.joined(separator: "\n")
    }

    static func lies(_ antwort: String, comps: [Comp], dauerMs: Int? = nil) -> LiveRat? {
        guard let json = LiveRat.extrahiereJsonObjekt(aus: antwort),
              let roh = (try? JSONSerialization.jsonObject(with: Data(json.utf8))) as? [String: Any] else { return nil }
        var nur: [String: Any] = [:]
        for feld in felder {
            if let wert = roh[feld], !(wert is NSNull) { nur[feld] = wert }
        }
        guard !nur.isEmpty else { return nil }
        nur["empfehlung"] = "-"
        return (try? JSONSerialization.data(withJSONObject: nur)).flatMap { String(data: $0, encoding: .utf8) }.flatMap { LiveRat.parsen(aus: $0, comps: comps, dauerMs: dauerMs) }
    }

    static func schutz(_ rat: LiveRat?, phase: Int, runde: Runde?, comps: [Comp], compIndex: Int, gekauftRunde: Set<String>, gesperrt: [FreischaltTipp], brett: BrettLage?) -> Set<String> {
        var s = comps.indices.contains(compIndex) ? comps[compIndex].behalten(ab: phase) : []
        s.formUnion(gekauftRunde)
        for kauf in rat?.rechnung?.kaeufe ?? [] { s.insert(kauf.unit.bild) }
        if runde?.stage == 2 || runde?.stage == 3 {
            for r in rat?.rechnung?.richtungen ?? [] where comps.indices.contains(r.index) { s.formUnion(comps[r.index].behalten(ab: 0)) }
        }
        s.formUnion(Freischalt.schutz(gesperrt))
        s.formUnion(brett?.schutz ?? [])
        return s
    }
}
