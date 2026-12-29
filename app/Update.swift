import Foundation
import SwiftUI

struct Fassung: Comparable, Hashable {
    let teile: [Int]
    var text: String { teile.map(String.init).joined(separator: ".") }

    init?(_ s: String) {
        let t = (s.hasPrefix("v") ? String(s.dropFirst()) : s).split(separator: ".", omittingEmptySubsequences: false).map { $0.allSatisfy { ("0"..."9").contains($0) } ? Int($0) : nil }
        guard t.count == 3, !t.contains(nil) else { return nil }
        teile = t.compactMap { $0 }
    }

    static func < (a: Fassung, b: Fassung) -> Bool { a.teile.lexicographicallyPrecedes(b.teile) }
}

enum UpdateFehler: LocalizedError {
    case nichtErreichbar, werkzeugFehlt, bauFehlt(String), falschesPaket, keinSchreibrecht

    func text(_ s: Sprache) -> String {
        switch self {
        case .nichtErreichbar: L("GitHub ist nicht erreichbar.", "GitHub cannot be reached.", s)
        case .werkzeugFehlt: L("Apples Command Line Tools fehlen: xcode-select --install", "Apple's Command Line Tools are missing: xcode-select --install", s)
        case .bauFehlt(let t): L("Der Patch ließ sich nicht bauen: ", "The patch could not be built: ", s) + t
        case .falschesPaket: L("Der geladene Patch ist nicht vollständig.", "The downloaded patch is not complete.", s)
        case .keinSchreibrecht: L("Der App-Ordner lässt sich nicht ändern.", "The app folder cannot be changed.", s)
        }
    }
    var errorDescription: String? { text(.en) }
}

enum UpdateStand: Equatable {
    case ruhe, sucht, aktuell, baut(String), bereit(String), fehler(String), gescheitert(String)
}

@MainActor final class Updater: ObservableObject {
    nonisolated static let quelle = URL(string: "https://api.github.com/repos/Maximilian-Katlein/tft-planer/releases/latest")!
    @Published private(set) var stand = UpdateStand.ruhe
    let eigene: Fassung?
    let ziel: URL
    private let ablage: URL
    private var neu: URL?
    private var gescheitert: String?
    private var notiz: URL { ablage.deletingLastPathComponent().appending(path: "update-fehler.txt") }
    private var arbeit: Task<Void, Never>?

    init(eigene: Fassung?, ziel: URL, ablage: URL) {
        self.eigene = eigene
        self.ziel = ziel
        self.ablage = ablage
        guard let patch = (try? String(contentsOf: notiz, encoding: .utf8)).flatMap(Fassung.init) else { return }
        guard let eigene, patch > eigene else { try? FileManager.default.removeItem(at: notiz); return }
        gescheitert = patch.text
        stand = .gescheitert(patch.text)
    }

    convenience init() {
        let info = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String
        let cache = FileManager.default.urls(for: .cachesDirectory, in: .userDomainMask)[0]
        self.init(eigene: info.flatMap(Fassung.init), ziel: Bundle.main.bundleURL, ablage: cache.appending(path: "dev.katlein.tftplaner/update"))
    }

    var beschaeftigt: Bool {
        switch stand {
        case .sucht, .baut: true
        default: false
        }
    }
    var bereit: Bool { neu != nil }

    nonisolated static func lies(_ daten: Data, eigene: Fassung) -> Fassung? {
        guard let o = try? JSONSerialization.jsonObject(with: daten) as? [String: Any],
              o["draft"] as? Bool != true, o["prerelease"] as? Bool != true,
              let f = (o["tag_name"] as? String).flatMap(Fassung.init), f > eigene else { return nil }
        return f
    }

    func suche(vonHand: Bool = true) {
        guard !beschaeftigt, !bereit, let eigene, ziel.pathExtension == "app" else { return }
        stand = .sucht
        arbeit = Task {
            do {
                guard let f = Self.lies(try await Self.lade(Self.quelle), eigene: eigene) else {
                    try? FileManager.default.removeItem(at: ablage)
                    stand = .aktuell
                    return
                }
                if f.text == gescheitert, !vonHand { stand = .gescheitert(f.text); return }
                stand = .baut(f.text)
                let app = try await Self.baue(f, ablage: ablage)
                try Task.checkCancellation()
                neu = app
                stand = .bereit(f.text)
            } catch {
                stand = Task.isCancelled ? .ruhe : .fehler((error as? UpdateFehler ?? .nichtErreichbar).text(Zustand.shared.sprache))
            }
        }
    }

    func unterbrich() { if beschaeftigt { arbeit?.cancel() } }

    func einspielen(neustart: Bool) throws {
        guard let neu else { return }
        do { try Self.tausche(neu, ziel) } catch {
            self.neu = nil
            if let f = Self.fassung(neu) {
                try? f.text.write(to: notiz, atomically: true, encoding: .utf8)
                gescheitert = f.text
                stand = .gescheitert(f.text)
            }
            throw error
        }
        self.neu = nil
        try? FileManager.default.removeItem(at: notiz)
        try? FileManager.default.removeItem(at: ablage)
        if neustart { try Self.oeffneDanach(ziel) }
    }

    nonisolated private static func lade(_ url: URL) async throws -> Data {
        var anfrage = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 60)
        anfrage.setValue("TFT-Planer", forHTTPHeaderField: "User-Agent")
        guard let (daten, antwort) = try? await URLSession.shared.data(for: anfrage), (antwort as? HTTPURLResponse)?.statusCode == 200 else { throw UpdateFehler.nichtErreichbar }
        return daten
    }

    nonisolated static func baue(_ f: Fassung, ablage: URL) async throws -> URL {
        let fm = FileManager.default
        guard try await laufe("/usr/bin/xcode-select", ["-p"]).code == 0 else { throw UpdateFehler.werkzeugFehlt }
        let daten = try await lade(URL(string: "https://codeload.github.com/Maximilian-Katlein/tft-planer/tar.gz/refs/tags/v\(f.text)")!)
        try Task.checkCancellation()
        try? fm.removeItem(at: ablage)
        try fm.createDirectory(at: ablage, withIntermediateDirectories: true)
        let archiv = ablage.appending(path: "quelle.tar.gz")
        try daten.write(to: archiv)
        guard try await laufe("/usr/bin/tar", ["-xzf", archiv.path, "-C", ablage.path, "--strip-components", "1"]).code == 0 else { throw UpdateFehler.falschesPaket }
        let bau = try await laufe("/usr/bin/nice", ["-n", "15", "/bin/zsh", ablage.appending(path: "app/build.sh").path])
        try Task.checkCancellation()
        guard bau.code == 0 else { throw UpdateFehler.bauFehlt(String(bau.text.suffix(160))) }
        let app = ablage.appending(path: "app/build/TFT-Planer.app")
        guard fassung(app) == f, try await laufe("/usr/bin/codesign", ["--verify", "--strict", app.path]).code == 0 else { throw UpdateFehler.falschesPaket }
        return app
    }

    nonisolated static func fassung(_ app: URL) -> Fassung? {
        guard let d = try? Data(contentsOf: app.appending(path: "Contents/Info.plist")),
              let o = try? PropertyListSerialization.propertyList(from: d, format: nil) as? [String: Any],
              FileManager.default.isExecutableFile(atPath: app.appending(path: "Contents/MacOS/TFTPlaner").path) else { return nil }
        return (o["CFBundleShortVersionString"] as? String).flatMap(Fassung.init)
    }

    nonisolated static func tausche(_ neu: URL, _ ziel: URL) throws {
        let fm = FileManager.default, ordner = ziel.deletingLastPathComponent()
        let kopie = ordner.appending(path: ".TFT-Planer-neu.app"), alt = ordner.appending(path: ".TFT-Planer-alt.app")
        guard fassung(neu) != nil else { throw UpdateFehler.falschesPaket }
        do {
            for u in [kopie, alt] where fm.fileExists(atPath: u.path) { try fm.removeItem(at: u) }
            try fm.copyItem(at: neu, to: kopie)
            try fm.moveItem(at: ziel, to: alt)
            do { try fm.moveItem(at: kopie, to: ziel) } catch {
                try? fm.moveItem(at: alt, to: ziel)
                throw error
            }
        } catch {
            try? fm.removeItem(at: kopie)
            throw UpdateFehler.keinSchreibrecht
        }
        try? fm.removeItem(at: alt)
    }

    nonisolated static func oeffneDanach(_ app: URL) throws {
        let p = Process()
        p.executableURL = URL(filePath: "/bin/sh")
        p.arguments = ["-c", "n=0; while kill -0 \"$1\" 2>/dev/null && [ $n -lt 150 ]; do sleep 0.2; n=$((n+1)); done; exec /usr/bin/open \"$2\"", "sh", "\(ProcessInfo.processInfo.processIdentifier)", app.path]
        try p.run()
    }

    nonisolated private static func laufe(_ programm: String, _ argumente: [String]) async throws -> (code: Int32, text: String) {
        try Task.checkCancellation()
        let p = Process(), rohr = Pipe()
        p.executableURL = URL(filePath: programm)
        p.arguments = argumente
        p.standardInput = FileHandle.nullDevice
        p.standardOutput = rohr
        p.standardError = rohr
        return try await withTaskCancellationHandler {
            try p.run()
            let text = await Task.detached(priority: .utility) { String(decoding: rohr.fileHandleForReading.readDataToEndOfFile(), as: UTF8.self) }.value
            p.waitUntilExit()
            return (p.terminationStatus, text)
        } onCancel: {
            if p.isRunning { p.terminate() }
        }
    }
}

struct UpdateZeile: View {
    @ObservedObject var z: Zustand
    @ObservedObject var update: Updater

    var body: some View {
        let s = z.sprache
        VStack(alignment: .leading, spacing: 6) {
            Toggle(L("Automatisch aktualisieren", "Update automatically", s), isOn: $z.autoUpdate).toggleStyle(.switch).controlSize(.small)
            switch update.stand {
            case .bereit(let v):
                Button(L("Patch \(v) installieren", "Install patch \(v)", s)) { z.installiereUpdate() }.buttonStyle(.borderedProminent).disabled(z.laeuft || z.partien.laeuft)
            case .baut(let v):
                HStack(spacing: 6) {
                    ProgressView().controlSize(.small)
                    Text(L("Patch \(v) wird vorbereitet", "Preparing patch \(v)", s))
                }
            case .sucht: Text(L("Suche nach Updates", "Checking for updates", s))
            case .fehler(let f):
                Text(f).foregroundStyle(.red).lineLimit(3).help(f)
                Button(L("Erneut versuchen", "Try again", s)) { update.suche() }.buttonStyle(.link)
            case .gescheitert(let v):
                Text(L("Patch \(v) ließ sich nicht installieren, der App-Ordner ließ sich nicht ändern. Die bisherige Version läuft weiter.", "Patch \(v) could not be installed because the app folder could not be changed. The previous version still works.", s)).foregroundStyle(.red)
                Button(L("Erneut versuchen", "Try again", s)) { update.suche() }.buttonStyle(.link)
            case .aktuell:
                Text(L("Die App ist aktuell", "The app is up to date", s)).foregroundStyle(.secondary)
                Button(L("Erneut suchen", "Check again", s)) { update.suche() }.buttonStyle(.link)
            case .ruhe: Button(L("Nach Updates suchen", "Check for updates", s)) { update.suche() }.buttonStyle(.link)
            }
        }.font(.system(size: 13)).fixedSize(horizontal: false, vertical: true)
    }
}
