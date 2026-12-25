import BackgroundTasks
import OtiumCore
import OtiumUI
import SwiftUI

@main
struct OtiumPhone: App {
    @State private var home = Home()
    @Environment(\.scenePhase) private var phase

    var body: some Scene {
        WindowGroup { RootView(store: home.store, player: home.player, youTube: home.youTube) }
            .onChange(of: phase) {
                if phase == .active { home.store.look() } else { home.player.keepPlace() }
            }
    }
}

@MainActor
final class Home {
    let store: Store
    let player: Player
    let youTube = YouTube(script: (try? String(contentsOf: Bundle.main.resourceURL!.appending(path: "shared/youtube.js"), encoding: .utf8)) ?? "")
    private let saving = Saving()

    init() {
        do {
            let bundle = Bundle.main.resourceURL!, support = URL.applicationSupportDirectory.appending(path: "Otium")
            let shared = try Shared(folder: bundle.appending(path: "shared"))
            let version = try String(contentsOf: bundle.appending(path: "yt-dlp.version"), encoding: .utf8).trimmingCharacters(in: .whitespacesAndNewlines)
            let update = EngineUpdate(bundled: bundle.appending(path: "yt-dlp.zip"), bundledVersion: version, folder: support.appending(path: "engine"))
            store = try Store(shared: shared, engine: PhoneEngine(shared: shared, update: update), support: support)
            Task { await update.removeOld() }
        } catch {
            fatalError("Otium is incomplete, build it with scripts/build-iphone.sh: \(error)")
        }
        player = Player(store: store)
        saving.watch(store)
    }
}

/// Lets iPhone finish the downloads after he leaves the app, and shows how far they are.
@MainActor
private final class Saving {
    private static let name = "io.github.luisfpal.otium.saving"
    private var task: BGContinuedProcessingTask?
    private var isAsked = false

    func watch(_ store: Store) {
        BGTaskScheduler.shared.register(forTaskWithIdentifier: Self.name, using: .main) { [weak self, weak store] task in
            MainActor.assumeIsolated {
                guard let self, let task = task as? BGContinuedProcessingTask else { return }
                guard self.isAsked else { return task.setTaskCompleted(success: true) }
                self.task = task
                task.progress.totalUnitCount = 1000
                // iPhone or he ended it: what is half done stays, and goes on when the app opens.
                task.expirationHandler = { Task { @MainActor in store?.quit(); self.end(false) } }
            }
        }
        store.onBusy = { [weak self] count, part in self?.busy(count, part) }
    }

    private func busy(_ count: Int, _ part: Double) {
        guard count > 0 else { return end(true) }
        let title = count == 1 ? "Saving" : "Saving \(count)"
        if !isAsked {
            let request = BGContinuedProcessingTaskRequest(identifier: Self.name, title: title, subtitle: "Otium")
            request.strategy = .queue
            isAsked = (try? BGTaskScheduler.shared.submit(request)) != nil
        }
        task?.updateTitle(title, subtitle: "Otium")
        task?.progress.completedUnitCount = max(task?.progress.completedUnitCount ?? 0, Int64(part * 1000))
    }

    private func end(_ done: Bool) {
        task?.setTaskCompleted(success: done)
        if task == nil, isAsked { BGTaskScheduler.shared.cancel(taskRequestWithIdentifier: Self.name) }
        task = nil
        isAsked = false
    }
}
