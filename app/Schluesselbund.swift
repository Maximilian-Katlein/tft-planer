import Foundation
import Security

struct Schluesselbund {
    var dienst = "dev.katlein.tftplaner"
    var konto = "apiKey"

    private var abfrage: [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: dienst, kSecAttrAccount as String: konto]
    }

    func lesen() -> String? {
        var q = abfrage
        q[kSecReturnData as String] = true
        q[kSecMatchLimit as String] = kSecMatchLimitOne
        var erg: CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary, &erg) == errSecSuccess, let data = erg as? Data else { return nil }
        return String(data: data, encoding: .utf8)
    }

    @discardableResult func schreiben(_ wert: String) -> Bool {
        if wert.isEmpty { return loeschen() }
        let daten = [kSecValueData as String: Data(wert.utf8)]
        let status = SecItemUpdate(abfrage as CFDictionary, daten as CFDictionary)
        if status == errSecSuccess { return true }
        guard status == errSecItemNotFound else { return false }
        return SecItemAdd(abfrage.merging(daten) { $1 } as CFDictionary, nil) == errSecSuccess
    }

    @discardableResult func loeschen() -> Bool {
        let status = SecItemDelete(abfrage as CFDictionary)
        return status == errSecSuccess || status == errSecItemNotFound
    }
}
