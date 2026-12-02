import SwiftUI

struct ContentView: View {
    @EnvironmentObject var client: RelayClient
    @State private var showSettings = false
    @State private var powerChoice: PowerAction?

    var body: some View {
        NavigationStack {
            Group {
                if !Settings.isComplete {
                    SetupPrompt { showSettings = true }
                } else {
                    content
                }
            }
            .navigationTitle(client.host.isEmpty ? "RemotePC" : client.host)
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .topBarLeading) { statusBadge }
                ToolbarItem(placement: .topBarTrailing) {
                    Button { showSettings = true } label: { Image(systemName: "gearshape") }
                }
            }
            .sheet(isPresented: $showSettings, onDismiss: {
                if Settings.isComplete { client.restart() }
            }) {
                SettingsView()
            }
            .confirmationDialog("Sei sicuro?", isPresented: powerBinding, titleVisibility: .visible) {
                if let action = powerChoice {
                    Button(action.title, role: .destructive) { perform(action) }
                }
                Button("Annulla", role: .cancel) {}
            } message: {
                Text(powerChoice?.message ?? "")
            }
        }
    }

    // MARK: Contenuto principale

    private var content: some View {
        VStack(spacing: 0) {
            windowList
            powerBar
        }
    }

    private var windowList: some View {
        Group {
            if !client.agentOnline {
                offline
            } else if client.windows.isEmpty {
                ContentUnavailableCompat(
                    title: client.busy ? "Carico…" : "Nessuna finestra aperta",
                    systemImage: "macwindow",
                    description: "Le app aperte sul PC compaiono qui.")
            } else {
                List {
                    Section("Finestre aperte (\(client.windows.count))") {
                        ForEach(client.windows) { w in
                            WindowRow(window: w) { client.close(w.id) }
                        }
                    }
                }
                .listStyle(.insetGrouped)
            }
        }
        .refreshable { client.refresh() }
    }

    private var offline: some View {
        ContentUnavailableCompat(
            title: "PC non raggiungibile",
            systemImage: "wifi.exclamationmark",
            description: "Il PC è spento o l'agent non è in esecuzione. Appena si collega, le finestre compaiono qui.")
    }

    // MARK: Barra spegni/riavvia

    private var powerBar: some View {
        HStack(spacing: 12) {
            Button {
                powerChoice = .restart
            } label: {
                Label("Riavvia", systemImage: "arrow.clockwise.circle.fill")
                    .frame(maxWidth: .infinity).padding(.vertical, 10)
            }
            .buttonStyle(.bordered)
            .tint(.orange)

            Button {
                powerChoice = .shutdown
            } label: {
                Label("Spegni", systemImage: "power.circle.fill")
                    .frame(maxWidth: .infinity).padding(.vertical, 10)
            }
            .buttonStyle(.borderedProminent)
            .tint(.red)
        }
        .disabled(!client.agentOnline)
        .padding()
        .background(.bar)
    }

    // MARK: Stato in alto

    private var statusBadge: some View {
        let color: Color = !client.connected ? .red : (client.agentOnline ? .green : .orange)
        return HStack(spacing: 6) {
            Circle().fill(color).frame(width: 9, height: 9)
            Text(client.status).font(.caption).foregroundStyle(.secondary).lineLimit(1)
        }
    }

    // MARK: Azioni

    private var powerBinding: Binding<Bool> {
        Binding(get: { powerChoice != nil }, set: { if !$0 { powerChoice = nil } })
    }

    private func perform(_ action: PowerAction) {
        switch action {
        case .shutdown: client.shutdown()
        case .restart: client.reboot()
        }
    }
}

enum PowerAction: Identifiable {
    case shutdown, restart
    var id: Int { self == .shutdown ? 0 : 1 }
    var title: String { self == .shutdown ? "Spegni il PC" : "Riavvia il PC" }
    var message: String {
        self == .shutdown
            ? "Il PC verrà spento. Dovrai riaccenderlo di persona."
            : "Il PC verrà riavviato."
    }
}

// MARK: Riga finestra

private struct WindowRow: View {
    let window: WindowItem
    let onClose: () -> Void

    var body: some View {
        HStack {
            VStack(alignment: .leading, spacing: 2) {
                Text(window.title.isEmpty ? "(senza titolo)" : window.title)
                    .lineLimit(1)
                if !window.app.isEmpty {
                    Text(window.app).font(.caption).foregroundStyle(.secondary)
                }
            }
            Spacer()
        }
        .swipeActions(edge: .trailing) {
            Button(role: .destructive, action: onClose) {
                Label("Chiudi", systemImage: "xmark")
            }
        }
    }
}

// MARK: Setup

private struct SetupPrompt: View {
    let onOpen: () -> Void
    var body: some View {
        VStack(spacing: 16) {
            Image(systemName: "desktopcomputer").font(.system(size: 48)).foregroundStyle(.secondary)
            Text("Benvenuto in RemotePC").font(.title2.bold())
            Text("Inserisci l'indirizzo del relay, il PC id e il token (gli stessi impostati sul PC).")
                .font(.callout).foregroundStyle(.secondary).multilineTextAlignment(.center)
            Button("Apri impostazioni", action: onOpen).buttonStyle(.borderedProminent)
        }
        .padding(40)
    }
}

// Sostituto di ContentUnavailableView per supportare iOS 16.
private struct ContentUnavailableCompat: View {
    let title: String
    let systemImage: String
    let description: String
    var body: some View {
        VStack(spacing: 12) {
            Image(systemName: systemImage).font(.system(size: 42)).foregroundStyle(.secondary)
            Text(title).font(.headline)
            Text(description).font(.callout).foregroundStyle(.secondary)
                .multilineTextAlignment(.center)
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity)
        .padding(40)
    }
}
