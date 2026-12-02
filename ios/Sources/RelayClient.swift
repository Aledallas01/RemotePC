import Foundation

/// Client WebSocket verso il relay. Invia i comandi e riceve l'elenco delle finestre.
@MainActor
final class RelayClient: NSObject, ObservableObject {
    @Published var windows: [WindowItem] = []
    @Published var connected = false      // collegato al relay
    @Published var agentOnline = false    // il PC (agent) è collegato
    @Published var status = "Non collegato"
    @Published var host = ""
    @Published var busy = false

    private var task: URLSessionWebSocketTask?
    private lazy var session = URLSession(configuration: .default)
    private var shouldRun = false
    private var heartbeat: Task<Void, Never>?
    private var reconnectAttempts = 0

    // MARK: Ciclo di vita

    func start() {
        guard Settings.isComplete else { status = "Configura il relay nelle impostazioni"; return }
        shouldRun = true
        connect()
    }

    func stop() {
        shouldRun = false
        heartbeat?.cancel(); heartbeat = nil
        task?.cancel(with: .goingAway, reason: nil)
        task = nil
        connected = false
        agentOnline = false
    }

    func restart() {
        stop()
        windows = []
        start()
    }

    // MARK: Comandi

    func refresh() { send(["type": "list"]) }
    func close(_ id: String) { send(["type": "close", "id": id]) }
    func shutdown() { send(["type": "shutdown"]) }
    func reboot() { send(["type": "restart"]) }

    // MARK: Connessione

    private func connect() {
        guard shouldRun else { return }
        guard let url = buildURL() else { status = "URL del relay non valido"; return }

        status = "Connessione…"
        let t = session.webSocketTask(with: url)
        task = t
        t.resume()
        connected = true
        reconnectAttempts = 0
        listen()
        send(["type": "hello"])
        refresh()
        startHeartbeat()
    }

    private func buildURL() -> URL? {
        var base = Settings.relayBase
        if base.hasSuffix("/") { base.removeLast() }
        guard !base.isEmpty else { return nil }
        let q = CharacterSet(charactersIn: "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~")
        let pc = Settings.pcId.addingPercentEncoding(withAllowedCharacters: q) ?? ""
        let tk = Settings.token.addingPercentEncoding(withAllowedCharacters: q) ?? ""
        return URL(string: "\(base)/ws?pc=\(pc)&role=app&token=\(tk)")
    }

    private func listen() {
        task?.receive { [weak self] result in
            Task { @MainActor in
                guard let self else { return }
                switch result {
                case .failure:
                    self.onDisconnect()
                case .success(let msg):
                    switch msg {
                    case .string(let s): self.handle(s)
                    case .data(let d): if let s = String(data: d, encoding: .utf8) { self.handle(s) }
                    @unknown default: break
                    }
                    self.listen()
                }
            }
        }
    }

    private func onDisconnect() {
        connected = false
        agentOnline = false
        heartbeat?.cancel(); heartbeat = nil
        task = nil
        guard shouldRun else { return }
        reconnectAttempts += 1
        let delay = min(Double(reconnectAttempts) * 1.0, 15.0)
        status = "Riconnessione…"
        Task { [weak self] in
            try? await Task.sleep(nanoseconds: UInt64(delay * 1_000_000_000))
            self?.connect()
        }
    }

    // MARK: Messaggi in arrivo

    private func handle(_ text: String) {
        if text == "pong" { return }
        guard let data = text.data(using: .utf8),
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let type = obj["type"] as? String else { return }

        switch type {
        case "relay":
            let online = (obj["agentOnline"] as? Bool) ?? false
            agentOnline = online
            status = online ? "PC online" : "PC non raggiungibile"
            if online { refresh() } else { windows = [] }

        case "windows":
            busy = false
            if let items = obj["items"],
               let d = try? JSONSerialization.data(withJSONObject: items),
               let list = try? JSONDecoder().decode([WindowItem].self, from: d) {
                windows = list
                agentOnline = true
                status = "PC online — \(list.count) finestre"
            }

        case "closed":
            let id = obj["id"] as? String ?? ""
            let ok = (obj["ok"] as? Bool) ?? false
            if ok { windows.removeAll { $0.id == id } }
            // Riallinea dopo un attimo (la finestra potrebbe chiedere conferma).
            Task { [weak self] in
                try? await Task.sleep(nanoseconds: 700_000_000)
                self?.refresh()
            }

        case "ack":
            if let action = obj["action"] as? String {
                status = action == "shutdown" ? "Spegnimento inviato…" : "Riavvio inviato…"
            }

        case "info":
            host = obj["host"] as? String ?? ""

        default:
            break
        }
    }

    // MARK: Invio

    private func send(_ dict: [String: Any]) {
        guard let t = task, connected,
              let data = try? JSONSerialization.data(withJSONObject: dict),
              let s = String(data: data, encoding: .utf8) else { return }
        if dict["type"] as? String == "list" { busy = true }
        t.send(.string(s)) { _ in }
    }

    private func startHeartbeat() {
        heartbeat?.cancel()
        heartbeat = Task { [weak self] in
            while !Task.isCancelled {
                try? await Task.sleep(nanoseconds: 25_000_000_000)
                guard let self, let t = self.task else { return }
                t.send(.string("ping")) { _ in }
            }
        }
    }
}
