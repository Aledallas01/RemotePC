import SwiftUI

struct SettingsView: View {
    @Environment(\.dismiss) private var dismiss

    @State private var relayBase = Settings.relayBase
    @State private var pcId = Settings.pcId
    @State private var token = Settings.token

    var body: some View {
        NavigationStack {
            Form {
                Section("Relay") {
                    TextField("wss://remotepc-relay.tuonome.workers.dev", text: $relayBase)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .keyboardType(.URL)
                }
                Section("PC") {
                    TextField("PC id", text: $pcId)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                }
                Section("Token segreto") {
                    SecureField("token", text: $token)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                } footer: {
                    Text("Devono essere identici a quelli impostati sul PC (e il token uguale al secret RELAY_TOKEN del Worker).")
                }
            }
            .navigationTitle("Impostazioni")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .cancellationAction) {
                    Button("Annulla") { dismiss() }
                }
                ToolbarItem(placement: .confirmationAction) {
                    Button("Salva") {
                        Settings.relayBase = relayBase
                        Settings.pcId = pcId
                        Settings.token = token
                        dismiss()
                    }
                    .disabled(relayBase.isEmpty || pcId.isEmpty || token.isEmpty)
                }
            }
        }
    }
}
