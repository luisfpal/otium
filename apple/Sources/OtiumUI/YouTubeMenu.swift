import OtiumCore
import SwiftUI

/// A channel he follows.
struct Channel: Codable, Hashable, Identifiable {
    let link: URL
    let title: String
    let picture: URL?
    var id: URL { link }
}

/// His places on YouTube and the channels he follows: under the app's own places in the sidebar, or behind the button at the left on a phone.
struct YouTubeMenu: View {
    let youTube: YouTube
    let covers: Covers
    let hasHome: Bool
    let onChoose: () -> Void
    @AppStorage("channelsShown") private var channelsShown = true

    private static let places = [
        ("Subscriptions", "rectangle.stack.person.crop", "feed/subscriptions"), ("Playlists", "list.and.film", "feed/playlists"), ("Watch Later", "clock", "playlist?list=WL"),
        ("Liked Videos", "hand.thumbsup", "playlist?list=LL"), ("History", "clock.arrow.circlepath", "feed/history"),
    ]
    private var isHis: Bool { youTube.isSignedIn || !youTube.channels.isEmpty }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if hasHome { row("Home", "house") { youTube.goHome() } }
            if isHis {
                if !hasHome { heading("Your YouTube") }
                ForEach(Self.places, id: \.0) { name, symbol, address in
                    row(name, symbol) { youTube.show(URL(string: "https://www.youtube.com/" + address)!) }
                }
                if !youTube.channels.isEmpty {
                    Button { withAnimation(Look.spring) { channelsShown.toggle() } } label: {
                        HStack(spacing: 6) {
                            heading("Channels")
                            Image(systemName: "chevron.down").font(Look.menuHeading).imageScale(.small).foregroundStyle(.secondary)
                                .rotationEffect(.degrees(channelsShown ? 0 : -90)).padding(.top, 20).padding(.bottom, 6)
                            Spacer(minLength: 0)
                        }
                        .contentShape(.rect)
                    }
                    .buttonStyle(.plain)
                    .accessibilityValue(channelsShown ? "Open" : "Closed")
                    if channelsShown {
                        ForEach(youTube.channels) { channel in
                            row(channel.title) { youTube.show(channel.link) } icon: { Face(channel: channel, covers: covers) }
                        }
                    }
                }
                row("Sign Out", "rectangle.portrait.and.arrow.right") { youTube.signOut() }.padding(.top, Look.gap)
            } else {
                row("Sign In to YouTube", "person.crop.circle") { youTube.signIn() }.padding(.top, hasHome ? 0 : Look.gap)
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .foregroundStyle(Look.ink, Look.muted)
    }

    private func heading(_ text: String) -> some View {
        Text(text).font(Look.menuHeading).foregroundStyle(.secondary).padding(.top, 20).padding(.bottom, 6)
            .accessibilityAddTraits(.isHeader)
    }

    private func row(_ name: String, _ symbol: String, go: @escaping () -> Void) -> some View {
        row(name, go: go) { Image(systemName: symbol).foregroundStyle(Look.accent) }
    }

    private func row(_ name: String, go: @escaping () -> Void, @ViewBuilder icon: () -> some View) -> some View {
        Button { go(); onChoose() } label: {
            HStack(spacing: Look.menuGap) {
                icon().frame(width: Look.menuIcon, height: Look.menuIcon)
                Text(name).lineLimit(1)
                Spacer(minLength: 0)
            }
            .font(Look.menu).frame(height: Look.menuRow).contentShape(.rect)
        }
        .buttonStyle(MenuPress())
    }
}

private struct Face: View {
    let channel: Channel
    let covers: Covers
    @State private var picture: Device.Picture?

    var body: some View {
        Circle().fill(Look.fill)
            .overlay { if let picture { Image(picture).resizable().aspectRatio(contentMode: .fill) } }
            .clipShape(.circle)
            .accessibilityHidden(true)
            .task(id: channel) { picture = await covers.picture(of: channel) }
    }
}

/// Lights up under the finger or the pointer, as the system's own sidebar does.
private struct MenuPress: ButtonStyle {
    @State private var isOver = false

    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .background {
                RoundedRectangle(cornerRadius: Look.corner, style: .continuous).fill(.primary.opacity(configuration.isPressed ? 0.12 : isOver ? 0.06 : 0))
                    .padding(.horizontal, -Look.menuInset)
            }
            .onHover { isOver = $0 }
    }
}

#if os(iOS)
/// A panel from the left edge, for screens with no room for a sidebar. A tap beside it or a push to the left closes it.
struct SideMenu<Content: View>: View {
    @Binding var isOpen: Bool
    @ViewBuilder let content: () -> Content
    @State private var pull: CGFloat = 0

    var body: some View {
        ZStack(alignment: .leading) {
            if isOpen {
                Color.black.opacity(0.35).ignoresSafeArea().onTapGesture { isOpen = false }
                    .accessibilityLabel("Close the menu").accessibilityAddTraits(.isButton)
                    .transition(.opacity)
                ScrollView { content().padding(.horizontal, 24).padding(.vertical, Look.edge) }
                    .frame(width: 300)
                    .background { Look.paper.ignoresSafeArea() }
                    .offset(x: min(0, pull))
                    .gesture(DragGesture(minimumDistance: 20).onChanged { pull = $0.translation.width }.onEnded {
                        if $0.predictedEndTranslation.width < -120 { isOpen = false }
                        pull = 0
                    })
                    .transition(.move(edge: .leading))
                    .accessibilityAddTraits(.isModal)
                    .accessibilityAction(.escape) { isOpen = false }
            }
        }
        .animation(Look.spring, value: isOpen)
        .animation(Look.spring, value: pull == 0)
    }
}
#endif
