import SwiftUI

@main
struct RemotePCApp: App {
    @StateObject private var client = RelayClient()
    @Environment(\.scenePhase) private var phase

    var body: some Scene {
        WindowGroup {
            ContentView()
                .environmentObject(client)
                .onChange(of: phase) { newPhase in
                    switch newPhase {
                    case .active:   if Settings.isComplete { client.start() }
                    case .background: client.stop()
                    default: break
                    }
                }
        }
    }
}
