import SwiftUI

/// Likes a video and puts it in his playlists on YouTube.
struct MarkView: View {
    let youTube: YouTube
    @Environment(\.dismiss) private var dismiss
    @State private var isNaming = false
    @State private var name = ""

    var body: some View {
        NavigationStack {
            content
                .frame(maxWidth: .infinity, maxHeight: .infinity)
                .onPaper()
                .navigationTitle(tr("Add to a Playlist"))
                #if os(iOS)
                .navigationBarTitleDisplayMode(.inline)
                #endif
                .toolbar { ToolbarItem(placement: .cancellationAction) { Button(tr("Close"), systemImage: "xmark") { dismiss() }.tint(Look.ink) } }
        }
        .tint(Look.accent)
        .alert(tr("New Playlist"), isPresented: $isNaming) {
            TextField(tr("Name"), text: $name)
            Button(tr("Create")) { youTube.make(name) }
            Button(tr("Cancel"), role: .cancel) {}
        }
        #if os(macOS)
        .frame(width: 400, height: 460)
        #else
        .presentationDetents([.medium, .large])
        #endif
    }

    @ViewBuilder private var content: some View {
        if !youTube.isSignedIn {
            VStack(spacing: Look.edge) {
                Text(tr("Sign in to like videos and fill your YouTube playlists.")).font(Look.title).foregroundStyle(Look.muted).multilineTextAlignment(.center)
                Button { youTube.signIn() } label: { Text(youTube.isAsking ? tr("Waiting for Google…") : tr("Continue with Google")).foregroundStyle(Look.onAccent) }.buttonStyle(.glassProminent).controlSize(.large)
            }
            .padding(24)
        } else if let now = youTube.marking {
            VStack(alignment: .leading, spacing: 0) {
                if let title = now.title { Text(title).font(Look.detail).foregroundStyle(Look.muted).lineLimit(1).padding(.horizontal, 20).padding(.bottom, Look.gap) }
                if let problem = now.problem { Text(tr(problem)).font(Look.detail).foregroundStyle(.red).padding(.horizontal, 20).padding(.bottom, Look.gap) }
                if let lists = now.lists {
                    ScrollView {
                        ForEach(lists) { one in
                            row(one.title, one.id == "LL" ? "hand.thumbsup" : one.id == "WL" ? "clock" : "music.note.list", isOn: one.isOn) { youTube.put(one) }
                                .accessibilityAddTraits(one.isOn ? .isSelected : [])
                        }
                    }
                    // Always in reach, however many lists he has.
                    Button { name = ""; isNaming = true } label: { Label(now.isMaking ? tr("Making it…") : tr("New Playlist"), systemImage: "plus").frame(maxWidth: .infinity) }
                        .buttonStyle(.glass).controlSize(.large).tint(Look.ink).disabled(now.isMaking).padding(.horizontal, 20).padding(.vertical, Look.gap)
                } else {
                    Group { if now.problem == nil { ProgressView() } else { Button(tr("Try Again")) { youTube.askLists() }.buttonStyle(.glass) } }.frame(maxWidth: .infinity, maxHeight: .infinity)
                }
            }
            .padding(.top, Look.gap)
        }
    }

    private func row(_ name: String, _ symbol: String, isOn: Bool, go: @escaping () -> Void) -> some View {
        Button(action: go) {
            HStack(spacing: Look.edge) {
                Image(systemName: symbol).foregroundStyle(Look.accent).frame(width: 24)
                Text(name).font(Look.title).foregroundStyle(Look.ink).lineLimit(1)
                Spacer(minLength: 0)
                if isOn { Image(systemName: "checkmark").fontWeight(.semibold).foregroundStyle(Look.accent) }
            }
            .padding(.horizontal, 20).frame(minHeight: 44).contentShape(.rect)
        }
        .buttonStyle(Press())
    }
}
