import Foundation

public enum Repeat: String, Codable, Sendable, CaseIterable { case off, all, one }

/// What plays, and what plays next. Holds no player.
public struct Queue: Codable, Equatable, Sendable {
    public private(set) var now: Item.ID?
    public var `repeat`: Repeat = .off
    public private(set) var isShuffled = false
    private var seen: [Item.ID] = []
    private var order: [Item.ID] = []

    public init() {}

    public var items: [Item.ID] { order }

    public mutating func play(_ id: Item.ID, among items: [Item.ID]) {
        seen = items
        now = id
        arrange()
    }

    public mutating func shuffle(_ on: Bool) {
        isShuffled = on
        arrange()
    }

    /// Items deleted from the list leave the queue; the rest keeps its order.
    public mutating func keep(_ exists: (Item.ID) -> Bool) {
        seen.removeAll { !exists($0) }
        order.removeAll { !exists($0) }
        if let id = now, !exists(id) { now = nil }
    }

    public mutating func clear() {
        now = nil
        seen = []
        order = []
    }

    private mutating func arrange() {
        guard isShuffled, let now else { order = seen; return }
        order = [now] + seen.filter { $0 != now }.shuffled()
    }

    /// `auto` is the end of an item. Repeating one ends only when he presses next.
    public func next(auto: Bool) -> Item.ID? {
        if auto, `repeat` == .one { return now }
        return step(1)
    }

    public func previous() -> Item.ID? { step(-1) }

    public mutating func move(to id: Item.ID) { now = id }

    /// Puts these right after what plays now, wherever they were before.
    public mutating func next(_ ids: [Item.ID]) {
        let new = ids.filter { $0 != now }
        func put(in list: inout [Item.ID]) {
            list.removeAll { new.contains($0) }
            list.insert(contentsOf: new, at: now.flatMap(list.firstIndex).map { $0 + 1 } ?? 0)
        }
        put(in: &seen)
        put(in: &order)
    }

    private func step(_ by: Int) -> Item.ID? {
        // A video watched from YouTube is in no list; what he put after it still follows.
        guard let now else { return by > 0 ? order.first : nil }
        guard let at = order.firstIndex(of: now) else { return nil }
        let to = at + by
        if order.indices.contains(to) { return order[to] }
        return `repeat` == .off ? nil : (by > 0 ? order.first : order.last)
    }
}
