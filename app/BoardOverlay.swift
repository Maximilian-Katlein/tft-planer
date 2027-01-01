import SwiftUI
import AppKit

// MARK: - Glowing 4x7 Hex Board Overlay (Click-Through)

struct BoardOverlayView: View {
    @ObservedObject var z: Zustand

    var body: some View {
        GeometryReader { geo in
            let size = geo.size
            let trapez = z.boardTrapez

            ZStack(alignment: .topLeading) {
                if z.boardKalibrieren { Canvas { ctx, sz in
                    for r in 0..<4 {
                        for c in 0..<7 {
                            var path = Path()
                            path.addLines(trapez.hexPolygon(row: r, col: c, in: sz, schrumpf: 0.90))
                            path.closeSubpath()
                            ctx.fill(path, with: .color(Color.white.opacity(0.08)))
                            ctx.stroke(path, with: .color(Color.orange.opacity(0.55)), lineWidth: 1.2)
                        }
                    }
                } }

                if !z.boardKalibrieren, let plan = z.brettansicht {
                    ZugBrett(plan: plan, trapez: trapez, bankTrapez: z.bankTrapez, inhalt: z.spielFlaeche ?? CGRect(x: 0, y: 0, width: 1, height: 1), size: size, sprache: z.sprache, kampf: z.stellung.imKampf)
                }

                if !z.boardKalibrieren {
                    StellungPfeile(pfeile: z.stellungPfeile, trapez: trapez, size: size)
                }

                if !z.boardKalibrieren, let figur = z.gelesen {
                    GelesenSchild(figur: figur, trapez: trapez, bankTrapez: z.bankTrapez, k: (z.spielFlaeche?.height ?? 1) * size.height / 1080, size: size, sprache: z.sprache)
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
    let sprache: Sprache

    private var text: String {
        switch figur.art {
        case .laeuft: L("liest …", "reading …", sprache)
        case .nichts: L("Nicht erkannt, nochmal rechts klicken", "Not recognised, right-click again", sprache)
        case .erkannt: "\(figur.name) \(String(repeating: "★", count: figur.sterne))"
        }
    }

    var body: some View {
        let ort = figur.bank.map { bankTrapez.punkt(u: Bank.u($0), v: 1.229, in: size) } ?? trapez.hexMitte(row: figur.row, col: figur.col, in: size)
        ZugStil.wort(text, 20 * k, ZugFarben.tinte)
            .lineLimit(1).fixedSize()
            .padding(.horizontal, 10 * k).padding(.top, 2 * k).padding(.bottom, 3 * k)
            .background(figur.art == .erkannt ? ZugFarben.gelb : ZugFarben.grau, in: RoundedRectangle(cornerRadius: 6 * k))
            .frame(width: size.width, alignment: .center)
            .offset(x: ort.x - size.width / 2, y: ort.y - 118 * k)
            .allowsHitTesting(false)
    }
}
