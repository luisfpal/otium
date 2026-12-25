import OtiumCore
@testable import OtiumUI
import UIKit
import XCTest

/// Reading a playlist from YouTube's page, which is how the private ones come in.
@MainActor final class PageTests: XCTestCase {
    override func setUpWithError() throws {
        try XCTSkipUnless(ProcessInfo.processInfo.environment["OTIUM_LIVE"] == "1", "asks YouTube for real videos")
    }

    func testReadsAPlaylistFromThePageToItsEnd() async throws {
        let script = try String(contentsOf: Bundle.main.resourceURL!.appending(path: "shared/youtube.js"), encoding: .utf8)
        let youTube = YouTube(script: script)
        let window = try XCTUnwrap(UIApplication.shared.connectedScenes.compactMap { ($0 as? UIWindowScene)?.windows.first }.first)
        youTube.page.frame = window.bounds
        window.addSubview(youTube.page)
        defer { youTube.page.removeFromSuperview() }
        youTube.isSignedInForTests()
        // Every video of a channel: more than YouTube shows at once.
        let found = await youTube.read(URL(string: "https://www.youtube.com/playlist?list=UUYO_jab_esuFRV4b17AJtAw")!)
        let list = try XCTUnwrap(found)
        XCTAssertGreaterThan(list.entries.count, 200)
        XCTAssertTrue(list.entries.allSatisfy { $0.title?.isEmpty == false })
        XCTAssertEqual(list.title, "Uploads from 3Blue1Brown")
    }
}
