import AppKit
import SwiftUI

enum FensterFarben {
    private static func fest(_ r: Double, _ g: Double, _ b: Double) -> Color { Color(.sRGB, red: r / 255, green: g / 255, blue: b / 255, opacity: 1) }
    static let seite = fest(241, 241, 246), spur = fest(225, 223, 236), rand = fest(211, 208, 226), leise = fest(94, 86, 128)
    static let hell = fest(231, 223, 251), haken = fest(138, 131, 168), linie = fest(227, 225, 238), nacht = fest(27, 10, 82), tief = fest(20, 9, 60)
    static let rot = fest(200, 18, 88), gruen = fest(41, 140, 84), gold = fest(224, 158, 33), coach = fest(18, 122, 146)
}

enum FensterSymbole {
    static let kacheln = "M400 144h-176c-44.183 0-80 35.817-80 80v0 176c0 44.183 35.817 80 80 80v0h176c44.183 0 80-35.817 80-80v0-176c0-44.183-35.817-80-80-80v0zM384 384h-144v-144h144zM800 144h-176c-44.183 0-80 35.817-80 80v0 176c0 44.183 35.817 80 80 80v0h176c44.183 0 80-35.817 80-80v0-176c0-44.183-35.817-80-80-80v0zM784 384h-144v-144h144zM400 544h-176c-44.183 0-80 35.817-80 80v0 176c0 44.183 35.817 80 80 80v0h176c44.183 0 80-35.817 80-80v0-176c0-44.183-35.817-80-80-80v0zM384 784h-144v-144h144zM800 544h-176c-44.183 0-80 35.817-80 80v0 176c0 44.183 35.817 80 80 80v0h176c44.183 0 80-35.817 80-80v0-176c0-44.183-35.817-80-80-80v0zM784 784h-144v-144h144z"
    static let kurve = "M944 832c0 26.51-21.49 48-48 48v0h-768c-26.51 0-48-21.49-48-48v0-640c0-26.51 21.49-48 48-48s48 21.49 48 48v0 396l174.040-174.080c8.692-8.721 20.716-14.118 34-14.118s25.308 5.396 33.999 14.116l0.001 0.001 93.96 94.080 172-172h-44c-26.51 0-48-21.49-48-48s21.49-48 48-48v0h160c26.51 0 48 21.49 48 48v0 160c0 26.51-21.49 48-48 48s-48-21.49-48-48v0-44l-206.040 206.080c-8.692 8.721-20.716 14.118-34 14.118s-25.308-5.396-33.999-14.116l-0.001-0.001-93.96-94.080-208 208v60h720c26.51 0 48 21.49 48 48v0z"
    static let pokal = "M928 240h-80v-48c0-26.51-21.49-48-48-48v0h-576c-26.51 0-48 21.49-48 48v0 48h-80c-44.183 0-80 35.817-80 80v0 64c0.114 97.156 78.844 175.886 175.989 176l3.091 0c42.217 116.524 143.703 201.911 267.071 220.373l1.849 0.227v67.4h-80c-26.51 0-48 21.49-48 48s21.49 48 48 48v0h256c26.51 0 48-21.49 48-48s-21.49-48-48-48v0h-80v-67.56c123.76-18.040 226.12-104.8 268-220.44h4c97.156-0.114 175.886-78.844 176-175.989l0-0.011v-64c0-44.183-35.817-80-80-80v0zM112 384v-48h64v112c0 4.84 0 9.64 0.36 14.44-36.949-7.56-64.352-39.799-64.36-78.439l-0-0.001zM752 444.4c0 133.32-106.84 242.6-238.16 243.6-0.547 0.004-1.193 0.007-1.84 0.007-132.548 0-240-107.452-240-240 0-0.003 0-0.005 0-0.008l-0 0v-208h480zM912 384c-0 38.691-27.467 70.967-63.966 78.393l-0.514 0.087c0.32-6 0.48-12 0.48-18.080v-108.4h64z"
    static let ziel = "M928 464h-18.88c-23.036-182.796-166.324-326.084-347.143-348.916l-1.977-0.204v-18.88c0-26.51-21.49-48-48-48s-48 21.49-48 48v0 18.88c-182.796 23.036-326.084 166.324-348.916 347.143l-0.204 1.977h-18.88c-26.51 0-48 21.49-48 48s21.49 48 48 48v0h18.88c23.036 182.796 166.324 326.084 347.143 348.916l1.977 0.204v18.88c0 26.51 21.49 48 48 48s48-21.49 48-48v0-18.88c182.796-23.036 326.084-166.324 348.916-347.143l0.204-1.977h18.88c26.51 0 48-21.49 48-48s-21.49-48-48-48v0zM560 812v-12c0-26.51-21.49-48-48-48s-48 21.49-48 48v0 12c-129.575-21.552-230.448-122.424-251.755-250.221l-0.245-1.779h12c26.51 0 48-21.49 48-48s-21.49-48-48-48v0h-12c21.552-129.575 122.424-230.448 250.221-251.755l1.779-0.245v12c0 26.51 21.49 48 48 48s48-21.49 48-48v0-12c129.575 21.552 230.448 122.424 251.755 250.221l0.245 1.779h-12c-26.51 0-48 21.49-48 48s21.49 48 48 48v0h12c-21.552 129.575-122.424 230.448-250.221 251.755l-1.779 0.245zM512 336c-97.202 0-176 78.798-176 176s78.798 176 176 176c97.202 0 176-78.798 176-176v0c-0.114-97.156-78.844-175.886-175.989-176l-0.011-0zM512 592c-44.183 0-80-35.817-80-80s35.817-80 80-80c44.183 0 80 35.817 80 80v0c0 44.183-35.817 80-80 80v0z"
    static let zahnrad = "M512 304c-114.875 0-208 93.125-208 208s93.125 208 208 208c114.875 0 208-93.125 208-208v0c-0.137-114.82-93.18-207.863-207.987-208l-0.013-0zM512 624c-61.856 0-112-50.144-112-112s50.144-112 112-112c61.856 0 112 50.144 112 112v0c0 61.856-50.144 112-112 112v0zM967.44 425.72c-2.866-13.967-11.48-25.506-23.206-32.236l-0.234-0.124-111.16-63.4-0.44-125.24c-0.052-14.599-6.614-27.654-16.932-36.423l-0.068-0.057c-42.938-36.516-93.479-65.661-148.738-84.665l-3.262-0.975c-4.576-1.596-9.851-2.518-15.342-2.518-8.585 0-16.644 2.254-23.617 6.202l0.239-0.124-112.68 62.92-112.68-62.96c-6.752-3.85-14.838-6.12-23.453-6.12-5.492 0-10.769 0.923-15.684 2.621l0.337-0.101c-58.529 20.058-109.067 49.281-152.651 86.421l0.651-0.541c-10.351 8.815-16.893 21.837-16.96 36.388l-0 0.012-0.56 125.36-111 63.24c-11.961 6.878-20.565 18.447-23.348 32.131l-0.052 0.309c-5.39 25.922-8.475 55.711-8.475 86.22s3.086 60.298 8.962 89.071l-0.486-2.851c2.857 13.961 11.456 25.498 23.167 32.236l0.233 0.124 111.28 63.4 0.44 125.24c0.052 14.599 6.614 27.654 16.932 36.423l0.068 0.057c42.938 36.516 93.479 65.661 148.738 84.665l3.262 0.975c4.576 1.596 9.851 2.518 15.342 2.518 8.585 0 16.644-2.254 23.617-6.202l-0.239 0.124 112.56-62.92 112.56 62.96c6.752 3.85 14.838 6.12 23.453 6.12 5.492 0 10.769-0.923 15.684-2.621l-0.337 0.101c58.529-20.058 109.067-49.281 152.651-86.421l-0.651 0.541c10.351-8.815 16.893-21.837 16.96-36.388l0-0.012 0.56-125.36 111.24-63.24c11.961-6.878 20.565-18.447 23.348-32.131l0.052-0.309c5.364-25.861 8.435-55.581 8.435-86.019 0-30.582-3.1-60.439-9.004-89.276l0.488 2.854zM876.92 558.44l-107.52 61.12c-7.675 4.406-13.856 10.638-18.076 18.121l-0.124 0.239c-2.16 4-4.44 7.72-6.8 11.52-4.552 7.163-7.272 15.879-7.32 25.227l-0 0.013-0.56 121.32c-24.318 18.474-52.098 34.426-81.829 46.592l-2.451 0.888-108.6-60.76c-6.749-3.848-14.829-6.118-23.439-6.12l-1.161-0c-4.56 0-9.2 0-13.76 0-0.34-0.009-0.741-0.014-1.143-0.014-8.595 0-16.667 2.244-23.66 6.179l0.242-0.125-108.72 60.64c-32.257-12.998-60.105-28.887-85.42-47.958l0.94 0.678-0.44-120.96c-0.040-9.375-2.761-18.106-7.436-25.476l0.116 0.196c-2.32-3.76-4.64-7.64-6.8-11.52-4.346-7.673-10.511-13.863-17.927-18.117l-0.233-0.123-107.6-61.48c-1.996-13.963-3.135-30.088-3.135-46.48s1.139-32.517 3.343-48.302l-0.208 1.822 107.52-61.12c7.664-4.406 13.84-10.621 18.076-18.082l0.124-0.238c2.16-4 4.44-7.76 6.8-11.56 4.552-7.163 7.272-15.879 7.32-25.227l0-0.013 0.44-121.32c24.317-18.416 52.099-34.316 81.825-46.435l2.455-0.885 108.6 60.76c6.715 3.836 14.758 6.097 23.329 6.097 0.447 0 0.893-0.006 1.337-0.018l-0.065 0.001c4.56 0 9.2 0 13.76 0 0.34 0.009 0.741 0.014 1.143 0.014 8.595 0 16.667-2.244 23.66-6.179l-0.242 0.125 108.72-60.76c32.257 12.998 60.105 28.887 85.42 47.958l-0.94-0.678 0.44 120.96c0.040 9.375 2.761 18.106 7.436 25.476l-0.116-0.196c2.32 3.76 4.64 7.64 6.8 11.52 4.346 7.673 10.511 13.863 17.927 18.117l0.233 0.123 107.6 61.32c2.041 14.12 3.206 30.425 3.206 47.002 0 16.263-1.122 32.264-3.292 47.931l0.206-1.812z"
    static let start = "M960 512c0 0.045 0 0.099 0 0.153 0 22.74-12.056 42.665-30.125 53.73l-0.275 0.157-576.32 352.56c-9.513 5.914-21.058 9.42-33.422 9.42-11.53 0-22.349-3.049-31.692-8.385l0.314 0.165c-19.496-11.053-32.444-31.651-32.48-55.275l-0-0.005v-705.040c0.036-23.63 12.984-44.227 32.166-55.116l0.314-0.164c9.030-5.171 19.848-8.22 31.378-8.22 12.364 0 23.909 3.506 33.695 9.578l-0.273-0.158 576.32 352.56c18.344 11.222 30.4 31.147 30.4 53.887 0 0.054-0 0.107-0 0.161l0-0.008z"
    static let stopp = "M864 224v576c0 35.346-28.654 64-64 64v0h-576c-35.346 0-64-28.654-64-64v0-576c0-35.346 28.654-64 64-64v0h576c35.346 0 64 28.654 64 64v0z"
    static let nadel = "M941.32 416l-213.88 214.6c18.24 50.68 25.8 135.56-52.76 240-10.893 14.449-27.544 24.055-46.478 25.389l-0.202 0.011c-1.52 0-3 0-4.52 0-0.003 0-0.007 0-0.010 0-17.68 0-33.686-7.169-45.269-18.76l-193.040-193.24-170.52 170.64c-5.794 5.794-13.799 9.378-22.64 9.378-17.683 0-32.018-14.335-32.018-32.018 0-8.841 3.584-16.846 9.378-22.64l-0 0 170.64-170.52-193.2-193.2c-11.565-11.579-18.717-27.568-18.717-45.227 0-20.117 9.282-38.066 23.796-49.799l0.121-0.095c101.68-82.040 199-65.92 241.6-52.56l214.4-215.16c11.582-11.585 27.584-18.75 45.26-18.75s33.678 7.166 45.26 18.75l242.76 242.72c11.585 11.582 18.75 27.584 18.75 45.26 0 17.656-7.149 33.642-18.711 45.221l0.001-0.001z"
    static let lupe = "M929.96 862.040l-189.96-190.040c47.509-61.42 76.153-139.528 76.153-224.327 0-203.506-164.974-368.48-368.48-368.48s-368.48 164.974-368.48 368.48c0 203.506 164.974 368.48 368.48 368.48 84.799 0 162.907-28.645 225.178-76.786l-0.851 0.632 190.12 190.16c8.701 8.701 20.722 14.083 34 14.083 26.556 0 48.083-21.528 48.083-48.083 0-13.278-5.382-25.299-14.083-34l0 0zM176 448c0-150.221 121.779-272 272-272s272 121.779 272 272c0 150.221-121.779 272-272 272v0c-150.157-0.159-271.841-121.843-272-271.985l-0-0.015z"
}

@MainActor final class Marken {
    var orte: [String: CGRect] = [:]
}

private struct MarkenSchluessel: EnvironmentKey { static let defaultValue: Marken? = nil }

extension EnvironmentValues {
    var marken: Marken? {
        get { self[MarkenSchluessel.self] }
        set { self[MarkenSchluessel.self] = newValue }
    }
}

private struct Markierung: ViewModifier {
    @Environment(\.marken) private var marken
    let name: String
    func body(content: Content) -> some View {
        content.background {
            if let marken {
                GeometryReader { g in
                    let r = g.frame(in: .global)
                    Color.clear
                        .onAppear { marken.orte[name] = r }
                        .onChange(of: r) { _, neu in marken.orte[name] = neu }
                        .onDisappear { marken.orte[name] = nil }
                }
            }
        }
    }
}

extension View {
    func marke(_ name: String) -> some View { modifier(Markierung(name: name)) }
}

enum Kunst {
    private static let sperre = NSLock()
    nonisolated(unsafe) private static var cache: [String: NSImage] = [:]

    static func bild(_ name: String) -> NSImage {
        if let b = sperre.withLock({ cache[name] }) { return b }
        guard let b = NSImage(contentsOf: Daten.ordner.appending(path: "kunst/\(name).webp")) else { return Daten.bild(name) }
        sperre.withLock { cache[name] = b }
        return b
    }
}

struct Ausschnitt: View {
    let bild: NSImage
    let feld: CGRect

    init(_ name: String, _ x: CGFloat, _ y: CGFloat, _ w: CGFloat, _ h: CGFloat) {
        bild = Kunst.bild(name)
        feld = CGRect(x: x, y: y, width: w, height: h)
    }

    var body: some View {
        GeometryReader { g in
            let b = bild.size
            if b.width > 0, b.height > 0 {
                let k = max(g.size.width / (b.width * feld.width), g.size.height / (b.height * feld.height))
                Image(nsImage: bild).resizable().interpolation(.high)
                    .frame(width: b.width * k, height: b.height * k)
                    .offset(x: g.size.width / 2 - feld.midX * b.width * k, y: g.size.height / 2 - feld.midY * b.height * k)
            }
        }
        .clipped()
        .allowsHitTesting(false)
    }
}

struct FensterKnopf: ButtonStyle {
    enum Art { case normal, primaer, gelb, dunkel, hell }
    var art: Art = .normal
    var hoehe: CGFloat = 38
    var schrift: CGFloat = 15

    func makeBody(configuration: Configuration) -> some View { Flaeche(art: art, hoehe: hoehe, schrift: schrift, configuration: configuration) }

    private struct Flaeche: View {
        let art: Art
        let hoehe, schrift: CGFloat
        let configuration: Configuration
        @Environment(\.isEnabled) private var an
        @State private var drueber = false

        var body: some View {
            let (grund, text): (Color, Color) = switch art {
            case .normal: (.white, ZugFarben.tinte)
            case .primaer: (ZugFarben.violett, .white)
            case .gelb: (ZugFarben.gelb, ZugFarben.tinte)
            case .dunkel: (FensterFarben.nacht, .white)
            case .hell: (FensterFarben.hell, ZugFarben.tinte)
            }
            configuration.label
                .font(ZugStil.normal(schrift, .halb)).foregroundStyle(text).lineLimit(1).fixedSize()
                .padding(.horizontal, 14).frame(height: hoehe)
                .background(grund, in: RoundedRectangle(cornerRadius: hoehe > 40 ? 9 : 8))
                .overlay { if art == .normal { RoundedRectangle(cornerRadius: 8).strokeBorder(FensterFarben.rand) } }
                .brightness(configuration.isPressed ? -0.08 : drueber && an ? -0.035 : 0)
                .opacity(an ? 1 : 0.55)
                .contentShape(Rectangle())
                .onHover { drueber = $0 }
        }
    }
}

struct Haekchen: ToggleStyle {
    func makeBody(configuration: Configuration) -> some View { Kasten(configuration: configuration) }

    private struct Kasten: View {
        let configuration: Configuration
        @Environment(\.isEnabled) private var an

        var body: some View {
            Button { configuration.isOn.toggle() } label: {
                HStack(spacing: 8) {
                    ZStack {
                        RoundedRectangle(cornerRadius: 5).fill(configuration.isOn ? ZugFarben.violett : .white)
                        if configuration.isOn {
                            Path { p in
                                p.move(to: CGPoint(x: 4.5, y: 9.2))
                                p.addLine(to: CGPoint(x: 7.8, y: 12.4))
                                p.addLine(to: CGPoint(x: 13.4, y: 5.8))
                            }
                            .offsetBy(dx: 1, dy: 1)
                            .stroke(.white, style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round))
                        } else {
                            RoundedRectangle(cornerRadius: 5).strokeBorder(FensterFarben.haken, lineWidth: 1.2)
                        }
                    }
                    .frame(width: 20, height: 20)
                    configuration.label.font(ZugStil.normal(15, .medium)).multilineTextAlignment(.leading)
                }
                .opacity(an ? 1 : 0.45)
                .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            .accessibilityValue(configuration.isOn ? "1" : "0")
            .accessibilityAddTraits(.isToggle)
        }
    }
}

struct Regler: View {
    let name: String
    @Binding var wert: Double
    let bereich: ClosedRange<Double>

    var body: some View {
        GeometryReader { g in
            let weg = g.size.width - 18
            let anteil = min(1, max(0, (wert - bereich.lowerBound) / (bereich.upperBound - bereich.lowerBound)))
            ZStack(alignment: .leading) {
                Capsule().fill(FensterFarben.rand).frame(height: 4)
                Capsule().fill(ZugFarben.violett).frame(width: 9 + weg * anteil, height: 4)
                Circle().fill(.white).overlay(Circle().strokeBorder(ZugFarben.violett, lineWidth: 4.5)).frame(width: 18, height: 18).offset(x: weg * anteil)
            }
            .frame(height: g.size.height)
            .contentShape(Rectangle())
            .gesture(DragGesture(minimumDistance: 0).onChanged { v in
                wert = bereich.lowerBound + min(1, max(0, (v.location.x - 9) / weg)) * (bereich.upperBound - bereich.lowerBound)
            })
        }
        .frame(height: 22)
        .accessibilityElement()
        .accessibilityLabel(name)
        .accessibilityValue("\(Int((wert * 100).rounded())) %")
        .accessibilityAdjustableAction { r in
            wert = min(bereich.upperBound, max(bereich.lowerBound, wert + (r == .increment ? 0.05 : -0.05)))
        }
    }
}

struct Segmente<Wert: Hashable>: View {
    let werte: [Wert]
    @Binding var wahl: Wert
    var fuellt = false
    var rand: CGFloat = 16
    let titel: (Wert) -> String
    var hinweis: (Wert) -> String = { _ in "" }
    var kennung: String

    var body: some View {
        HStack(spacing: 0) {
            ForEach(werte, id: \.self) { w in
                let an = w == wahl
                Button { wahl = w } label: {
                    Text(titel(w)).font(ZugStil.normal(15, an ? .halb : .medium)).foregroundStyle(an ? ZugFarben.tinte : FensterFarben.leise)
                        .lineLimit(1).fixedSize()
                        .padding(.horizontal, fuellt ? 3 : rand).padding(.vertical, 7)
                        .frame(maxWidth: fuellt ? .infinity : nil)
                        .background(an ? Color.white : .clear, in: RoundedRectangle(cornerRadius: 6))
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .help(hinweis(w))
                .accessibilityAddTraits(an ? .isSelected : [])
                .marke("\(kennung).\(titel(w))")
            }
        }
        .padding(3)
        .background(FensterFarben.spur, in: RoundedRectangle(cornerRadius: 10))
    }
}

struct Auswahlfeld<Wert: Hashable>: View {
    let name: String
    let werte: [Wert]
    @Binding var wahl: Wert
    let breite: CGFloat
    let titel: (Wert) -> String
    @Environment(\.isEnabled) private var an

    var body: some View {
        Menu {
            Picker(name, selection: $wahl) {
                ForEach(werte, id: \.self) { Text(titel($0)).tag($0) }
            }
            .pickerStyle(.inline).labelsHidden()
        } label: {
            HStack(spacing: 8) {
                Text(titel(wahl)).font(ZugStil.normal(15, .medium)).foregroundStyle(ZugFarben.tinte).lineLimit(1)
                Spacer(minLength: 0)
                Path { p in
                    p.move(to: CGPoint(x: 1, y: 1))
                    p.addLine(to: CGPoint(x: 6, y: 6))
                    p.addLine(to: CGPoint(x: 11, y: 1))
                }
                .stroke(FensterFarben.leise, style: StrokeStyle(lineWidth: 1.6, lineCap: .round, lineJoin: .round))
                .frame(width: 12, height: 7)
            }
            .padding(.horizontal, 12)
            .frame(width: breite, height: 36)
            .background(Color.white, in: RoundedRectangle(cornerRadius: 8))
            .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(FensterFarben.rand))
            .contentShape(Rectangle())
        }
        .menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden).fixedSize()
        .opacity(an ? 1 : 0.55)
        .accessibilityLabel(name)
        .accessibilityValue(titel(wahl))
    }
}

struct Signet: View {
    var body: some View {
        ZStack {
            ecken([(7, 13), (18, 13), (23.5, 22.5), (18, 32), (7, 32), (1.5, 22.5)]).fill(ZugFarben.violett)
            ecken([(22, 3), (29, 3), (32.5, 9), (29, 15), (22, 15), (18.5, 9)]).fill(ZugFarben.gelb)
        }
        .frame(width: 34, height: 34)
        .accessibilityHidden(true)
    }

    private func ecken(_ l: [(CGFloat, CGFloat)]) -> Path {
        Path { p in
            p.addLines(l.map { CGPoint(x: $0.0, y: $0.1) })
            p.closeSubpath()
        }
    }
}
