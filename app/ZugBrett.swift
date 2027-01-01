import SwiftUI

struct ZugBrett: View {
    private static let kartenlinks = 476.0, kartenschritt = 201.0, kartenoben = 922.0, kartenbreite = 206.0, kartenhoehe = 155.0, goldlinks = 1138.0, goldoben = 874.0, goldbreite = 150.0

    let plan: Zugplan
    let trapez: BoardTrapez
    let bankTrapez: BoardTrapez
    let inhalt: CGRect
    let size: CGSize
    let sprache: Sprache
    var kampf = false

    private var stellen: [ZugStellen] { kampf ? [] : plan.stellen }
    private var k: CGFloat { inhalt.height * size.height / 1080 }

    private func ort(_ x: Double, _ y: Double) -> CGPoint {
        CGPoint(x: (inhalt.minX + x / 1920 * inhalt.width) * size.width, y: (inhalt.minY + y / 1080 * inhalt.height) * size.height)
    }

    private func hexbreite(_ row: Int, _ col: Int) -> CGFloat {
        let p = trapez.hexPolygon(row: row, col: col, in: size, schrumpf: 1)
        return abs(p[1].x - p[5].x)
    }

    private func bank(_ u: Double, _ v: Double) -> CGPoint { bankTrapez.punkt(u: u, v: v, in: size) }

    private func schild(_ text: String, _ x: CGFloat, _ oben: CGFloat, _ grund: Color, _ farbe: Color, breit: Bool = false) -> some View {
        (breit ? ZugStil.gross(text, 19 * k, farbe) : ZugStil.wort(text, 19 * k, farbe))
            .lineLimit(1).fixedSize()
            .padding(.horizontal, 10 * k).padding(.top, 1 * k).padding(.bottom, 2 * k)
            .background(grund, in: RoundedRectangle(cornerRadius: 6 * k))
            .frame(width: size.width, alignment: .center)
            .offset(x: x - size.width / 2, y: oben)
    }

    private func breitschild(_ text: String, _ x: CGFloat, _ oben: CGFloat, _ breite: CGFloat) -> some View {
        let marke = ZugStil.gross(text, 19 * k, ZugFarben.tinte).lineLimit(1).fixedSize()
            .padding(.horizontal, 8 * k).padding(.top, 1 * k).padding(.bottom, 2 * k)
            .background(ZugFarben.pink, in: RoundedRectangle(cornerRadius: 6 * k))
        let masse = ZugStil.mass(marke)
        let faktor = breite / max(masse.width, 1)
        return marke.scaleEffect(faktor, anchor: .topLeading)
            .frame(width: breite, height: masse.height * faktor, alignment: .topLeading)
            .offset(x: x - breite / 2, y: oben)
    }

    private func bogen(_ von: CGPoint, _ nach: CGPoint, _ farbe: Color) -> some View {
        let dx = nach.x - von.x, dy = nach.y - von.y, l = hypot(dx, dy)
        var strich = Path(), kopf = Path()
        if l >= 40 * k {
            var qx = -dy / l, qy = dx / l
            if qy > 0 { (qx, qy) = (-qx, -qy) }
            let h = min(l * 0.18, 130 * k)
            let knick = CGPoint(x: von.x + dx * 0.5 + qx * h, y: von.y + dy * 0.5 + qy * h)
            let rl = max(hypot(nach.x - knick.x, nach.y - knick.y), 1e-6)
            let rx = (nach.x - knick.x) / rl, ry = (nach.y - knick.y) / rl
            strich.move(to: von)
            strich.addQuadCurve(to: nach, control: knick)
            kopf.move(to: CGPoint(x: nach.x - rx * 24 * k - ry * 16 * k, y: nach.y - ry * 24 * k + rx * 16 * k))
            kopf.addLine(to: nach)
            kopf.addLine(to: CGPoint(x: nach.x - rx * 24 * k + ry * 16 * k, y: nach.y - ry * 24 * k - rx * 16 * k))
        }
        return ZStack(alignment: .topLeading) {
            ForEach([true, false], id: \.self) { dunkel in
                let stil = StrokeStyle(lineWidth: (dunkel ? 9 : 5) * k, lineCap: .round, lineJoin: .round)
                Group {
                    strich.stroke(dunkel ? ZugFarben.rand : farbe, style: stil).opacity(dunkel ? 0.55 : 1)
                    kopf.stroke(dunkel ? ZugFarben.rand : farbe, style: stil).opacity(dunkel ? 0.55 : 1)
                }
            }
        }
        .frame(width: size.width, height: size.height, alignment: .topLeading)
    }

    private func vor(_ von: CGPoint, _ nach: CGPoint, _ abstand: CGFloat) -> CGPoint {
        let dx = von.x - nach.x, dy = von.y - nach.y, l = hypot(dx, dy)
        return l < 1 ? nach : CGPoint(x: nach.x + dx / l * abstand, y: nach.y + dy / l * abstand)
    }

    private func vieleck(_ punkte: [CGPoint]) -> Path {
        Path { p in
            p.addLines(punkte)
            p.closeSubpath()
        }
    }

    private var shopPlaetze: [Int] {
        var aus: [Int] = []
        for p in plan.kaeufe.flatMap(\.plaetze) where !aus.contains(p) { aus.append(p) }
        return aus
    }

    var body: some View {
        if k > 0 {
            ZStack(alignment: .topLeading) {
                verkaeufe
                felder
                wege
                zuege
                bauweg
                namen
                shop
                if plan.warten == nil { goldmarke }
            }
            .frame(width: size.width, height: size.height, alignment: .topLeading)
            .allowsHitTesting(false)
        }
    }

    private var verkaeufe: some View {
        ForEach(plan.verkaeufe.filter { $0.platz != nil }, id: \.self) { v in
            let platz = v.platz!
            let boden = bank(Bank.u(platz), 1.30)
            let w = abs(bank(Bank.u(platz) + 0.1159, 1.30).x - boden.x)
            let hoehe = w * 0.38
            let hoch = w * 1.55
            vieleck([CGPoint(x: w * 0.17, y: 0), CGPoint(x: w * 0.77, y: 0), CGPoint(x: w * 0.94, y: hoch), CGPoint(x: 0, y: hoch)])
                .fill(LinearGradient(colors: [ZugFarben.pink.opacity(0), ZugFarben.pink.opacity(140.0 / 255)], startPoint: .top, endPoint: .bottom))
                .frame(width: w * 0.94, height: hoch)
                .offset(x: boden.x - w * 0.47, y: boden.y - hoch)
            Ellipse().fill(ZugFarben.pink.opacity(0.35))
                .overlay(Ellipse().strokeBorder(ZugFarben.pink, lineWidth: 5 * k))
                .frame(width: w * 0.94, height: hoehe)
                .offset(x: boden.x - w * 0.47, y: boden.y - hoehe / 2)
            breitschild(ZugTexte.verkaufwort(sprache), boden.x, boden.y + hoehe / 2, w * 0.98)
        }
    }

    private var felder: some View {
        ForEach(stellen, id: \.self) { s in
            let form = vieleck(trapez.hexPolygon(row: s.row, col: s.col, in: size, schrumpf: 0.92))
            let mitte = trapez.hexMitte(row: s.row, col: s.col, in: size)
            let d = hexbreite(s.row, s.col) * 0.68
            form.fill(ZugFarben.gelb.opacity(0.22))
            form.stroke(ZugFarben.gelb, style: StrokeStyle(lineWidth: 5 * k, lineJoin: .round))
            Image(nsImage: Daten.bild(s.unit.bild)).resizable().aspectRatio(contentMode: .fill).frame(width: d, height: d).clipShape(Circle()).opacity(0.5)
                .offset(x: mitte.x - d / 2, y: mitte.y - d / 2)
            Circle().strokeBorder(ZugFarben.gelb, style: StrokeStyle(lineWidth: 3 * k, dash: [7.8 * k, 6 * k]))
                .frame(width: d, height: d)
                .offset(x: mitte.x - d / 2, y: mitte.y - d / 2)
        }
    }

    @ViewBuilder private var wege: some View {
        ForEach(stellen.filter { $0.vonBank != nil }, id: \.self) { s in
            let start = bank(Bank.u(s.vonBank!), 1.229)
            let mitte = trapez.hexMitte(row: s.row, col: s.col, in: size)
            bogen(start, vor(start, mitte, hexbreite(s.row, s.col) * 0.42), ZugFarben.gelb)
        }
    }

    @ViewBuilder private var zuege: some View {
        ForEach(stellen.filter { $0.vonFeld != nil }, id: \.self) { s in
            let von = s.vonFeld!
            let start = trapez.hexMitte(row: von.row, col: von.col, in: size)
            let mitte = trapez.hexMitte(row: s.row, col: s.col, in: size)
            vieleck(trapez.hexPolygon(row: von.row, col: von.col, in: size, schrumpf: 0.92))
                .stroke(ZugFarben.gelb, style: StrokeStyle(lineWidth: 3 * k, lineJoin: .round, dash: [9 * k, 6 * k]))
            bogen(start, vor(start, mitte, hexbreite(s.row, s.col) * 0.42), ZugFarben.gelb)
        }
    }

    @ViewBuilder private var bauweg: some View {
        if !kampf, let bau = plan.bau, let reihe = bau.row, let spalte = bau.col {
            let mitte = trapez.hexMitte(row: reihe, col: spalte, in: size)
            let g = 60 * k, seite: CGFloat = mitte.x > size.width / 2 ? 1 : -1
            let start = CGPoint(x: mitte.x + seite * 210 * k, y: mitte.y - 90 * k)
            bogen(start, vor(start, mitte, hexbreite(reihe, spalte) * 0.45), ZugFarben.aqua)
            Image(nsImage: Daten.bild(bau.item.bild)).resizable().aspectRatio(contentMode: .fill)
                .frame(width: g - 12 * k, height: g - 12 * k).clipShape(Circle())
                .frame(width: g, height: g).background(ZugFarben.aqua, in: Circle())
                .offset(x: start.x - g / 2, y: start.y - g / 2)
        }
    }

    private var namen: some View {
        ForEach(stellen, id: \.self) { s in
            let ecken = trapez.hexPolygon(row: s.row, col: s.col, in: size, schrumpf: 0.92)
            let mitte = trapez.hexMitte(row: s.row, col: s.col, in: size)
            schild(s.unit.name, mitte.x, s.row == 0 ? ecken[0].y - 26 * k : ecken[3].y - 6 * k, ZugFarben.gelb, ZugFarben.tinte)
            if s.statt != nil {
                let g = 30 * k
                ZugStil.zeichen(ZugSymbole.zurueck, 16 * k, ZugFarben.tinte)
                    .frame(width: g, height: g)
                    .background(ZugFarben.pink, in: Circle())
                    .overlay(Circle().strokeBorder(.white, lineWidth: 2 * k))
                    .offset(x: ecken[1].x - g / 2, y: ecken[1].y - g / 2)
            }
        }
    }

    private var shop: some View {
        ForEach(shopPlaetze, id: \.self) { platz in
            let oben = ort(Self.kartenlinks + Self.kartenschritt * Double(platz), Self.kartenoben)
            let unten = ort(Self.kartenlinks + Self.kartenschritt * Double(platz) + Self.kartenbreite, Self.kartenoben + Self.kartenhoehe)
            let b = unten.x - oben.x, h = unten.y - oben.y
            ZStack(alignment: .topLeading) {
                ZugFarben.gelb.frame(height: 30 * k)
                ZugStil.gross(ZugTexte.kaufwort(false, sprache), 23 * k, ZugFarben.tinte).lineLimit(1).fixedSize()
                    .padding(.leading, 12 * k).frame(height: 30 * k)
            }
            .frame(width: b, height: h, alignment: .topLeading)
            .clipShape(RoundedRectangle(cornerRadius: 9 * k))
            .overlay(RoundedRectangle(cornerRadius: 9 * k).strokeBorder(ZugFarben.gelb, lineWidth: 7 * k))
            .offset(x: oben.x, y: oben.y)
        }
    }

    private var goldmarke: some View {
        let platz = ort(Self.goldlinks, Self.goldoben)
        return Passend(Self.goldbreite * inhalt.width * size.width / 1920) {
            ZugStil.gross(ZugTexte.goldMarke(plan.gold, sprache), 19 * k, .white).lineLimit(1)
                .padding(.horizontal, 13 * k).padding(.top, 3 * k).padding(.bottom, 4 * k)
                .background(ZugFarben.violett, in: RoundedRectangle(cornerRadius: 6 * k))
        }
        .offset(x: platz.x, y: platz.y)
    }
}
