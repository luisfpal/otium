import SwiftUI

/// His YouTube, through a browser where he is already signed in: he picks the account there and allows it, as on a television. No password comes near the app.
@MainActor @Observable final class Account {
    private struct Pass: Codable { var client, secret, refresh, access: String; var until: Date }
    private struct Answer: Decodable { var device_code, user_code, access_token, refresh_token, error: String?; var interval, expires_in: Double? }
    private struct Trouble: Error {}

    private var pass: Pass?
    @ObservationIgnored private let place: URL?
    private(set) var isAsking = false
    @ObservationIgnored private var name: (String, String)?
    @ObservationIgnored private var waiting: URL?
    @ObservationIgnored private var renewing: Task<String?, Never>?
    var isIn: Bool { pass != nil }

    /// A file only he can read, as a browser keeps its cookies. The keychain would ask for his Mac's password after every update of an app without a paid signature.
    init(place: URL? = nil) {
        self.place = place
        pass = place.flatMap { try? Data(contentsOf: $0) }.flatMap { try? JSONDecoder().decode(Pass.self, from: $0) }
    }

    private func keep(_ next: Pass?) {
        pass = next
        guard let place else { return }
        guard let next, let data = try? JSONEncoder().encode(next) else { try? FileManager.default.removeItem(at: place); return }
        try? FileManager.default.createDirectory(at: place.deletingLastPathComponent(), withIntermediateDirectories: true)
        FileManager.default.createFile(atPath: place.path, contents: data, attributes: [.posixPermissions: 0o600])
    }

    private func post(_ path: String, _ form: [String: String]) async throws -> Answer {
        var ask = URLRequest(url: URL(string: "https://oauth2.googleapis.com/\(path)")!), body = URLComponents()
        body.queryItems = form.map { URLQueryItem(name: $0, value: $1) }
        ask.httpMethod = "POST"
        ask.setValue("application/x-www-form-urlencoded", forHTTPHeaderField: "Content-Type")
        ask.httpBody = body.percentEncodedQuery?.replacing("+", with: "%2B").data(using: .utf8)
        return try JSONDecoder().decode(Answer.self, from: try await URLSession.shared.data(for: ask).0)
    }

    /// The name that YouTube's page for televisions gives itself to Google, read from that page so that it is never an old one.
    private func client() async throws -> (String, String) {
        if let name { return name }
        var ask = URLRequest(url: URL(string: "https://www.youtube.com/tv")!)
        ask.setValue("Mozilla/5.0 (ChromiumStylePlatform) Cobalt/Version", forHTTPHeaderField: "User-Agent")
        let page = String(decoding: try await URLSession.shared.data(for: ask).0, as: UTF8.self)
        guard let path = page.firstMatch(of: /<script\s+id="base-js"\s+src="([^"]+)"/)?.1, let link = URL(string: String(path), relativeTo: ask.url) else { throw Trouble() }
        let script = String(decoding: try await URLSession.shared.data(from: link).0, as: UTF8.self)
        guard let found = script.firstMatch(of: /clientId:"([^"]+)",[^"]*?:"([^"]+)"/) else { throw Trouble() }
        name = (String(found.1), String(found.2))
        return name!
    }

    /// Asks for the name before he clicks, so that the browser opens at once.
    func prepare() async { if !isIn { _ = try? await client() } }

    /// Nil when it went well or he said no, else what to tell him.
    /// A second click while Google still waits opens the same page again.
    func signIn(open: (URL) -> Void) async -> String? {
        guard !isAsking else {
            if let waiting { open(waiting) }
            return nil
        }
        isAsking = true
        defer { isAsking = false; waiting = nil }
        guard let (client, secret) = try? await client(),
              let asked = try? await post("device/code", ["client_id": client, "scope": "http://gdata.youtube.com https://www.googleapis.com/auth/youtube-paid-content"]),
              let device = asked.device_code, let code = asked.user_code else { return tr("The sign-in could not start.") }
        let page = URL(string: "https://www.google.com/device?user_code=\(code)")!
        waiting = page
        open(page)
        let end = Date(timeIntervalSinceNow: asked.expires_in ?? 1800)
        while Date.now < end {
            try? await Task.sleep(for: .seconds(asked.interval ?? 5))
            guard let got = try? await post("token", ["client_id": client, "client_secret": secret, "device_code": device, "grant_type": "urn:ietf:params:oauth:grant-type:device_code"]) else { continue }
            if let access = got.access_token, let refresh = got.refresh_token {
                keep(Pass(client: client, secret: secret, refresh: refresh, access: access, until: Date(timeIntervalSinceNow: got.expires_in ?? 3600)))
                return nil
            }
            if got.error == "access_denied" { return nil }
            if got.error != "authorization_pending", got.error != "slow_down" { break }
        }
        return tr("Google did not finish the sign-in.")
    }

    /// What the page shows his things with. It lasts some hours, and is renewed here without him.
    func access(isStale: Bool = false) async -> String? {
        guard let had = pass else { return nil }
        if !isStale, had.until.timeIntervalSinceNow > 300 { return had.access }
        if let renewing { return await renewing.value }
        let task = Task { () -> String? in
            guard let got = try? await post("token", ["client_id": had.client, "client_secret": had.secret, "refresh_token": had.refresh, "grant_type": "refresh_token"]) else { return nil } // No connection: he stays signed in.
            if let access = got.access_token {
                keep(Pass(client: had.client, secret: had.secret, refresh: had.refresh, access: access, until: Date(timeIntervalSinceNow: got.expires_in ?? 3600)))
            } else if got.error == "invalid_grant" { keep(nil) } // He took the permission back.
            return got.access_token
        }
        renewing = task
        defer { renewing = nil }
        return await task.value
    }

    /// Only this device forgets him. Telling Google to take the permission back could sign out his other devices too.
    func signOut() { keep(nil) }
}
