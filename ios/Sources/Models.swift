import Foundation

/// Una finestra/app aperta sul PC.
struct WindowItem: Identifiable, Decodable, Hashable {
    let id: String
    let title: String
    let app: String
}

/// Impostazioni salvate sul telefono (relay, PC id, token).
enum Settings {
    private static let d = UserDefaults.standard

    static var relayBase: String {
        get { d.string(forKey: "relayBase") ?? "" }
        set { d.set(newValue.trimmingCharacters(in: .whitespacesAndNewlines), forKey: "relayBase") }
    }
    static var pcId: String {
        get { d.string(forKey: "pcId") ?? "" }
        set { d.set(newValue.trimmingCharacters(in: .whitespacesAndNewlines), forKey: "pcId") }
    }
    static var token: String {
        get { d.string(forKey: "token") ?? "" }
        set { d.set(newValue.trimmingCharacters(in: .whitespacesAndNewlines), forKey: "token") }
    }

    static var isComplete: Bool {
        !relayBase.isEmpty && !pcId.isEmpty && !token.isEmpty
    }
}
