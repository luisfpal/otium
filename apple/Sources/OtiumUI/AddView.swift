import OtiumCore
import SwiftUI

/// Many links at once: paste, choose picture or sound, get them all.
struct AddView: View {
    let store: Store
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        #if os(macOS)
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                Text(title).font(Look.headline).monospacedDigit()
                Spacer()
                if store.ready.count > 1 { IconButton(name: tr("Leave out all"), symbol: "trash", size: 14) { leaveOutAll() } }
                IconButton(name: tr("Close"), symbol: "xmark", size: 14) { dismiss() }.keyboardShortcut(.cancelAction)
            }
            .padding(.leading, Look.edge).padding(.trailing, 4).padding(.top, 4)
            content.frame(maxHeight: .infinity)
            if !store.ready.isEmpty { Divider(); actions }
        }
        .frame(width: 480, height: 560)
        .onPaper()
        .tint(Look.accent)
        #else
        NavigationStack {
            content
                .onPaper()
                .safeAreaBar(edge: .bottom, spacing: 0) { if !store.ready.isEmpty { actions } }
                .navigationTitle(title)
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .cancellationAction) { Button(tr("Close"), systemImage: "xmark") { dismiss() }.tint(Look.ink) }
                    if store.ready.count > 1 { ToolbarItem { Button(tr("Leave Out All"), systemImage: "trash") { leaveOutAll() }.tint(Look.ink) } }
                    if !store.ready.isEmpty { ToolbarItem(placement: .primaryAction) { paste.labelStyle(.iconOnly) }.sharedBackgroundVisibility(.hidden) }
                }
        }
        .presentationDragIndicator(.visible)
        .tint(Look.accent)
        #endif
    }

    private var title: String { store.ready.isEmpty ? tr("YouTube Links") : tr("{} to Save", store.ready.count) }

    @ViewBuilder private var content: some View {
        if store.ready.isEmpty && shown.isEmpty { empty } else { list }
    }

    /// A playlist that was read well speaks through its videos.
    private var shown: [Reading] { store.readings.filter { if case .found = $0.result { false } else { true } } }

    private func leaveOutAll() {
        store.remove(Set(store.ready.map(\.id)))
        dismiss()
    }

    private var paste: some View {
        PasteButton(payloadType: String.self) { texts in
            Task { @MainActor in store.add(texts.joined(separator: "\n")) }
        }
        .buttonBorderShape(.capsule)
    }

    private var empty: some View {
        VStack(spacing: Look.edge) {
            Text(tr("Copy one link, many links or a playlist")).font(Look.headline).multilineTextAlignment(.center)
            paste.controlSize(.large)
        }
        .padding(Look.edge)
        .frame(maxWidth: .infinity, maxHeight: .infinity)
    }

    private var list: some View {
        List {
            ForEach(shown) { ReadingRow(reading: $0) { store.read($0) }.listRowSeparator(.hidden) }
            ForEach(store.ready) { item in
                HStack(spacing: Look.gap) {
                    Cover(item, store.covers).frame(width: Look.cover.width, height: Look.cover.height).clipShape(.rect(cornerRadius: Look.corner, style: .continuous))
                    VStack(alignment: .leading, spacing: 3) {
                        Text(item.title ?? item.link?.absoluteString ?? "").font(Look.title).lineLimit(2)
                        if let channel = item.channel { Text(channel).font(Look.detail).foregroundStyle(.secondary).lineLimit(1) }
                    }
                    Spacer(minLength: 0)
                    Menu {
                        FormatPicker(formats: store.shared.formats, chosen: store.shared.format(item.formatID)) { store.choose($0, for: item.id) }
                        Button(tr("Leave Out"), systemImage: "minus.circle") { store.remove([item.id]) }
                    } label: {
                        HStack(spacing: 6) {
                            Image(systemName: item.kind == .video ? "film" : "waveform")
                            Text(store.shared.format(item.formatID).label)
                            Image(systemName: "chevron.up.chevron.down").imageScale(.small).foregroundStyle(.tertiary)
                        }
                        .font(Look.detail).padding(.horizontal, 10).frame(minHeight: Look.control).background(Look.fill, in: .capsule)
                    }
                    .menuStyle(.button).buttonStyle(.plain).fixedSize()
                    .accessibilityLabel(tr("Format of this one") + ", \(store.shared.format(item.formatID).label)")
                }
                .listRowSeparator(.hidden)
                .swipeActions { Button(tr("Leave Out"), systemImage: "minus.circle", role: .destructive) { store.remove([item.id]) } }
                .contextMenu { Button(tr("Leave Out"), systemImage: "minus.circle") { store.remove([item.id]) } }
            }
        }
        .listStyle(.plain)
        .animation(Look.spring, value: store.ready.map(\.id))
    }

    private var actions: some View {
        HStack(spacing: Look.gap) {
            Picker(tr("Save as"), selection: Binding { store.kind } set: { store.choose($0) }) {
                Text(tr("Video")).tag(Format.Kind.video)
                Text(tr("Sound")).tag(Format.Kind.audio)
            }
            .pickerStyle(.segmented).labelsHidden().fixedSize()
            Menu(store.format.label) {
                FormatPicker(formats: store.shared.formats(of: store.kind), chosen: store.format) { store.choose($0) }
            }
            .fixedSize()
            Spacer(minLength: 0)
            #if os(macOS)
            paste.labelStyle(.iconOnly).tint(.secondary).help(tr("Paste more links"))
            #endif
            Button {
                store.downloadReady()
                dismiss()
            } label: {
                Text(store.ready.count == 1 ? tr("Save") : tr("Save {}", store.ready.count)).monospacedDigit().fontWeight(.semibold).foregroundStyle(Look.onAccent)
            }
            .buttonStyle(.glassProminent).controlSize(.large).keyboardShortcut(.defaultAction).disabled(store.readings.contains(where: \.isRunning))
        }
        .padding(Look.edge)
    }
}

private struct ReadingRow: View {
    let reading: Reading
    let again: (URL) -> Void

    var body: some View {
        HStack(spacing: Look.gap) {
            Group {
                switch reading.result {
                case nil: ProgressView().controlSize(.small)
                case .failed: Image(systemName: "exclamationmark.triangle").foregroundStyle(.secondary)
                default: Image(systemName: "checkmark").foregroundStyle(Look.accent)
                }
            }
            .frame(width: Look.cover.width, height: Look.cover.height).background(Look.fill, in: .rect(cornerRadius: Look.corner, style: .continuous))
            VStack(alignment: .leading, spacing: 3) {
                Text(reading.title ?? tr("Playlist")).font(Look.title).lineLimit(2)
                Text(words).font(Look.detail).foregroundStyle(.secondary)
            }
            Spacer(minLength: 0)
            if case .failed = reading.result { Button(tr("Try Again")) { again(reading.link) }.buttonStyle(.bordered).buttonBorderShape(.capsule) }
        }
    }

    private var words: String {
        switch reading.result {
        case nil: tr("Finding its videos")
        case .failed(let why): tr(why)
        default: tr("You already have all of it")
        }
    }
}

struct FormatPicker: View {
    let formats: [Format]
    let chosen: Format
    let choose: (Format) -> Void

    var body: some View {
        Picker(tr("Quality"), selection: Binding { chosen } set: { choose($0) }) {
            ForEach(Format.Kind.allCases, id: \.self) { kind in
                let some = formats.filter { $0.kind == kind }
                if !some.isEmpty { Section(kind == .video ? tr("Video") : tr("Only sound")) { ForEach(some) { Text($0.label).tag($0) } } }
            }
        }
        .pickerStyle(.inline)
        .labelsHidden()
    }
}
