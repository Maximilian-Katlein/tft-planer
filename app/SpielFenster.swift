import AppKit
import ScreenCaptureKit
import Vision

enum SpielFenster {
    static func istSpiel(bundle: String, name: String) -> Bool {
        let t = "\(bundle) \(name)".lowercased()
        guard !["riotclient", "riot client", "leagueclient", "league client", "clientux"].contains(where: t.contains) else { return false }
        return ["teamfight", "leagueoflegends", "league of legends"].contains(where: t.contains)
    }

    static func finde(in inhalt: SCShareableContent) -> SCWindow? {
        inhalt.windows.filter { w in
            guard w.isOnScreen, w.frame.width >= 500, w.frame.height >= 300,
                  let app = w.owningApplication, app.processID != getpid() else { return false }
            return istSpiel(bundle: app.bundleIdentifier, name: app.applicationName)
        }.max { $0.frame.width * $0.frame.height < $1.frame.width * $1.frame.height }
    }

    static func vorderstes(unter punkt: CGPoint, in inhalt: SCShareableContent) -> SCWindow? {
        let liste = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] ?? []
        for w in liste {
            guard (w[kCGWindowLayer as String] as? Int) == 0,
                  (w[kCGWindowOwnerPID as String] as? Int32) != getpid(),
                  let masse = w[kCGWindowBounds as String] as? NSDictionary,
                  let rect = CGRect(dictionaryRepresentation: masse), rect.contains(punkt),
                  let nummer = w[kCGWindowNumber as String] as? UInt32 else { continue }
            guard rect.width >= 500, rect.height >= 300 else { return nil }
            return inhalt.windows.first { $0.windowID == nummer }
        }
        return nil
    }

    static func bild(von fenster: SCWindow, maxBreite: Double = 1440) async throws -> CGImage {
        let filter = SCContentFilter(desktopIndependentWindow: fenster)
        let k = SCStreamConfiguration()
        let groesse = filter.contentRect.size
        let breite = min(maxBreite, groesse.width * Double(filter.pointPixelScale))
        k.width = max(1, Int(breite))
        k.height = max(1, Int(groesse.height * breite / max(1, groesse.width)))
        k.showsCursor = false
        return try await SCScreenshotManager.captureImage(contentFilter: filter, configuration: k)
    }

    static func zeigtRunde(_ bild: CGImage) -> Bool {
        let hoehe = Int(Double(bild.height) * 0.2)
        let breite = Double(bild.width)
        guard let kopf = bild.cropping(to: CGRect(x: breite * 0.28, y: 0, width: breite * 0.44, height: Double(hoehe))) else { return false }
        return erkenne(kopf) != nil
    }
}
