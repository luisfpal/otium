import SwiftUI

/// Every measure and colour in the app.
enum Look {
    static let gap: CGFloat = 12
    static let edge: CGFloat = 16
    static let corner: CGFloat = 8
    static let bigCorner: CGFloat = 16
    static let ring: CGFloat = 2.5
    static let spring = Animation.spring(response: 0.35, dampingFraction: 1)
    static let overPicture = Color.black.opacity(0.7)
    static let faint = Color.white.opacity(0.6)

    #if os(macOS)
    static let cover = CGSize(width: 96, height: 54)
    static let control: CGFloat = 28
    static let title = Font.system(size: 13, weight: .medium)
    static let detail = Font.system(size: 11).monospacedDigit()
    static let badge = Font.system(size: 10, weight: .medium).monospacedDigit()
    static let headline = Font.system(size: 17, weight: .semibold)
    static let menu = Font.system(size: 13)
    static let menuHeading = Font.system(size: 11, weight: .semibold)
    static let sidebar: CGFloat = 220
    static let menuRow: CGFloat = 28
    static let menuIcon: CGFloat = 18
    static let menuGap: CGFloat = 7
    static let menuInset: CGFloat = 8
    #else
    static let cover = CGSize(width: 112, height: 63)
    static let control: CGFloat = 44
    static let title = Font.system(.callout, weight: .medium)
    static let detail = Font.system(.footnote).monospacedDigit()
    static let badge = Font.system(.caption2, weight: .medium).monospacedDigit()
    static let headline = Font.system(.title3, weight: .semibold)
    static let menu = Font.system(.body)
    static let menuHeading = Font.system(.subheadline, weight: .semibold)
    static let menuRow: CGFloat = 44
    static let menuIcon: CGFloat = 26
    static let menuGap: CGFloat = 14
    static let menuInset: CGFloat = 12
    #endif

    // Warm paper, ink and clay.
    static let accent = Color(accentTone)
    static let onAccent = Color(tone(light: 0xFFFFFF, dark: 0x2A1408))
    static let paper = Color(paperTone)
    static let ink = Color(tone(light: 0x171513, dark: 0xEEE9DF))
    static let muted = Color(tone(light: 0x615B52, dark: 0xA69F93))
    static let fill = Color(tone(light: 0xE6E0D5, dark: 0x2B2926))
    static let accentTone = tone(light: 0x94441F, dark: 0xE5A076)
    static let paperTone = tone(light: 0xFAF8F4, dark: 0x121110)

    #if os(macOS)
    typealias Tone = NSColor
    private static func tone(light: Int, dark: Int) -> Tone {
        Tone(name: nil) { plain($0.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua ? dark : light) }
    }
    #else
    typealias Tone = UIColor
    private static func tone(light: Int, dark: Int) -> Tone { Tone { plain($0.userInterfaceStyle == .dark ? dark : light) } }
    #endif

    private static func plain(_ rgb: Int) -> Tone {
        func part(_ shift: Int) -> CGFloat { CGFloat(rgb >> shift & 0xFF) / 255 }
        return Tone(red: part(16), green: part(8), blue: part(0), alpha: 1)
    }

    static func clock(_ seconds: Double) -> String {
        let whole = Int(max(0, seconds.isFinite ? seconds : 0).rounded(.down))
        return Duration.seconds(whole).formatted(whole >= 3600 ? .time(pattern: .hourMinuteSecond) : .time(pattern: .minuteSecond))
    }
}

extension View {
    /// A screen in the app's own colours and not the system's black and white.
    func onPaper() -> some View {
        scrollContentBackground(.hidden).foregroundStyle(Look.ink, Look.muted).background { Look.paper.ignoresSafeArea() }
    }
}

/// Gives under the finger.
struct Press: ButtonStyle {
    func makeBody(configuration: Configuration) -> some View {
        configuration.label
            .scaleEffect(configuration.isPressed ? 0.92 : 1)
            .opacity(configuration.isPressed ? 0.7 : 1)
            .animation(.spring(response: 0.25, dampingFraction: 0.8), value: configuration.isPressed)
    }
}

/// An icon with a full touch area and a name for those who cannot see it.
struct IconButton: View {
    let name: String
    let symbol: String
    var size: CGFloat = 17
    var on = false
    let action: () -> Void

    var body: some View {
        Button(action: action) {
            Image(systemName: symbol).font(.system(size: size, weight: .medium)).foregroundStyle(on ? AnyShapeStyle(Look.accent) : AnyShapeStyle(.primary))
                .frame(minWidth: 44, minHeight: 44).contentShape(.rect)
                .contentTransition(.symbolEffect(.replace))
        }
        .buttonStyle(Press())
        .accessibilityLabel(name)
        .help(name)
    }
}
