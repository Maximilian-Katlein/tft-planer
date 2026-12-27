import SwiftUI
import AppKit
import Vision

// MARK: - Apple Vision Board Detector

enum BoardErkenner {
    /// Detects the 4x7 TFT board perspective trapezoid using Apple Vision HUD anchors (stage bar + shop/level bar)
    /// and contour/rectangle hints, normalized to top-left 0...1 coordinates.
    static func erkenneBoard(_ bild: CGImage) -> (trapez: BoardTrapez, konfidenz: String) {
        let reqText = VNRecognizeTextRequest()
        reqText.recognitionLevel = .fast
        reqText.usesLanguageCorrection = false
        reqText.recognitionLanguages = ["en-US", "de-DE"]

        let reqRect = VNDetectRectanglesRequest()
        reqRect.minimumAspectRatio = 1.4
        reqRect.maximumAspectRatio = 3.5
        reqRect.minimumSize = 0.25
        reqRect.maximumObservations = 6

        try? VNImageRequestHandler(cgImage: bild).perform([reqText, reqRect])

        var stageBottomY: Double?
        var shopTopY: Double?

        for obs in reqText.results ?? [] {
            guard let text = obs.topCandidates(1).first?.string else { continue }
            // Vision boundingBox has bottom-left origin; convert to top-left Y
            let topY = 1.0 - Double(obs.boundingBox.maxY)
            let bottomY = 1.0 - Double(obs.boundingBox.minY)
            let midX = Double(obs.boundingBox.midX)

            if topY < 0.14 && midX > 0.28 && midX < 0.72 && Runde.lesen(text) != nil {
                stageBottomY = max(stageBottomY ?? 0, bottomY)
            }
            if topY > 0.74 && (text.range(of: #"(?i)lvl|level|stufe|buy xp|refresh|reroll"#, options: .regularExpression) != nil || Daten.unit(fuer: text) != nil) {
                shopTopY = min(shopTopY ?? 1.0, topY)
            }
        }

        // Check if Vision found a centered arena rectangle
        var rectHint: CGRect?
        for r in reqRect.results ?? [] {
            let box = r.boundingBox
            let topY = 1.0 - Double(box.maxY)
            let bottomY = 1.0 - Double(box.minY)
            if box.midX > 0.35 && box.midX < 0.65 && topY > 0.30 && bottomY < 0.82 && box.width > 0.35 {
                rectHint = CGRect(x: box.minX, y: topY, width: box.width, height: bottomY - topY)
                break
            }
        }

        // Aspect-ratio aware TFT viewport math (handles 16:9, 16:10 Retina, and 21:9 ultrawide)
        let aspect = Double(bild.width) / max(1.0, Double(bild.height))
        let refAspect = 16.0 / 9.0
        let xScale = aspect > refAspect ? (refAspect / aspect) : 1.0
        func xNorm(_ refX: Double) -> Double { 0.5 + (refX - 0.5) * xScale }

        // Anchor vertically between stage indicator and shop bar if Vision saw them
        let topAnchor = stageBottomY ?? 0.055
        let bottomAnchor = shopTopY ?? 0.805
        let spielSpanne = max(0.45, bottomAnchor - topAnchor)

        var yTop = topAnchor + spielSpanne * 0.555
        var yBot = topAnchor + spielSpanne * 0.922

        if let rh = rectHint {
            // Blend gently with detected rectangle if reasonable
            yTop = yTop * 0.7 + Double(rh.minY) * 0.3
            yBot = yBot * 0.7 + Double(rh.maxY) * 0.3
        }

        let trapez = BoardTrapez(
            topLeft: NormPunkt(x: xNorm(0.258), y: min(max(yTop, 0.35), 0.62)),
            topRight: NormPunkt(x: xNorm(0.722), y: min(max(yTop, 0.35), 0.62)),
            bottomLeft: NormPunkt(x: xNorm(0.205), y: min(max(yBot, 0.58), 0.84)),
            bottomRight: NormPunkt(x: xNorm(0.775), y: min(max(yBot, 0.58), 0.84))
        )

        let quellen: String
        if stageBottomY != nil && shopTopY != nil {
            quellen = "Vision (Runde + Shop erkannt)"
        } else if stageBottomY != nil || shopTopY != nil {
            quellen = "Vision (HUD-Anker erkannt)"
        } else {
            quellen = "Standard-16:9-Perspektive"
        }
        return (trapez, quellen)
    }
}

// MARK: - Glowing 4x7 Hex Board Overlay (Click-Through)

struct BoardOverlayView: View {
    @ObservedObject var z: Zustand

    var body: some View {
        GeometryReader { geo in
            let size = geo.size
            let trapez = z.boardTrapez
            let plaetze = z.aktuelleBoardPlaetze
            let belegt = Dictionary(uniqueKeysWithValues: plaetze.map { ("\($0.row)-\($0.col)", $0) })

            ZStack(alignment: .topLeading) {
                // 1. Perspective 4x7 hex grid via Canvas
                Canvas { ctx, sz in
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
                }

                // 2. Champion mini-portraits & role-colored name pills on target hexes
                ForEach(plaetze, id: \.self) { p in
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

                // 3. Interactive 4-corner handles when calibrating
                if z.boardKalibrieren {
                    let s = z.sprache
                    EckenGriff(label: L("Front Links", "Front Left", s), punkt: $z.boardTrapez.topLeft, size: size)
                    EckenGriff(label: L("Front Rechts", "Front Right", s), punkt: $z.boardTrapez.topRight, size: size)
                    EckenGriff(label: L("Back Links", "Back Left", s), punkt: $z.boardTrapez.bottomLeft, size: size)
                    EckenGriff(label: L("Back Rechts", "Back Right", s), punkt: $z.boardTrapez.bottomRight, size: size)

                    HStack(spacing: 10) {
                        Text(L("4×7 Board-Kalibrierung", "4×7 Board Calibration", s))
                            .font(.system(size: 13, weight: .bold))
                        Button(L("Auto (Vision)", "Auto (Vision)", s)) { z.boardPerVisionErkennen() }
                        Button(L("Standard", "Reset", s)) { z.boardTrapez = .standard }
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
                }
        )
    }
}
