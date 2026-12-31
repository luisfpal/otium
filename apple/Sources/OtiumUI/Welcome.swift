import SwiftUI

/// What YouTube's place shows until he signs in or says that he does not want to.
struct Welcome: View {
    let youTube: YouTube

    var body: some View {
        VStack(spacing: 4) {
            VStack(spacing: Look.edge) {
                Mark().frame(width: 64, height: 64).foregroundStyle(Look.accent).accessibilityHidden(true)
                Text(tr("Your YouTube, in Otium")).font(.system(.title, weight: .bold)).foregroundStyle(Look.ink).accessibilityAddTraits(.isHeader)
                Text(tr("Your subscriptions and playlists are here once you sign in. Watching and saving also work without an account.")).font(Look.menu).foregroundStyle(Look.muted)
            }
            .multilineTextAlignment(.center).frame(maxWidth: 360, maxHeight: .infinity)
            Button { youTube.signIn() } label: {
                Text(youTube.isAsking ? tr("Waiting for Google…") : tr("Continue with Google")).font(Look.menu.weight(.semibold)).foregroundStyle(Look.onAccent)
                    .frame(maxWidth: 420).frame(height: Self.button).background(Look.accent, in: .capsule).contentShape(.capsule)
            }
            .buttonStyle(Press()).keyboardShortcut(.defaultAction)
            Button { youTube.skipSignIn() } label: {
                Text(tr("Not Now")).font(Look.menu).foregroundStyle(Look.ink).frame(maxWidth: 420).frame(height: Self.button).contentShape(.rect)
            }
            .buttonStyle(Press())
        }
        .padding(24).frame(maxWidth: .infinity, maxHeight: .infinity).background(Look.paper)
    }

    #if os(macOS)
    private static let button: CGFloat = 40
    #else
    private static let button: CGFloat = 52
    #endif
}
