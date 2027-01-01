#if os(macOS)
import OtiumCore
import SwiftUI

/// The few things he may want otherwise, and which Otium this is.
public struct SettingsView: View {
    let player: Player, updater: Updater?
    public init(player: Player, updater: Updater?) { (self.player, self.updater) = (player, updater) }

    public var body: some View {
        let tongue = Tongue.shared
        Form {
            Section {
                GoesOn(player: player)
                Toggle(isOn: Binding { player.minds } set: { player.mind($0) }) {
                    Text(tr("Ask if I'm still there"))
                    Text(tr("After 2 hours of YouTube, or 4 hours of your own files, without a touch."))
                }
                seconds(tr("Skip back"), player.back, player.jumpBack)
                seconds(tr("Skip forward"), player.ahead, player.jumpAhead)
                Picker(tr("Language"), selection: Binding { tongue.chosen } set: { tongue.choose($0) }) {
                    Text(tr("As on this device")).tag(String?.none)
                    Divider()
                    ForEach(tongue.names, id: \.id) { Text($0.name).tag(Optional($0.id)) }
                }
            }
            if let updater {
                Section {
                    LabeledContent("Otium \(updater.version)") { // words-ok
                        if updater.ready == nil, updater.coming == nil {
                            HStack(spacing: Look.gap) {
                                Text(updater.says)
                                Button(tr("Check for a newer version"), systemImage: "arrow.clockwise") { Task { await updater.look() } }.labelStyle(.iconOnly).buttonStyle(.borderless).help(tr("Check for a newer version"))
                            }
                        } else { NewVersion(updater: updater).frame(width: 190) }
                    }
                }
            }
        }
        .formStyle(.grouped).tint(Look.accent).fixedSize(horizontal: false, vertical: true).frame(width: 460)
    }

    private func seconds(_ name: String, _ now: Int, _ choose: @escaping (Int) -> Void) -> some View {
        Picker(name, selection: Binding { now } set: { choose($0) }) { ForEach(Player.jumps, id: \.self) { Text(tr("{} seconds", $0)).tag($0) } }
    }
}
#endif

import SwiftUI

/// Also at the top of what comes next, where he thinks of it.
struct GoesOn: View {
    let player: Player
    var body: some View { Toggle(tr("Play the next video by itself"), isOn: Binding { player.goesOn } set: { player.goOn($0) }).toggleStyle(.switch) }
}
