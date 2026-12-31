import AppKit
import SwiftUI

enum ZugFarben {
    private static func fest(_ r: Double, _ g: Double, _ b: Double) -> Color { Color(.sRGB, red: r / 255, green: g / 255, blue: b / 255, opacity: 1) }
    static let gelb = fest(255, 203, 43), pink = fest(255, 62, 134), aqua = fest(76, 196, 221), violett = fest(74, 23, 196)
    static let tinte = fest(27, 10, 82), dunkel = fest(36, 26, 74), grau = fest(241, 241, 246), linie = fest(214, 213, 226), rand = fest(14, 20, 32)
}

enum ZugSymbole {
    static let pfeil = "M897.96 545.96l-288 288c-8.701 8.701-20.722 14.083-34 14.083-26.556 0-48.083-21.528-48.083-48.083 0-13.278 5.382-25.299 14.083-34l206.040-205.96h-588c-26.51 0-48-21.49-48-48s21.49-48 48-48v0h588l-205.96-206.080c-8.701-8.701-14.083-20.722-14.083-34 0-26.556 21.528-48.083 48.083-48.083 13.278 0 25.299 5.382 34 14.083l288 288c8.71 8.69 14.098 20.706 14.098 33.98 0 13.314-5.421 25.362-14.175 34.057l-0.003 0.003z"
    static let zurueck = "M944 576c-0.159 150.157-121.843 271.841-271.985 272l-352.015 0c-26.51 0-48-21.49-48-48s21.49-48 48-48v0h352c97.202 0 176-78.798 176-176s-78.798-176-176-176v0h-428l110.080 110.040c8.701 8.701 14.083 20.722 14.083 34 0 26.556-21.528 48.083-48.083 48.083-13.278 0-25.299-5.382-34-14.083l-192-192c-8.721-8.692-14.118-20.716-14.118-34s5.396-25.308 14.116-33.999l0.001-0.001 192-192c8.701-8.701 20.722-14.083 34-14.083 26.556 0 48.083 21.528 48.083 48.083 0 13.278-5.382 25.299-14.083 34l-0 0-110.080 109.96h428c150.148 0.182 271.818 121.852 272 271.982l0 0.018z"
    static let hoch = "M833.96 481.96c-8.692 8.721-20.716 14.118-34 14.118s-25.308-5.396-33.999-14.116l-0.001-0.001-205.96-205.96v588c0 26.51-21.49 48-48 48s-48-21.49-48-48v0-588l-206.040 205.96c-8.701 8.701-20.722 14.083-34 14.083-26.556 0-48.083-21.528-48.083-48.083 0-13.278 5.382-25.299 14.083-34l288-288c8.692-8.721 20.716-14.118 34-14.118s25.308 5.396 33.999 14.116l0.001 0.001 288 288c8.721 8.692 14.118 20.716 14.118 34s-5.396 25.308-14.116 33.999l-0.001 0.001z"
    static let rollen = "M912 192v192c0 26.51-21.49 48-48 48v0h-192c-26.51 0-48-21.49-48-48s21.49-48 48-48v0h76l-31.2-31.2c-54.524-54.787-129.907-88.774-213.229-89.040l-0.051-0h-1.72c-0.196-0-0.428-0.001-0.661-0.001-82.424 0-157.135 33.025-211.623 86.564l0.044-0.043c-8.647 8.461-20.494 13.681-33.56 13.681-26.51 0-48.001-21.491-48.001-48.001 0-13.444 5.527-25.597 14.433-34.312l0.009-0.008c71.671-70.414 170.017-113.881 278.516-113.881 0.339 0 0.678 0 1.016 0.001l-0.052-0h2.080c109.761 0.309 209.016 45.036 280.785 117.144l0.015 0.016 31.2 31.080v-76c0-26.51 21.49-48 48-48s48 21.49 48 48v0zM734.44 721.72c-54.444 53.496-129.155 86.521-211.579 86.521-0.274 0-0.549-0-0.823-0.001l0.043 0h-1.72c-83.373-0.266-158.756-34.253-213.268-89.028l-0.012-0.012-31.080-31.2h76c26.51 0 48-21.49 48-48s-21.49-48-48-48v0h-192c-26.51 0-48 21.49-48 48v0 192c0 26.51 21.49 48 48 48s48-21.49 48-48v0-76l31.2 31.2c71.8 72.079 171.055 116.765 280.747 117.040l0.053 0h2.24c0.286 0.001 0.625 0.001 0.964 0.001 108.499 0 206.845-43.467 278.574-113.938l-0.058 0.057c8.914-8.723 14.441-20.876 14.441-34.32 0-26.51-21.491-48.001-48.001-48.001-13.066 0-24.913 5.221-33.569 13.69l0.009-0.008z"
    static let haken = "M929.96 321.96l-512 512c-8.692 8.721-20.716 14.118-34 14.118s-25.308-5.396-33.999-14.116l-0.001-0.001-224-224c-8.701-8.701-14.083-20.722-14.083-34 0-26.556 21.528-48.083 48.083-48.083 13.278 0 25.299 5.382 34 14.083l190.040 190.040 478.040-477.96c8.701-8.701 20.722-14.083 34-14.083 26.556 0 48.083 21.528 48.083 48.083 0 13.278-5.382 25.299-14.083 34l0-0z"
    static let muenzen = "M752 344.44v-8.44c0-58.48-43.32-110.2-122.040-145.6-66.48-29.92-153.96-46.4-245.96-46.4s-179.48 16.48-245.96 46.4c-78.72 35.4-122.040 87.12-122.040 145.6v160c0 58.48 43.32 110.2 122.040 145.6 38.829 17.306 83.935 30.561 131.079 37.568l2.881 0.352v8.48c0 58.48 43.32 110.2 122.040 145.6 66.48 29.92 153.96 46.4 245.96 46.4s179.48-16.48 245.96-46.4c78.72-35.4 122.040-87.12 122.040-145.6v-160c0-88.56-101.16-159.68-256-183.56zM912 528c0 31-87.080 89.92-247.24 95.52 56.56-33.92 87.24-78.32 87.24-127.52v-54.24c103.52 18.84 160 60.16 160 86.24zM429.48 590.52c-14.52 0.96-29.68 1.48-45.48 1.48-20.32 0-39.56-0.88-57.72-2.44-1.325-0.186-2.902-0.315-4.5-0.359l-0.060-0.001c-6.040-0.56-12-1.2-17.72-1.92v-63.56c23.972 2.725 51.756 4.28 79.904 4.28 0.034 0 0.068-0 0.102-0l-0.005 0c0.029 0 0.063 0 0.096 0 28.147 0 55.932-1.555 83.272-4.583l-3.368 0.303v63.56c-9.96 1.2-20.28 2.24-31 3-1 0.040-2.36 0.12-3.52 0.24zM656 468.56v27.44c0 19.12-33.12 48.84-96 70.16v-60c27.274-7.22 50.542-15.595 72.863-25.695l-2.903 1.175q13.76-6.2 26.040-13.080zM384 240c176 0 272 63.4 272 96s-96 96-272 96-272-63.4-272-96 96-96 272-96zM112 496v-27.44q12.32 6.84 26.040 13.040c19.419 8.925 42.687 17.3 66.733 23.78l3.227 0.74v60c-62.88-21.28-96-51-96-70.12zM368 688v0c5.32 0 10.64 0 16 0q21.76 0 43.080-1.28 17.8 6.28 36.92 11.44v60c-62.88-21.32-96-51.040-96-70.16zM560 779.28v-63.52c23.825 2.7 51.44 4.24 79.415 4.24 0.206 0 0.412-0 0.618-0l-0.033 0c0.029 0 0.063 0 0.096 0 28.147 0 55.932-1.555 83.272-4.583l-3.368 0.303v63.56c-24.015 3.005-51.807 4.72-80 4.72s-55.986-1.715-83.279-5.046l3.279 0.326zM816 758.16v-60c27.274-7.22 50.542-15.595 72.863-25.695l-2.903 1.175q13.76-6.16 26.040-13.040v27.4c0 19.12-33.12 48.84-96 70.16z"
    static let krone = "M992 320c0-0.029 0-0.063 0-0.098 0-61.856-50.144-112-112-112s-112 50.144-112 112c0 23.601 7.3 45.496 19.765 63.553l-0.245-0.375-107.16 132-96.36-221.48c24.456-20.681 39.88-51.384 39.88-85.69 0-61.856-50.144-112-112-112s-112 50.144-112 112c0 34.306 15.424 65.009 39.715 85.554l0.165 0.136-96.12 221.36-107.16-132c12.202-17.672 19.491-39.553 19.491-63.135 0-61.856-50.144-112-112-112s-112 50.144-112 112c0 56.959 42.519 103.988 97.549 111.076l0.56 0.059 57.92 347.56c5.227 30.531 31.493 53.475 63.119 53.48l521.761 0c31.627-0.005 57.893-22.949 63.066-53.1l0.054-0.38 57.88-347.4c55.589-7.142 98.111-54.164 98.12-111.119l0-0.001zM512 160c26.51 0 48 21.49 48 48s-21.49 48-48 48c-26.51 0-48-21.49-48-48v0c0-26.51 21.49-48 48-48v0zM96 320c0-26.51 21.49-48 48-48s48 21.49 48 48c0 26.51-21.49 48-48 48v0c-26.51 0-48-21.49-48-48v0zM880 368c-26.51 0-48-21.49-48-48s21.49-48 48-48c26.51 0 48 21.49 48 48v0c0 26.51-21.49 48-48 48v0z"
    static let stern = "M937.16 459.4l-180 155.32 54.84 232.28c1.151 4.597 1.811 9.875 1.811 15.307 0 36.23-29.37 65.6-65.6 65.6-12.654 0-24.471-3.583-34.492-9.789l0.281 0.162-202-124.32-202.12 124.32c-9.708 5.991-21.475 9.541-34.070 9.541-36.23 0-65.6-29.37-65.6-65.6 0-5.401 0.653-10.65 1.884-15.671l-0.093 0.45 55.040-232.28-180-155.32c-13.991-12.141-22.788-29.95-22.788-49.814 0-34.33 26.275-62.524 59.812-65.568l0.256-0.019 236-19.040 91.040-220.32c10.048-24.023 33.359-40.594 60.54-40.594s50.492 16.572 60.38 40.163l0.16 0.431 91 220.32 236 19.040c33.896 2.952 60.291 31.197 60.291 65.606 0 19.875-8.806 37.693-22.729 49.765l-0.082 0.070z"
}

struct ZugForm: Shape {
    let daten: String

    private static let sperre = NSLock()
    nonisolated(unsafe) private static var formen: [String: Path] = [:]

    private static func form(_ d: String) -> Path {
        sperre.lock()
        defer { sperre.unlock() }
        if let p = formen[d] { return p }
        let p = lies(d)
        formen[d] = p
        return p
    }

    private static func lies(_ d: String) -> Path {
        var p = Path()
        var i = d.unicodeScalars.startIndex
        let z = d.unicodeScalars
        var befehl: Character = "M"
        var ort = CGPoint.zero, start = CGPoint.zero, griff: CGPoint?
        func trenner() {
            while i < z.endIndex, z[i] == " " || z[i] == "," { i = z.index(after: i) }
        }
        func zahl() -> CGFloat {
            trenner()
            var t = "", punkt = false
            while i < z.endIndex {
                let c = z[i]
                if c == "-" && (t.isEmpty || t.hasSuffix("e")) || c >= "0" && c <= "9" || c == "e" { t.unicodeScalars.append(c) }
                else if c == "." && !punkt {
                    punkt = true
                    t.unicodeScalars.append(c)
                } else { break }
                i = z.index(after: i)
            }
            return CGFloat(Double(t) ?? 0)
        }
        while true {
            trenner()
            guard i < z.endIndex else { break }
            if z[i].properties.isAlphabetic {
                befehl = Character(z[i])
                i = z.index(after: i)
            }
            let relativ = befehl.isLowercase
            func punkt() -> CGPoint {
                let x = zahl(), y = zahl()
                return relativ ? CGPoint(x: ort.x + x, y: ort.y + y) : CGPoint(x: x, y: y)
            }
            var neu: CGPoint?
            switch Character(befehl.lowercased()) {
            case "m":
                ort = punkt()
                start = ort
                p.move(to: ort)
                befehl = relativ ? "l" : "L"
            case "l":
                ort = punkt()
                p.addLine(to: ort)
            case "h":
                let x = zahl()
                ort.x = relativ ? ort.x + x : x
                p.addLine(to: ort)
            case "v":
                let y = zahl()
                ort.y = relativ ? ort.y + y : y
                p.addLine(to: ort)
            case "c":
                let a = punkt(), b = punkt(), e = punkt()
                p.addCurve(to: e, control1: a, control2: b)
                (neu, ort) = (b, e)
            case "s":
                let a = griff.map { CGPoint(x: 2 * ort.x - $0.x, y: 2 * ort.y - $0.y) } ?? ort
                let b = punkt(), e = punkt()
                p.addCurve(to: e, control1: a, control2: b)
                (neu, ort) = (b, e)
            case "q":
                let a = punkt(), e = punkt()
                p.addQuadCurve(to: e, control: a)
                ort = e
            case "z":
                p.closeSubpath()
                ort = start
            default:
                return p
            }
            griff = neu
        }
        return p
    }

    func path(in rect: CGRect) -> Path {
        let p = Self.form(daten), g = p.boundingRect
        guard g.width > 0, g.height > 0 else { return p }
        let k = min(rect.width / g.width, rect.height / g.height)
        return p.applying(CGAffineTransform(translationX: rect.midX - g.midX * k, y: rect.midY - g.midY * k).scaledBy(x: k, y: k))
    }
}

enum ZugStaerke: String { case medium = "Medium", halb = "SemiBold", fett = "Bold" }

enum ZugStil {
    private static let angemeldet: Void = {
        for name in ["ArchivoTFT-Medium", "ArchivoTFT-SemiBold", "ArchivoTFT-Bold", "ArchivoTFTBreit-ExtraBold"] {
            CTFontManagerRegisterFontsForURL(Daten.ordner.appending(path: "schrift/\(name).ttf") as CFURL, .process, nil)
        }
    }()

    static func normal(_ groesse: CGFloat, _ staerke: ZugStaerke = .fett) -> Font {
        _ = angemeldet
        return .custom("ArchivoTFT" + staerke.rawValue, fixedSize: groesse)
    }

    static func breit(_ groesse: CGFloat) -> Font {
        _ = angemeldet
        return .custom("ArchivoTFTBreitExtraBold", fixedSize: groesse)
    }

    static func wort(_ text: String, _ groesse: CGFloat, _ farbe: Color, _ staerke: ZugStaerke = .fett) -> Text {
        Text(verbatim: text).font(normal(groesse, staerke)).foregroundColor(farbe).monospacedDigit()
    }

    static func gross(_ text: String, _ groesse: CGFloat, _ farbe: Color) -> Text {
        Text(verbatim: text).font(breit(groesse)).foregroundColor(farbe).monospacedDigit()
    }

    static func zeichen(_ daten: String, _ groesse: CGFloat, _ farbe: Color) -> some View {
        ZugForm(daten: daten).fill(farbe).frame(width: groesse, height: groesse)
    }

    static func portraet(_ u: UnitInfo, _ groesse: CGFloat, _ radius: CGFloat) -> some View {
        bild(u.bild, groesse, radius).help(u.name)
    }

    static func bild(_ name: String, _ groesse: CGFloat, _ radius: CGFloat) -> some View {
        Image(nsImage: Daten.bild(name)).resizable().aspectRatio(contentMode: .fill).frame(width: groesse, height: groesse).clipShape(RoundedRectangle(cornerRadius: radius))
    }

    @MainActor static func mass<V: View>(_ v: V) -> CGSize {
        NSHostingController(rootView: v.fixedSize()).sizeThatFits(in: CGSize(width: 10_000, height: 10_000))
    }
}

struct Passend<Inhalt: View>: View {
    let breite: CGFloat
    let inhalt: Inhalt

    init(_ breite: CGFloat, @ViewBuilder _ inhalt: () -> Inhalt) {
        self.breite = breite
        self.inhalt = inhalt()
    }

    var body: some View {
        let g = ZugStil.mass(inhalt)
        let k = g.width > breite && g.width > 0 ? max(0, breite) / g.width : 1
        inhalt.fixedSize().scaleEffect(k, anchor: .topLeading).frame(width: g.width * k, height: g.height * k, alignment: .topLeading)
    }
}
