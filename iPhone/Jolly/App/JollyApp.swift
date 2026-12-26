import SwiftUI

@main
struct JollyApp: App {
    @StateObject private var controller = AppController.shared
    @Environment(\.scenePhase) private var scenePhase

    var body: some Scene {
        WindowGroup {
            ContentView()
                .environmentObject(controller)
                .preferredColorScheme(.dark)
                .onAppear {
                    controller.bootstrap()
                }
                .onChange(of: scenePhase) { _, newPhase in
                    controller.handleScenePhase(newPhase)
                }
                .onOpenURL { url in
                    handleDeepLink(url)
                }
        }
    }

    private func handleDeepLink(_ url: URL) {
        guard url.scheme?.lowercased() == "jolly" else { return }
        switch url.host?.lowercased() {
        case "voice":
            controller.startVoiceSession()
        case "alerts":
            controller.showAlertsSheet = true
        case "settings":
            controller.showSettingsSheet = true
        case "standby":
            controller.toggleStandby()
        default:
            break
        }
    }
}
