import Foundation

extension String {
  func mentions(_ piece: String) -> Bool {
    let text = fold(self), piece = fold(piece)
    guard !piece.isEmpty else { return false }
    func isInsideAWord(_ character: Character?) -> Bool { character.map { $0.isLetter || $0.isNumber } ?? false }
    var rest = text[...]
    while let place = rest.range(of: piece) {
      if !isInsideAWord(text[..<place.lowerBound].last), !isInsideAWord(text[place.upperBound...].first) { return true }
      rest = text[text.index(after: place.lowerBound)...]
    }
    return false
  }
}

extension Snapshot {
  func mention(of texts: [String]) -> (text: String, label: String)? {
    for item in elements {
      for text in texts {
        if item.label.mentions(text) { return (text, item.label) }
        if item.value.mentions(text) { return (text, item.value) }
      }
    }
    return nil
  }
}

extension Snapshot {
  func numbersThatChanged(since other: Snapshot) -> [String]? {
    func named(_ item: ScreenElement) -> [String] { [item.role, item.label.filter { !$0.isNumber }, item.value.filter { !$0.isNumber }] }
    guard appID == other.appID, windowTitle.filter({ !$0.isNumber }) == other.windowTitle.filter({ !$0.isNumber }), elements.count == other.elements.count else { return nil }
    var names: [String] = []
    for (item, before) in zip(elements, other.elements) where item.label != before.label || item.value != before.value {
      guard named(item) == named(before) else { return nil }
      names.append(named(item).joined(separator: "\n"))
    }
    return names
  }
}

struct Clocks {
  private var ticking: Set<String> = [], steady: Set<String> = []
  private static let mostAtOnce = 2
  private static let longestTick = Duration.milliseconds(1100), pause = Duration.milliseconds(100)

  mutating func settle(_ screen: Snapshot, since before: Snapshot, look: () async throws -> Snapshot) async throws -> (screen: Snapshot, isStill: Bool) {
    if screen.looksLike(before) { return (screen, true) }
    guard let changed = screen.numbersThatChanged(since: before).map(Set.init), !changed.isEmpty else { return (screen, screen.numbersThatChanged(since: before) != nil) }
    if changed.isSubset(of: ticking) { return (screen, true) }
    guard changed.isDisjoint(with: steady), screen.numbersThatChanged(since: before)?.count ?? 0 <= Self.mostAtOnce else { return (screen, false) }
    let start = ContinuousClock.now
    while .now - start < Self.longestTick {
      try await Task.sleep(for: Self.pause)
      let now = try await look()
      guard let alone = now.numbersThatChanged(since: screen) else { return (now, false) }
      ticking.formUnion(alone)
      if changed.isSubset(of: ticking) { return (now, true) }
    }
    steady.formUnion(changed.subtracting(ticking))
    return (screen, false)
  }
}

struct Listing {
  private let appID: String, windowTitle: String
  private(set) var rows: [ScreenElement] = []
  private var fixed: Set<String> = [], names: Set<String> = [], places: [String: Int] = [:]
  private static let fewestMarks = 2, shortestEdge = 3

  init(_ pages: [Snapshot], _ direction: ScrollDirection) {
    (appID, windowTitle) = (pages[0].appID, pages[0].windowTitle)
    add(pages, direction)
  }

  mutating func add(_ pages: [Snapshot], _ direction: ScrollDirection) {
    let edges = Self.edges(of: pages)
    fixed.formUnion(edges)
    rows.removeAll { fixed.contains($0.name) }
    (places, names) = (Self.places(of: rows), Set(rows.map(\.name)))
    var last = shift(of: pages[0]).map { ($0, items(of: pages[0]).count) }
    for page in pages.map(items) {
      let nearby = last.map { direction == .down ? $0.0...($0.0 + $0.1) : ($0.0 - page.count)...$0.0 }
      let shift = place(of: page, within: nearby)?.shift ?? nearby.map { direction == .down ? $0.upperBound : $0.lowerBound } ?? 0
      let above = max(0, -shift), below = max(0, page.count + shift - rows.count)
      rows = page.prefix(above) + rows + page.suffix(below)
      places = Self.places(of: rows)
      last = (shift + above, page.count)
    }
    names = Set(rows.map(\.name))
  }

  func shift(of screen: Snapshot) -> Int? {
    guard appID == screen.appID, windowTitle == screen.windowTitle, screen.names.subtracting(names).subtracting(fixed).count < Snapshot.otherContent,
          let best = place(of: items(of: screen)), best.marks >= Self.fewestMarks else { return nil }
    return best.shift
  }

  func index(of item: ScreenElement, on screen: Snapshot) -> Int? {
    let items = items(of: screen)
    guard let shift = shift(of: screen), let place = items.firstIndex(of: item), rows.indices.contains(place + shift) else { return nil }
    let around = (place - 1...place + 1).filter { items.indices.contains($0) && rows.indices.contains($0 + shift) }
    return around.allSatisfy { items[$0].name == rows[$0 + shift].name } ? place + shift : nil
  }

  func way(from screen: Snapshot, to goal: Int) -> ScrollDirection? {
    guard let shift = shift(of: screen) else { return nil }
    let items = items(of: screen), nearby = shift - items.count...shift + items.count
    let shown = Self.places(of: items).compactMap { name, place in places[name].flatMap { nearby.contains($0 - place) ? $0 : nil } }
    guard let first = shown.min(), let last = shown.max() else { return nil }
    return goal < first ? .up : goal > last ? .down : nil
  }

  private func items(of screen: Snapshot) -> [ScreenElement] { screen.elements.filter { !$0.label.isEmpty && !fixed.contains($0.name) } }

  private static func places(of items: [ScreenElement]) -> [String: Int] {
    var places: [String: Int] = [:], repeated: Set<String> = []
    for (place, item) in items.enumerated() where places.updateValue(place, forKey: item.name) != nil { repeated.insert(item.name) }
    return places.filter { !repeated.contains($0.key) }
  }

  private func place(of page: [ScreenElement], within nearby: ClosedRange<Int>? = nil) -> (shift: Int, marks: Int)? {
    var marks: [Int: Int] = [:]
    for (name, place) in Self.places(of: page) {
      guard let row = places[name], nearby?.contains(row - place) ?? true else { continue }
      marks[row - place, default: 0] += 1
    }
    let fits = marks.map { (shift: $0.key, marks: $0.value, likeness: likeness(of: page, at: $0.key)) }
    return fits.filter { $0.likeness > 0 }.max { ($0.likeness, $0.shift) < ($1.likeness, $1.shift) }.map { ($0.shift, $0.marks) }
  }

  private func likeness(of page: [ScreenElement], at shift: Int) -> Int {
    page.indices.filter { rows.indices.contains($0 + shift) }.reduce(0) { $0 + (page[$1].name == rows[$1 + shift].name ? 1 : -1) }
  }

  private static func edges(of pages: [Snapshot]) -> Set<String> {
    let names = pages.map { $0.elements.map(\.name) }, backwards = names.map { Array($0.reversed()) }
    guard names.contains(where: { $0 != names[0] }) else { return [] }
    return Set(names[0].prefix(edge(of: names)) + backwards[0].prefix(edge(of: backwards)))
  }

  private static func edge(of pages: [[String]]) -> Int {
    let same = (0..<(pages.map(\.count).min() ?? 0)).map { place in pages.allSatisfy { $0[place] == pages[0][place] } }
    var end = same.prefix { $0 }.count
    while end < same.count {
      let run = same[(end + 1)...].prefix { $0 }.count
      if run < shortestEdge { break }
      end += 1 + run
    }
    return end
  }
}

extension [Listing] {
  mutating func remember(_ pages: [Snapshot], _ direction: ScrollDirection) {
    guard direction == .down || direction == .up else { return }
    if let known = lastIndex(where: { $0.shift(of: pages[0]) != nil }) { self[known].add(pages, direction) } else { append(Listing(pages, direction)) }
  }
}

struct Bearing {
  let list: Listing, goal: Int?, isShared: Bool

  func way(from screen: Snapshot) -> ScrollDirection? { goal.flatMap { list.way(from: screen, to: $0) } }

  func isAnother(_ item: ScreenElement, on screen: Snapshot) -> Bool { isShared && list.shift(of: screen) != nil && (goal == nil || list.index(of: item, on: screen) != goal) }
}

struct Trail {
  private(set) var isFull = false
  private var pages: [[ScreenElement]]
  private var lines: [[String]]
  private var size: Int
  private let isUpward: Bool
  private let isWhole: Bool
  private static let room = Snapshot.longestMemory * 3 / 4
  private static let shortestRun = 8

  init(_ direction: ScrollDirection, from first: Snapshot, isWhole: Bool) {
    (isUpward, self.isWhole) = (direction == .up, isWhole)
    pages = [direction == .up ? first.elements.reversed() : first.elements]
    lines = [pages[0].map(first.plainLine)]
    size = lines[0].map(\.count).reduce(0, +)
  }

  mutating func add(_ next: Snapshot) {
    let page = isUpward ? next.elements.reversed() : next.elements, written = page.map(next.plainLine), known = Set(lines[lines.count - 1])
    pages.append(page)
    lines.append(written)
    size += written.filter { !known.contains($0) }.map(\.count).reduce(0, +)
    isFull = size >= Self.room
  }

  func rows(without known: [Snapshot] = []) -> [ScreenElement] {
    let head = zip(lines, lines.dropFirst()).map { Self.shared($0, $1) }.min() ?? 0
    let tail = min(zip(lines, lines.dropFirst()).map { Self.shared($0.reversed(), $1.reversed()) }.min() ?? 0, (lines.map(\.count).min() ?? 0) - head)
    var passed = zip(pages[0], lines[0]).prefix(head).map(\.self)
    for (index, next) in lines.enumerated().dropFirst() {
      let old = zip(pages[index - 1], lines[index - 1]).map(\.self), middle = lines[index - 1][head..<(old.count - tail)], other = next[head..<(next.count - tail)]
      let overlap = (0...min(middle.count, other.count)).last { middle.suffix($0) == other.prefix($0) } ?? 0
      passed += old[head..<(overlap == 0 ? old.count : old.count - tail - overlap)]
    }
    if !isWhole {
      var room = Self.room
      passed = passed.reversed().prefix { line in
        room -= line.1.count
        return room >= 0
      }.reversed()
    }
    if isUpward { passed.reverse() }
    for screen in known { passed.removeSubrange(Self.known(passed.map(\.1), in: screen.elements.map(screen.plainLine))) }
    return passed.map(\.0)
  }

  private static func shared(_ first: some Sequence<String>, _ second: some Sequence<String>) -> Int { zip(first, second).prefix { $0 == $1 }.count }

  private static func known(_ lines: [String], in seen: [String]) -> Range<Int> {
    guard !lines.isEmpty, !seen.isEmpty else { return 0..<0 }
    var best = 0..<0, runs = [Int](repeating: 0, count: seen.count + 1)
    for end in 1...lines.count {
      var diagonal = 0
      for other in 1...seen.count {
        let above = runs[other]
        runs[other] = lines[end - 1] == seen[other - 1] ? diagonal + 1 : 0
        diagonal = above
        let length = runs[other], touchesAnEnd = end == lines.count || end == length
        if length > best.count, length == lines.count || touchesAnEnd && length >= shortestRun { best = (end - length)..<end }
      }
    }
    return best
  }
}

extension Snapshot {
  private static let edgeItems = 4, longestRow = 8

  func edge(_ direction: ScrollDirection, since before: Snapshot) -> [String] {
    let known = Set(before.elements.map(before.plainLine)), fresh = elements.indices.filter { !known.contains(plainLine(for: elements[$0])) }
    let isForward = direction == .down || direction == .right
    guard let place = isForward ? fresh.last : fresh.first else { return [] }
    if !isForward { return elements[place...].prefix(Self.edgeItems).map(\.label) }
    let tail = elements[...place].suffix(Self.longestRow), row = tail.lastIndex { $0.role != "text" } ?? place
    return elements[min(row, max(0, place - Self.edgeItems + 1))...place].map(\.label)
  }
}
