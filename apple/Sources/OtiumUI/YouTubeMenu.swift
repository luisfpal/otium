import OtiumCore
import SwiftUI

/// A channel he follows.
struct Channel: Codable, Hashable, Identifiable {
    let link: URL
    let title: String
    let picture: URL?
    var id: URL { link }
    var channelID: String { link.lastPathComponent }
}

/// His places on YouTube and the channels he follows: under the app's own places in the sidebar, or behind the button at the left on a phone.
struct YouTubeMenu: View {
    let youTube: YouTube
    let covers: Covers
    let hasHome: Bool
    /// Says something at the edge of the window, with a way to take it back.
    let say: (String, @escaping () -> Void) -> Void
    let onChoose: () -> Void
    @AppStorage("channelsShown") private var channelsShown = true

    private static let places = [
        (tr("Subscriptions"), "rectangle.stack.person.crop", "feed/subscriptions"), (tr("Playlists"), "list.and.film", "feed/playlists"), (tr("Watch Later"), "clock", "playlist?list=WL"),
        (tr("Liked Videos"), "hand.thumbsup", "playlist?list=LL"), (tr("History"), "clock.arrow.circlepath", "feed/history"),
    ]
    private var isHis: Bool { youTube.isSignedIn || !youTube.channels.isEmpty }

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            if hasHome { row(tr("Home"), "house") { youTube.goHome() } }
            if isHis {
                if !hasHome { heading(tr("Your YouTube")) }
                ForEach(Self.places, id: \.0) { name, symbol, address in
                    row(name, symbol) { youTube.show(URL(string: "https://www.youtube.com/" + address)!) }
                }
                if !youTube.channels.isEmpty {
                    Button { withAnimation(Look.spring) { channelsShown.toggle() } } label: {
                        HStack(spacing: 6) {
                            heading(tr("Channels"))
                            Image(systemName: "chevron.down").font(Look.menuHeading).imageScale(.small).foregroundStyle(.secondary)
                                .rotationEffect(.degrees(channelsShown ? 0 : -90)).padding(.top, 20).padding(.bottom, 6)
                            Spacer(minLength: 0)
                        }
                        .contentShape(.rect)
                    }
                    .buttonStyle(.plain)
                    .accessibilityValue(channelsShown ? tr("Open") : tr("Closed"))
                    if channelsShown {
                        ForEach(youTube.channels) { channel in
                            row(channel.title) { youTube.show(channel.link.appending(path: "videos")) } icon: { Face(channel: channel, covers: covers) }
                                .contextMenu { Button(tr("Unsubscribe"), systemImage: "minus.circle", role: .destructive) { youTube.follow(channel, false); say(tr("Unsubscribed from {}", channel.title)) { youTube.follow(channel, true) } } }
                        }
                    }
                }
                row(tr("Sign Out"), "rectangle.portrait.and.arrow.right") { youTube.signOut() }.padding(.top, Look.gap)
            } else {
                row(tr("Sign In to YouTube"), "person.crop.circle") { youTube.signIn() }.padding(.top, hasHome ? 0 : Look.gap)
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
                    .accessibilityLabel(tr("Close the menu")).accessibilityAddTraits(.isButton)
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
