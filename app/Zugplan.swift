import Foundation

struct BankFigur: Hashable {
    var unit: String?
    var sterne: Int
    var items: [String] = []
    var platz: Int
    var sicher: Double
    var moeglich: [UnitWert] = []
}

struct EigenerStand: Hashable {
    var runde: Runde
    var brett: [LeserFigur]
    var bank: [BankFigur]
    var frei: Bool? = nil
}

struct ZugKauf: Hashable {
    var unit: UnitInfo
    var plaetze: [Int]
    var sterne: Int
    var aufsFeld: Bool
}

struct Hexfeld: Hashable {
    var row: Int
    var col: Int
}

struct ZugDann: Hashable {
    var level: Int
    var bei: Runde
}

struct ZugWarten: Hashable {
    var titel: String
    var text: String
}

struct ZugStellen: Hashable {
    var unit: UnitInfo
    var row: Int
    var col: Int
    var vonBank: Int?
    var ausShop: Bool
    var statt: UnitInfo?
    var vonFeld: Hexfeld? = nil
}

struct ZugVerkauf: Hashable {
    var unit: UnitInfo
    var platz: Int?
    var gold = 0
}

struct ZugBau: Hashable {
    var item: ItemInfo
    var teile: [String]
    var traeger: UnitInfo
    var row: Int?
    var col: Int?
}

struct ZugHalten: Hashable {
    var item: ItemInfo
    var habe: String
    var fehlt: String
    var traeger: UnitInfo
}

enum GoldArt: String { case sparen = "Sparen", xp = "Xp", level = "Level", rollen = "Rollen", levelRollen = "LevelRollen" }

struct ZugGold: Hashable {
    var art: GoldArt
    var zahl: Int
    var level: Int? = nil
    var bis: UnitInfo? = nil
    var bisSterne = 0
    var dann: ZugDann? = nil
}

enum WegStand: String { case fertig = "Fertig", jetzt = "Jetzt", kommt = "Kommt" }

struct WegUnit: Hashable {
    var unit: UnitInfo
    var sterne: Int
    var da: Bool
}

struct WegSchritt: Hashable {
    var runde: String
    var level: Int
    var art: GoldArt
    var units: [WegUnit]
    var stand: WegStand
}

struct GoldenerWeg: Hashable {
    var compIndex: Int
    var comp: String
    var carry: UnitInfo?
    var schritte: [WegSchritt]
    var da: Int
    var von: Int
    var offen: Bool
}

struct Zugplan: Hashable {
    var runde: Runde
    var kaeufe: [ZugKauf]
    var stellen: [ZugStellen]
    var verkaeufe: [ZugVerkauf]
    var bau: ZugBau?
    var gold: ZugGold
    var weg: GoldenerWeg
    var hinweis: String? = nil
    var warten: ZugWarten? = nil
    var nachVerkauf: Int? = nil
    var halten: ZugHalten? = nil
    var naechste: String? = nil
}
