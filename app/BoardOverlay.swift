import SwiftUI
import AppKit

// MARK: - Glowing 4x7 Hex Board Overlay (Click-Through)

struct BoardOverlayView: View {
    @ObservedObject var z: Zustand

    var body: some View {
        GeometryReader { geo in
            let size = geo.size
            let trapez = z.boardTrapez
            let plaetze = z.aktuelleBoardPlaetze
            let belegt = Dictionary(plaetze.map { ("\($0.row)-\($0.col)", $0) }, uniquingKeysWith: { a, _ in a })

            let zug = z.boardKalibrieren ? nil : z.zuganzeige
            let felder = z.boardKalibrieren || z.boardAktiv && zug == nil

            ZStack(alignment: .topLeading) {
                // 1. Perspective 4x7 hex grid via Canvas
                if felder { Canvas { ctx, sz in
                    for r in 0..<4 {
                        for c in 0..<7 {
                            let key = "\(r)-\(c)"
                            let pts = trapez.hexPolygon(row: r, col: c, in: sz, schrumpf: 0.90)
                            var path = Path()
                            if let first = pts.first {
                                path.move(to: first)
                                for p in pts.dropFirst() { path.addLine(to: p) }
                                path.closeSubpath()
                            }

                            if let platz = belegt[key] {
                                let farbe = platz.rollenFarbe
                                // Soft outer glow
                                ctx.drawLayer { layer in
                                    layer.addFilter(.shadow(color: farbe.opacity(0.9), radius: 10, x: 0, y: 0))
                                    layer.fill(path, with: .color(farbe.opacity(0.32)))
                                    layer.stroke(path, with: .color(farbe.opacity(0.95)), lineWidth: platz.warnung == true ? 3.5 : 2.6)
                                }
                                // Inner bright rim
                                let innerPts = trapez.hexPolygon(row: r, col: c, in: sz, schrumpf: 0.78)
                                var inner = Path()
                                if let f = innerPts.first {
                                    inner.move(to: f)
                                    for p in innerPts.dropFirst() { inner.addLine(to: p) }
                                    inner.closeSubpath()
                                }
                                ctx.stroke(inner, with: .color(.white.opacity(0.55)), lineWidth: 1.0)
                            } else if z.boardKalibrieren {
                                ctx.fill(path, with: .color(Color.white.opacity(0.08)))
                                ctx.stroke(path, with: .color(Color.orange.opacity(0.55)), lineWidth: 1.2)
                            } else {
                                ctx.stroke(path, with: .color(Color.white.opacity(0.16)), lineWidth: 1.0)
                            }
                        }
                    }
                } }

                // 2. Champion mini-portraits & role-colored name pills on target hexes
                ForEach(felder ? plaetze : [], id: \.self) { p in
                    let center = trapez.hexMitte(row: p.row, col: p.col, in: size)
                    VStack(spacing: 2) {
                        ZStack(alignment: .topTrailing) {
                            Image(nsImage: Daten.bild(p.bild))
                                .resizable()
                                .frame(width: 28, height: 28)
                                .clipShape(Circle())
                                .overlay(Circle().strokeBorder(p.rollenFarbe, lineWidth: 2.2))
                                .shadow(color: .black.opacity(0.75), radius: 3)
                            if (p.sterne ?? 2) >= 3 {
                                Text("3★")
                                    .font(.system(size: 8.5, weight: .black))
                                    .foregroundStyle(.black)
                                    .padding(.horizontal, 3)
                                    .background(Color(red: 1.0, green: 0.84, blue: 0.15))
                                    .clipShape(Capsule())
                                    .offset(x: 6, y: -4)
                            }
                        }
                        Text(p.name)
                            .font(.system(size: 10.5, weight: .bold))
                            .foregroundStyle(.white)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 1.5)
                            .background(p.rollenFarbe.opacity(0.92))
                            .clipShape(Capsule())
                            .shadow(color: .black.opacity(0.65), radius: 2)
                    }
                    .position(center)
                }

                ForEach(zug == nil ? z.verkauf.filter { z.verkaufSichtbar.contains($0.platz) } : [], id: \.self) { v in
                    VerkaufLicht(verkauf: v, trapez: z.bankTrapez, size: size, sprache: z.sprache)
                }

                if z.brettmarken, let zug {
                    ZugBrett(plan: zug, trapez: trapez, bankTrapez: z.bankTrapez, inhalt: z.spielFlaeche ?? CGRect(x: 0, y: 0, width: 1, height: 1), size: size, sprache: z.sprache, kampf: z.stellung.imKampf)
                }

                if !z.boardKalibrieren {
                    StellungPfeile(pfeile: z.stellungPfeile, trapez: trapez, size: size)
                }

                if !z.boardKalibrieren, let figur = z.gelesen {
                    GelesenSchild(figur: figur, trapez: trapez, bankTrapez: z.bankTrapez, k: (z.spielFlaeche?.height ?? 1) * size.height / 1080, size: size)
                }

                // 3. Interactive 4-corner handles when calibrating
                if z.boardKalibrieren {
                    let s = z.sprache
                    EckenGriff(label: L("Front Links", "Front Left", s), punkt: $z.boardTrapez.topLeft, size: size) { z.boardVonHand() }
                    EckenGriff(label: L("Front Rechts", "Front Right", s), punkt: $z.boardTrapez.topRight, size: size) { z.boardVonHand() }
                    EckenGriff(label: L("Back Links", "Back Left", s), punkt: $z.boardTrapez.bottomLeft, size: size) { z.boardVonHand() }
                    EckenGriff(label: L("Back Rechts", "Back Right", s), punkt: $z.boardTrapez.bottomRight, size: size) { z.boardVonHand() }

                    HStack(spacing: 10) {
                        Text(L("4×7 Board-Kalibrierung", "4×7 Board Calibration", s))
                            .font(.system(size: 13, weight: .bold))
                        Button(L("Automatisch", "Automatic", s)) { z.boardPerVisionErkennen() }
                        Button(L("Standard", "Reset", s)) { z.boardZuruecksetzen() }
                        Button(L("Fertig", "Done", s)) { z.boardKalibrierenUmschalten() }
                            .buttonStyle(.borderedProminent)
                    }
                    .padding(.horizontal, 14).padding(.vertical, 8)
                    .background(Color.white.opacity(0.96))
                    .foregroundStyle(tinte)
                    .clipShape(RoundedRectangle(cornerRadius: 10))
                    .shadow(radius: 8)
                    .environment(\.colorScheme, .light)
                    .position(x: size.width * 0.5, y: max(90, size.height * z.boardTrapez.topLeft.y - 36))
                }
            }
        }
        .ignoresSafeArea()
    }
}

struct VerkaufLicht: View {
    let verkauf: Verkauf
    let trapez: BoardTrapez
    let size: CGSize
    let sprache: Sprache

    var body: some View {
        let rot = Color(red: 0.95, green: 0.08, blue: 0.14)
        let boden = trapez.punkt(u: Bank.u(verkauf.platz), v: 1.30, in: size)
        let nachbar = trapez.punkt(u: Bank.u(verkauf.platz) + 0.1159, v: 1.30, in: size)
        let breite = abs(nachbar.x - boden.x)
        let hoehe = breite * 1.55
        ZStack {
            Path { p in
                p.move(to: CGPoint(x: boden.x - breite * 0.13, y: boden.y - hoehe))
                p.addLine(to: CGPoint(x: boden.x + breite * 0.13, y: boden.y - hoehe))
                p.addLine(to: CGPoint(x: boden.x + breite * 0.46, y: boden.y))
                p.addLine(to: CGPoint(x: boden.x - breite * 0.46, y: boden.y))
                p.closeSubpath()
            }
            .fill(LinearGradient(colors: [rot.opacity(0.05), rot.opacity(0.42)], startPoint: UnitPoint(x: 0.5, y: 0), endPoint: UnitPoint(x: 0.5, y: 1)))
            Ellipse().fill(rot.opacity(0.35))
                .overlay(Ellipse().strokeBorder(rot, lineWidth: 3))
                .shadow(color: rot, radius: 9)
                .frame(width: breite * 0.94, height: breite * 0.36)
                .position(boden)
            Text(verkauf.unit.isEmpty ? L("Verkaufen", "Sell", sprache) : "\(L("Verkaufen", "Sell", sprache)) \(verkauf.unit)")
                .font(.system(size: 12, weight: .bold)).foregroundStyle(.white).lineLimit(1).fixedSize()
                .padding(.horizontal, 8).padding(.vertical, 3)
                .background(Color(red: 0.8, green: 0.05, blue: 0.1)).clipShape(Capsule())
                .position(x: boden.x, y: boden.y + breite * 0.3 + CGFloat((verkauf.platz % 2) * 18))
        }
        .allowsHitTesting(false)
    }
}

private struct EckenGriff: View {
    let label: String
    @Binding var punkt: NormPunkt
    let size: CGSize
    let gezogen: () -> Void

    var body: some View {
        let pos = CGPoint(x: punkt.x * size.width, y: punkt.y * size.height)
        VStack(spacing: 2) {
            Circle()
                .fill(Color.orange)
                .frame(width: 22, height: 22)
                .overlay(Circle().strokeBorder(.white, lineWidth: 2.5))
                .shadow(radius: 4)
            Text(label)
                .font(.system(size: 10, weight: .bold))
                .foregroundStyle(.white)
                .padding(.horizontal, 5).padding(.vertical, 1)
                .background(Color.black.opacity(0.75))
                .clipShape(Capsule())
        }
        .position(pos)
        .gesture(
            DragGesture(coordinateSpace: .local)
                .onChanged { val in
                    let nx = min(max(Double(val.location.x / max(1, size.width)), 0.05), 0.95)
                    let ny = min(max(Double(val.location.y / max(1, size.height)), 0.15), 0.92)
                    punkt = NormPunkt(x: nx, y: ny)
                    gezogen()
                }
        )
    }
}

struct GelesenSchild: View {
    let figur: GeleseneFigur
    let trapez, bankTrapez: BoardTrapez
    let k: CGFloat
    let size: CGSize

    var body: some View {
        let ort = figur.bank.map { bankTrapez.punkt(u: Bank.u($0), v: 1.229, in: size) } ?? trapez.hexMitte(row: figur.row, col: figur.col, in: size)
        ZugStil.wort("\(figur.name) \(String(repeating: "★", count: figur.sterne))", 20 * k, ZugFarben.tinte)
            .lineLimit(1).fixedSize()
            .padding(.horizontal, 10 * k).padding(.top, 2 * k).padding(.bottom, 3 * k)
            .background(ZugFarben.gelb, in: RoundedRectangle(cornerRadius: 6 * k))
            .frame(width: size.width, alignment: .center)
            .offset(x: ort.x - size.width / 2, y: ort.y - 118 * k)
            .allowsHitTesting(false)
    }
}
