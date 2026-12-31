import Foundation

final class CoachSitzung: @unchecked Sendable {
    private final class Zug: @unchecked Sendable {
        let daten: Data
        let melde: (@Sendable (String) -> Void)?
        var text = ""
        var gesendet = false
        var verworfen = false
        var warten: CheckedContinuation<String, Error>?
        init(daten: Data, melde: (@Sendable (String) -> Void)?) {
            self.daten = daten
            self.melde = melde
        }
    }

    static let maxZuege = 40
    let args: [String]
    private let hoechstens: Int
    private let prozess = Process()
    private let eingabe = Pipe()
    private let ausgabe = Pipe()
    private let sperre = NSLock()
    private let schreiber = DispatchQueue(label: "tft.coach.sitzung")
    private var zuege: [Zug] = []
    private var anzahl = 0
    private var zu = false

    init(pfad: String, args: [String], umgebung: [String: String], hoechstens: Int = CoachSitzung.maxZuege) throws {
        self.args = args
        self.hoechstens = hoechstens
        prozess.executableURL = URL(filePath: pfad)
        prozess.arguments = args
        prozess.currentDirectoryURL = URL(filePath: "/tmp")
        prozess.environment = umgebung
        prozess.standardInput = eingabe
        prozess.standardOutput = ausgabe
        prozess.standardError = FileHandle.nullDevice
        let fd = eingabe.fileHandleForWriting.fileDescriptor
        _ = fcntl(fd, F_SETFD, FD_CLOEXEC)
        _ = fcntl(fd, F_SETNOSIGPIPE, 1)
        try prozess.run()
        let lesen = ausgabe.fileHandleForReading
        Thread.detachNewThread { [weak self] in
            var puffer = Data()
            while true {
                let neu = lesen.availableData
                if neu.isEmpty { break }
                puffer.append(neu)
                while let ende = puffer.firstIndex(of: 0x0A) {
                    let zeile = Data(puffer[puffer.startIndex..<ende])
                    puffer = Data(puffer[puffer.index(after: ende)...])
                    self?.verarbeite(zeile)
                }
            }
            self?.beende()
        }
    }

    deinit { if prozess.isRunning { prozess.terminate() } }

    var brauchbar: Bool { sperre.withLock { !zu && anzahl < hoechstens } }

    func frage(_ text: String, jpeg: Data? = nil, timeoutSek: Double, melde: (@Sendable (String) -> Void)? = nil) async throws -> String {
        try Task.checkCancellation()
        var inhalt: [[String: Any]] = [["type": "text", "text": text]]
        if let jpeg {
            inhalt.insert(["type": "image", "source": ["type": "base64", "media_type": "image/jpeg", "data": jpeg.base64EncodedString()]], at: 0)
        }
        let nachricht: [String: Any] = ["type": "user", "message": ["role": "user", "content": inhalt]]
        let zug = Zug(daten: try JSONSerialization.data(withJSONObject: nachricht) + Data([0x0A]), melde: melde)
        return try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { cont in
                sperre.lock()
                if zu || zug.verworfen {
                    let grund: Error = zug.verworfen ? CancellationError() : CoachFehler.prozessFehler("claude")
                    sperre.unlock()
                    cont.resume(throwing: grund)
                    return
                }
                zug.warten = cont
                zuege.append(zug)
                anzahl += 1
                sendeNaechsten()
                sperre.unlock()
                DispatchQueue.global(qos: .userInitiated).asyncAfter(deadline: .now() + timeoutSek) { [weak self] in
                    self?.verwirf(zug, CoachFehler.zeitueberschreitung(timeoutSek))
                }
            }
        } onCancel: {
            verwirf(zug, CancellationError())
        }
    }

    func beende() {
        sperre.lock()
        zu = true
        let offene = zuege.compactMap { z in z.warten.map { w in z.warten = nil; return w } }
        zuege = []
        sperre.unlock()
        if prozess.isRunning { prozess.terminate() }
        for w in offene { w.resume(throwing: CoachFehler.prozessFehler("claude")) }
    }

    private func sendeNaechsten() {
        guard let erster = zuege.first, !erster.gesendet else { return }
        erster.gesendet = true
        schreibe(erster.daten)
    }

    private func schreibe(_ daten: Data) {
        let ende = eingabe.fileHandleForWriting
        schreiber.async { try? ende.write(contentsOf: daten) }
    }

    private func verwirf(_ zug: Zug, _ grund: Error) {
        sperre.lock()
        zug.verworfen = true
        let warten = zug.warten
        zug.warten = nil
        if warten != nil {
            if zug.gesendet {
                schreibe(Data(#"{"type":"control_request","request_id":"stopp","request":{"subtype":"interrupt"}}"#.utf8) + Data([0x0A]))
            } else {
                zuege.removeAll { $0 === zug }
            }
        }
        sperre.unlock()
        warten?.resume(throwing: grund)
    }

    private func verarbeite(_ zeile: Data) {
        guard let obj = try? JSONSerialization.jsonObject(with: zeile) as? [String: Any], let typ = obj["type"] as? String else { return }
        sperre.lock()
        guard let zug = zuege.first, zug.gesendet else { sperre.unlock(); return }
        if typ == "stream_event",
           let delta = (obj["event"] as? [String: Any])?["delta"] as? [String: Any],
           delta["type"] as? String == "text_delta", let t = delta["text"] as? String {
            zug.text += t
            let stand = zug.text, melde = zug.warten == nil ? nil : zug.melde
            sperre.unlock()
            melde?(stand)
            return
        }
        guard typ == "result" else { sperre.unlock(); return }
        zuege.removeFirst()
        sendeNaechsten()
        let warten = zug.warten
        zug.warten = nil
        sperre.unlock()
        let ergebnis = obj["result"] as? String ?? zug.text
        if obj["is_error"] as? Bool == true {
            warten?.resume(throwing: CoachFehler.prozessFehler(String(ergebnis.prefix(120))))
        } else {
            warten?.resume(returning: ergebnis.isEmpty ? zug.text : ergebnis)
        }
    }
}
