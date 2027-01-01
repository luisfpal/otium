import OtiumCore
import Network
import SwiftUI
import WebKit

/// YouTube's own pages, for finding things. Watching happens in the app's player.
@MainActor @Observable public final class YouTube: NSObject {
    private static let safari = { let os = ProcessInfo.processInfo.operatingSystemVersion; return "\(os.majorVersion).\(os.minorVersion)" }()
    private static let home = URL(string: "https://www.youtube.com/")!

    @ObservationIgnored let page: WKWebView
    private(set) var canGoBack = false
    private(set) var isLoading = false
    let account: Account
    /// A sign-in inside the page, from before the browser did it. It stays good for as long as Google keeps it.
    private var isInPage: Bool?
    var isSignedIn: Bool { account.isIn || isInPage == true }
    var isAsking: Bool { account.isAsking }
    private var skipsSignIn = false
    /// Until he signs in or says that he does not want to. A video that he sent here comes first.
    var isWelcoming: Bool { isInPage == false && !account.isIn && !skipsSignIn }
    func skipSignIn() { skipsSignIn = true; settings.set(true, forKey: "skipsSignIn") }
    private(set) var progress = 0.0
    private(set) var failure: String?
    private(set) var address: URL?
    @ObservationIgnored var onVideo: (URL, String?, [Film]) -> Void = { _, _, _ in }
    @ObservationIgnored var onKeep: (URL, String?) -> Void = { _, _ in }
    @ObservationIgnored var onList: (URL, String?) -> Void = { _, _ in }
    /// Videos in the basket, whose buttons show a tick.
    @ObservationIgnored var kept: [String] = [] { didSet { if kept != oldValue { mark() } } }
    /// Videos he has already, or that are on their way.
    @ObservationIgnored var had: [String] = [] { didSet { if had != oldValue { mark() } } }
    /// Playlists the app is reading, so that their buttons in the page turn.
    @ObservationIgnored var beingRead: [URL] = [] { didSet { if beingRead != oldValue { mark() } } }
    @ObservationIgnored private var reading: CheckedContinuation<VideoList?, Never>?
    /// The one video that may play in the page, because the app could not get it.
    @ObservationIgnored var allowed: URL?
    var marking: Marking?
    private(set) var about: About?
    /// One sentence for the top of the window.
    @ObservationIgnored var onSay: (String) -> Void = { _ in }
    /// The channels he follows, kept so that they are there before YouTube is.
    private(set) var channels: [Channel] = [] { didSet { settings.set(try? JSONEncoder().encode(channels), forKey: "channels") } }
    @ObservationIgnored private var channelsAsked = Date.distantPast
    @ObservationIgnored private let settings: UserDefaults
    @ObservationIgnored private var watchers: [NSKeyValueObservation] = []

    /// `script` is shared/youtube.js. `pass` is the file for his sign-in.
    public init(script: String, settings: UserDefaults = .standard, pass: URL? = nil) {
        self.settings = settings
        skipsSignIn = settings.bool(forKey: "skipsSignIn")
        account = Account(place: pass)
        let settings = WKWebViewConfiguration()
        // The script stops whatever he did not send here.
        settings.mediaTypesRequiringUserActionForPlayback = []
        // A long playlist is read to its end also when he looks at something else meanwhile.
        settings.preferences.inactiveSchedulingPolicy = .none
        // Safari's name with ours at the end, as Brave does.
        #if os(iOS)
        settings.allowsInlineMediaPlayback = true
        // An iPad gets the site a Mac gets, as in Safari. YouTube's phone site stretched over it is mostly empty.
        let isPhone = UIDevice.current.userInterfaceIdiom == .phone
        settings.defaultWebpagePreferences.preferredContentMode = isPhone ? .mobile : .desktop
        settings.applicationNameForUserAgent = "Version/\(Self.safari) " + (isPhone ? "Mobile/15E148 Safari/604.1" : "Safari/605.1.15") + " Otium"
        #else
        settings.applicationNameForUserAgent = "Version/\(Self.safari) Safari/605.1.15 Otium"
        #endif
        settings.userContentController.addUserScript(WKUserScript(source: script, injectionTime: .atDocumentStart, forMainFrameOnly: true))
        page = WKWebView(frame: .zero, configuration: settings)
        super.init()
        channels = self.settings.data(forKey: "channels").flatMap { try? JSONDecoder().decode([Channel].self, from: $0) } ?? []
        page.navigationDelegate = self
        page.uiDelegate = self
        page.allowsBackForwardNavigationGestures = true
        #if os(iOS)
        // No white flash at night before the page is there.
        page.isOpaque = false
        page.backgroundColor = Look.paperTone
        #endif
        settings.userContentController.add(Ear(self), name: "otium")
        watchers = [
            page.observe(\.canGoBack) { [weak self] page, _ in MainActor.assumeIsolated { self?.canGoBack = page.canGoBack } },
            page.observe(\.isLoading) { [weak self] page, _ in MainActor.assumeIsolated { self?.isLoading = page.isLoading; Task { await self?.lookAtAccount() } } },
            page.observe(\.estimatedProgress) { [weak self] page, _ in MainActor.assumeIsolated { self?.progress = page.estimatedProgress } },
            page.observe(\.url) { [weak self] page, _ in MainActor.assumeIsolated { self?.address = page.url } },
        ]
        // Signed in but no channels yet: they come without him opening YouTube first.
        Task { await lookAtAccount(); if isSignedIn, channels.isEmpty { start() } }
    }

    func start() {
        if page.url == nil { goHome() }
        if !isSignedIn { Task { await account.prepare() } }
    }
    func goHome() { page.load(URLRequest(url: Self.home)) }
    func goBack() { page.goBack() }
    func watch(_ link: URL, at: Double) { allowed = link; skipsSignIn = true; go(link.absoluteString + "&t=\(Int(at))#otium") }

    func signIn() {
        Task {
            #if os(macOS)
            let problem = await account.signIn { NSWorkspace.shared.open($0) }
            if account.isIn || problem != nil { NSApp.activate() } // Back from the browser.
            #else
            let problem = await account.signIn { UIApplication.shared.open($0) }
            #endif
            if account.isIn { goHome() } else if let problem { failure = problem }
        }
    }

    /// Opens a playlist that only he can see and reads it from the page, down to its end.
    func read(_ list: URL) async -> VideoList? {
        guard isSignedIn, list.path() == "/playlist", reading == nil else { return nil }
        let limit = Task { try? await Task.sleep(for: .seconds(600)); if !Task.isCancelled { finish(nil) } }
        defer { limit.cancel() }
        return await withCheckedContinuation { reading = $0; go(list.absoluteString) }
    }

    func isSignedInForTests() { isInPage = true }

    private func finish(_ list: VideoList?) {
        reading?.resume(returning: list)
        reading = nil
    }

    private func mark() {
        guard let ids = try? JSONEncoder().encode(kept), let mine = try? JSONEncoder().encode(had) else { return }
        page.evaluateJavaScript("window.otiumPage?.keep(\(String(decoding: ids, as: UTF8.self)),\(String(decoding: mine, as: UTF8.self)))")
        guard let lists = try? JSONEncoder().encode(beingRead.compactMap { URLComponents(url: $0, resolvingAgainstBaseURL: false)?.queryItems?.first { $0.name == "list" }?.value }) else { return }
        page.evaluateJavaScript("window.otiumPage?.busy(\(String(decoding: lists, as: UTF8.self)))")
    }

    // MARK: His playlists on YouTube

    /// One of them, and whether the video is in it.
    struct Mark: Identifiable, Equatable { let id: String; let title: String; var isOn: Bool }

    /// The video he is putting in his playlists, while the sheet for that is open. The lists come from YouTube.
    struct Marking: Identifiable { let id: String; let title: String?; var lists: [Mark]?; var problem: String?; var isMaking = false }

    func mark(_ link: URL, title: String?) {
        guard let id = Links.videoID(link) else { return }
        marking = Marking(id: id, title: title)
        if isSignedIn { askLists() }
    }

    func askLists() {
        guard let now = marking else { return }
        marking?.problem = nil
        // Without a page yet, the first one asks again as it arrives.
        if page.url == nil { goHome() } else { page.evaluateJavaScript("window.otiumPage?.marks(\(quoted(now.id)))") }
    }

    /// Shown at once. YouTube says so if it did not take it, and then the truth is asked for.
    func put(_ one: Mark) {
        guard let now = marking, let at = now.lists?.firstIndex(where: { $0.id == one.id }) else { return }
        marking?.problem = nil
        marking?.lists?[at].isOn.toggle()
        agree()
        page.evaluateJavaScript("void window.otiumPage?.put(\(quoted(now.id)),\(quoted(one.id)),\(!one.isOn))")
    }

    func make(_ name: String) {
        let name = name.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let now = marking, !name.isEmpty else { return }
        marking?.problem = nil
        marking?.isMaking = true
        page.evaluateJavaScript("window.otiumPage?.make(\(quoted(now.id)),\(quoted(name)))")
    }

    private func quoted(_ text: String) -> String { (try? String(decoding: JSONEncoder().encode(text), as: UTF8.self)) ?? "''" }

    private func heard(marks: [String: Any]) {
        guard let now = marking, marks["id"] as? String == now.id else { return }
        marking?.isMaking = false
        if let lists = marks["lists"] as? [[String: Any]] {
            marking?.lists = lists.compactMap { one in
                guard let id = one["id"] as? String, let title = one["title"] as? String else { return nil }
                return Mark(id: id, title: title, isOn: one["on"] as? Bool ?? false)
            }
        } else { marking?.lists = nil }
        marking?.problem = marks["problem"] as? String
        agree()
    }

    // MARK: The video that plays

    struct Maker: Equatable { let id: String; let title: String; var isOn: Bool }
    /// What he thinks of the video that plays, and whether he follows who made it. YouTube says it, so `like` is nil until then.
    struct About: Equatable { let id: String; var like: String?; var maker: Maker?; var next: URL? }

    func look(at link: URL?) {
        let id = link.flatMap(Links.videoID)
        if id != about?.id { about = id.map { About(id: $0) }; wish = nil }
        if isSignedIn, about != nil, about?.like == nil { askAbout() }
    }

    /// What he clicked before YouTube said how things are. It is told as soon as YouTube has.
    private var wish: String?
    var like: String? { wish ?? about?.like }

    /// "Liked videos" in the sheet and the thumb are one thing.
    private func agree() {
        guard let like = about?.like, about?.id == marking?.id, let liked = marking?.lists?.first(where: { $0.id == "LL" }), liked.isOn != (like == "LIKE") else { return }
        about?.like = liked.isOn ? "LIKE" : "INDIFFERENT"
    }

    private func askAbout() {
        guard let id = about?.id else { return }
        if page.url == nil { goHome() } else { page.evaluateJavaScript("void window.otiumPage?.about(\(quoted(id)))") }
    }

    /// LIKE or DISLIKE. The same again takes it back.
    func rate(_ how: String) {
        guard let now = about else { return }
        let next = like == how ? "INDIFFERENT" : how
        guard now.like != nil else { wish = next; return askAbout() }
        about?.like = next
        page.evaluateJavaScript("void window.otiumPage?.rate(\(quoted(now.id)),\(quoted(next)))")
    }

    func follow() {
        guard let now = about, let maker = now.maker else { return }
        about?.maker?.isOn.toggle()
        if maker.isOn { channels.removeAll { $0.channelID == maker.id } }
        page.evaluateJavaScript("void window.otiumPage?.follow(\(quoted(now.id)),\(quoted(maker.id)),\(!maker.isOn),\(quoted(maker.title)))")
    }

    /// From the menu, without watching anything of theirs.
    func follow(_ channel: Channel, _ on: Bool) {
        channels.removeAll { $0.id == channel.id }
        if on { channels.append(channel) }
        if about?.maker?.id == channel.channelID { about?.maker?.isOn = on }
        page.evaluateJavaScript("void window.otiumPage?.follow('',\(quoted(channel.channelID)),\(on),\(quoted(channel.title)))")
    }

    /// The page speaks his language too.
    func speak() {
        guard page.url != nil, let words = try? JSONEncoder().encode(Tongue.shared.words) else { return }
        page.evaluateJavaScript("window.otiumPage?.speak(\(quoted(Tongue.shared.language)),\(String(decoding: words, as: UTF8.self)))")
    }

    private func heard(about said: [String: Any]) {
        // Asked twice, the second answer may be older than what he clicked since the first.
        guard let id = said["id"] as? String, id == about?.id, about?.like == nil || said["problem"] != nil else { return }
        let maker = (said["channel"] as? [String: Any]).flatMap { one in (one["id"] as? String).map { Maker(id: $0, title: one["title"] as? String ?? "", isOn: one["on"] as? Bool ?? false) } }
        about = About(id: id, like: said["like"] as? String, maker: maker, next: (said["next"] as? String).flatMap { Links.find(in: $0).first })
        let wanted = wish
        wish = nil
        if let problem = said["problem"] as? String { onSay(tr(problem)) } else if let wanted, let like = about?.like, wanted != like { rate(wanted == "INDIFFERENT" ? like : wanted) }
    }

    private func askPage(for what: String) { page.evaluateJavaScript("void window.otiumPage.\(what)()") }

    fileprivate func arrived() async {
        guard let url = page.url, url.host()?.hasSuffix("youtube.com") == true else { return }
        speak()
        mark()
        await introduce()
    }

    /// The page is given his pass and draws his own things with it.
    private func introduce(isStale: Bool = false) async {
        var pass = await account.access(isStale: isStale)
        // One failed request does not make him a stranger.
        for wait in 1...3 where pass == nil && account.isIn { try? await Task.sleep(for: .seconds(wait * 2)); pass = await account.access() }
        if pass == nil, account.isIn { return }
        if isStale { guard pass != nil else { return }; channelsAsked = .distantPast }
        _ = try? await page.evaluateJavaScript("window.otiumPage?.pass(\(pass.map { "'\($0)'" } ?? "null")); 0")
        if reading != nil { askPage(for: "read") }
        if pass != nil, marking != nil, marking?.lists == nil { askLists() }
        if pass != nil, about != nil, about?.like == nil { askAbout() }
        await lookAtAccount()
        if !isSignedIn {
            channels = []
            channelsAsked = .distantPast
        } else if channelsAsked.timeIntervalSinceNow < -3600 {
            channelsAsked = .now
            askPage(for: "channels")
        }
    }

    func signOut() {
        account.signOut()
        go(isInPage == true ? "https://www.youtube.com/logout" : Self.home.absoluteString)
    }
    func show(_ link: URL) { go(link.absoluteString) }
    private func go(_ address: String) { page.load(URLRequest(url: URL(string: address)!)) }

    private func lookAtAccount() async {
        isInPage = await page.configuration.websiteDataStore.httpCookieStore.allCookies().contains { $0.name == "LOGIN_INFO" && $0.domain.hasSuffix("youtube.com") }
    }

    func reload() {
        failure = nil
        if page.url == nil { goHome() } else { page.reload() }
    }

    /// What YouTube calls the page: "(3) Lectures - YouTube" is "Lectures".
    var pageName: String? {
        let name = (page.title ?? "").replacing(/^\(\d+\)\s*/, with: "").replacing(/\s-\sYouTube$/, with: "")
        return name.isEmpty || name == "YouTube" ? nil : name
    }

    /// The playlist on the screen, which can be saved whole.
    var list: URL? { address.flatMap { Links.find(in: $0.absoluteString).first }.flatMap { $0.path == "/playlist" ? $0 : nil } }

    fileprivate func heard(_ body: Any) {
        guard let body = body as? [String: Any] else { return }
        func link(_ name: String, in part: [String: Any]) -> URL? { (part[name] as? String).flatMap { Links.find(in: $0).first } }
        if body["stale"] as? Bool == true { Task { await introduce(isStale: true) } }
        let title = (body["title"] as? String).flatMap { $0.isEmpty ? nil : $0 }
        if let video = link("link", in: body) { onVideo(video, title, (body["after"] as? [[String: Any]] ?? []).compactMap { one in link("link", in: one).map { Film(link: $0, title: one["title"] as? String ?? "") } }) }
        if let said = body["say"] as? String { onSay(tr(said)) }
        if let video = link("keep", in: body) { onKeep(video, title) }
        if let list = link("list", in: body) { onList(list, title) }
        if let video = link("mark", in: body) { mark(video, title: title) }
        if let marks = body["marks"] as? [String: Any] { heard(marks: marks) }
        if let said = body["about"] as? [String: Any] { heard(about: said) }
        if let items = body["items"] as? [[String: Any]] {
            let entries = items.compactMap { item in link("link", in: item).map { ListEntry(link: $0, title: item["title"] as? String) } }
            finish(entries.isEmpty ? nil : VideoList(title: title, entries: entries))
        }
        if let found = body["channels"] as? [[String: Any]] {
            let now = found.compactMap { one -> Channel? in
                guard let link = link("link", in: one), let title = one["title"] as? String else { return nil }
                return Channel(link: link, title: title, picture: (one["picture"] as? String).flatMap(URL.init))
            }
            // Nothing found means that YouTube changed its page sooner than that he left every channel.
            if !now.isEmpty { channels = now }
        }
    }

    /// The page keeps whoever listens alive, so it gets this and not the whole browser.
    private final class Ear: NSObject, WKScriptMessageHandler {
        weak var owner: YouTube?
        init(_ owner: YouTube) { self.owner = owner }
        func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) { owner?.heard(message.body) }
    }
}

extension YouTube: WKNavigationDelegate, WKUIDelegate {
    public func webView(_ page: WKWebView, decidePolicyFor action: WKNavigationAction) async -> WKNavigationActionPolicy {
        guard action.targetFrame?.isMainFrame ?? true, let url = action.request.url, let host = url.host() else { return .allow }
        if let link = Links.find(in: url.absoluteString).first, !Links.isList(link) {
            if link == allowed, url.fragment() == "otium" { return .allow }
            onVideo(link, nil, [])
            return .cancel
        }
        // YouTube's own buttons for signing in lead to the same place as ours.
        if host == "accounts.google.com", isInPage != true {
            if !isSignedIn { signIn() }
            return .cancel
        }
        let ours = ["youtube.com", "google.com", "youtu.be"].contains { host == $0 || host.hasSuffix("." + $0) } || host.contains(".google.")
        if !ours, action.navigationType == .linkActivated { return .cancel }
        return .allow
    }

    public func webView(_ page: WKWebView, createWebViewWith settings: WKWebViewConfiguration, for action: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        page.load(action.request)
        return nil
    }

    public func webView(_ page: WKWebView, didStartProvisionalNavigation navigation: WKNavigation!) { failure = nil }

    public func webView(_ page: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: any Error) {
        // A video handed to the player also ends a navigation; that is not a failure.
        let code = (error as NSError).code
        if code != NSURLErrorCancelled, code != 102 { failure = code == NSURLErrorNotConnectedToInternet ? "No connection." : error.localizedDescription }
    }

    public func webView(_ page: WKWebView, didFinish navigation: WKNavigation!) { Task { await arrived() } }

    public func webViewWebContentProcessDidTerminate(_ page: WKWebView) { page.reload() }
}

struct YouTubeView: View {
    let store: Store
    let player: Player
    let youTube: YouTube
    /// Opens the menu at the left, on a screen too narrow for the sidebar.
    let openMenu: (() -> Void)?
    @State private var isAdding = false

    var body: some View {
        PageView(page: youTube.page)
            .ignoresSafeArea(edges: .bottom)
            .overlay(alignment: .top) {
                if youTube.isLoading {
                    GeometryReader { box in Rectangle().fill(Look.accent).frame(width: box.size.width * youTube.progress, height: 2) }.frame(height: 2)
                }
            }
            .overlay { trouble }
            .task(id: youTube.failure) {
                // It loads by itself once there is a connection again. The first answer is how things are now.
                guard youTube.failure != nil else { return }
                var wasGone = false
                for await path in NWPathMonitor() {
                    if path.status != .satisfied { wasGone = true } else if wasGone { return youTube.reload() }
                }
            }
            .overlay { if youTube.isWelcoming { Welcome(youTube: youTube).transition(.opacity) } }
            .animation(Look.spring, value: youTube.isWelcoming)
            #if os(iOS)
            // The page says YouTube itself.
            .navigationTitle("")
            .navigationBarTitleDisplayMode(.inline)
            #else
            .navigationTitle("YouTube")
            #endif
            .toolbar { buttons }
            .sheet(isPresented: $isAdding, onDismiss: store.endChoosing) { AddView(store: store) }
            .onAppear {
                youTube.onVideo = { player.watch($0, title: $1, after: $2) }
                youTube.onKeep = { store.turn($0, title: $1) }
                youTube.onList = { store.add($0.absoluteString, title: $1); isAdding = true }
                youTube.start()
            }
            .onChange(of: beingRead, initial: true) { youTube.beingRead = $1 }
            .onChange(of: store.picked.compactMap(\.link), initial: true) { youTube.kept = $1.compactMap(Links.videoID) }
            .onChange(of: had, initial: true) { youTube.had = $1.compactMap(Links.videoID) }
    }

    private var beingRead: [URL] { store.readings.filter(\.isRunning).map(\.link) }
    private var had: [URL] { store.library.filter { $0.file != nil || $0.isUnfinished }.compactMap(\.link) }

    @ViewBuilder private var trouble: some View {
        if let failure = youTube.failure {
            VStack(spacing: Look.edge) {
                Text(tr(failure)).font(Look.headline)
                Button(tr("Try Again")) { youTube.reload() }.buttonStyle(.glass)
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity).background(Look.paper)
        }
    }

    @ToolbarContentBuilder private var buttons: some ToolbarContent {
        ToolbarItemGroup(placement: .navigation) {
            if let openMenu { Button(tr("Your YouTube"), systemImage: "line.3.horizontal", action: openMenu).tint(Look.ink) }
            Button(tr("Back"), systemImage: "chevron.left") { youTube.goBack() }.disabled(!youTube.canGoBack).tint(Look.ink)
            if openMenu == nil { Button(tr("Home"), systemImage: "house") { youTube.goHome() }.tint(Look.ink) }
        }
        if !youTube.isSignedIn, !youTube.isWelcoming {
            ToolbarItem(placement: .primaryAction) {
                Button(tr("Sign In to YouTube"), systemImage: "person.crop.circle") { youTube.signIn() }.tint(Look.ink)
            }
        }
        if let list = youTube.list {
            ToolbarItem(placement: .primaryAction) {
                Button(tr("Save All")) { store.add(list.absoluteString, title: youTube.pageName); isAdding = true }.help(tr("Save everything on this page"))
            }
        }
        if !store.picked.isEmpty {
            ToolbarItem(placement: .primaryAction) {
                Button { isAdding = true } label: { Text(tr("Save {}", store.picked.count)).monospacedDigit().foregroundStyle(Look.onAccent) }
                    .buttonStyle(.glassProminent).help(tr("Choose video or sound, then save"))
            }
        }
    }
}

#if os(macOS)
private struct PageView: NSViewRepresentable {
    let page: WKWebView
    func makeNSView(context: Context) -> WKWebView { page }
    func updateNSView(_ view: WKWebView, context: Context) {}
}
#else
private struct PageView: UIViewRepresentable {
    let page: WKWebView
    func makeUIView(context: Context) -> WKWebView { page }
    func updateUIView(_ view: WKWebView, context: Context) {}
}
#endif
