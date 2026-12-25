import SwiftUI

enum Sea {
  static let foam = Color(red: 0.72, green: 0.89, blue: 0.92)
  static let sun = Color(red: 1, green: 0.67, blue: 0.24)
  static let ember = Color(red: 1, green: 0.47, blue: 0.1)
  static let ink = Color(red: 0.12, green: 0.07, blue: 0)
  static let mint = Color(red: 0.5, green: 0.93, blue: 0.67)
  static let quiet = Color.white.opacity(0.76)
  static let warmth = LinearGradient(colors: [sun, ember], startPoint: .top, endPoint: .bottom)

  static func surface(isDark: Bool) -> Color { isDark ? Color(red: 0.03, green: 0.18, blue: 0.23) : Color(red: 0.043, green: 0.33, blue: 0.4) }
  static func bottom(isDark: Bool) -> Color { isDark ? Color(red: 0.012, green: 0.09, blue: 0.12) : Color(red: 0.018, green: 0.17, blue: 0.22) }
  static func water(isDark: Bool) -> LinearGradient {
    LinearGradient(colors: [surface(isDark: isDark), bottom(isDark: isDark)], startPoint: .top, endPoint: .bottom)
  }
}

struct Underwater: ViewModifier {
  @Environment(\.colorScheme) private var scheme

  func body(content: Content) -> some View {
    content.foregroundStyle(.white).tint(Sea.sun).environment(\.colorScheme, .dark).background(Sea.water(isDark: scheme == .dark))
  }
}

struct SeaButton: ButtonStyle {
  enum Weight { case main, plain, quiet }
  var weight = Weight.plain

  func makeBody(configuration: Configuration) -> some View { Face(configuration: configuration, weight: weight) }

  private struct Face: View {
    let configuration: Configuration, weight: Weight
    @Environment(\.isEnabled) private var isEnabled
    @Environment(\.accessibilityReduceMotion) private var reducesMotion
    @State private var isHovered = false

    var body: some View {
      configuration.label
        .font(.system(size: 13, weight: .semibold))
        .lineLimit(1)
        .padding(.horizontal, 15)
        .frame(height: 30)
        .foregroundStyle(weight == .main ? Sea.ink : .white)
        .background {
          Capsule().fill(weight == .main ? AnyShapeStyle(Sea.warmth) : AnyShapeStyle(.white.opacity(weight == .quiet ? 0 : 0.15)))
          Capsule().fill(.white.opacity(isHovered && isEnabled ? 0.14 : 0))
        }
        .contentShape(.capsule)
        .opacity(isEnabled ? 1 : 0.45)
        .scaleEffect(configuration.isPressed && !reducesMotion ? 0.95 : 1)
        .animation(.snappy(duration: 0.18), value: configuration.isPressed)
        .animation(.easeOut(duration: 0.15), value: isHovered)
        .onHover { isHovered = $0 }
    }
  }
}

struct Buoy: ToggleStyle {
  func makeBody(configuration: Configuration) -> some View {
    Button { configuration.isOn.toggle() } label: {
      HStack(spacing: 14) {
        configuration.label
        Spacer(minLength: 0)
        Capsule()
          .fill(configuration.isOn ? AnyShapeStyle(Sea.warmth) : AnyShapeStyle(.white.opacity(0.2)))
          .frame(width: 40, height: 24)
          .overlay(alignment: configuration.isOn ? .trailing : .leading) {
            Circle().fill(.white).shadow(color: .black.opacity(0.25), radius: 2, y: 1).padding(3)
          }
      }
      .contentShape(.rect)
    }
    .buttonStyle(.plain)
    .animation(.spring(duration: 0.3, bounce: 0.35), value: configuration.isOn)
    .accessibilityRepresentation { Toggle(isOn: configuration.$isOn) { configuration.label } }
  }
}

struct Choice<Value: Hashable, Face: View>: View {
  let name: String, options: [Value]
  @Binding var selection: Value
  var isWide = false
  @ViewBuilder let face: (Value) -> Face
  @Namespace private var space
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    HStack(spacing: 2) {
      ForEach(options, id: \.self) { option in
        let isChosen = option == selection
        Button { selection = option } label: {
          face(option)
            .font(.system(size: 13, weight: .semibold))
            .padding(.horizontal, 14)
            .frame(maxWidth: isWide ? .infinity : nil)
            .frame(height: 30)
            .foregroundStyle(isChosen ? Color(red: 0.02, green: 0.2, blue: 0.26) : .white)
            .background { if isChosen { Capsule().fill(.white.opacity(0.94)).matchedGeometryEffect(id: "chosen", in: space) } }
            .contentShape(.capsule)
        }
        .buttonStyle(.plain)
      }
    }
    .padding(3)
    .background(.black.opacity(0.18), in: .capsule)
    .animation(reducesMotion ? nil : .spring(duration: 0.36, bounce: 0.22), value: selection)
    .accessibilityRepresentation {
      Picker(name, selection: $selection) { ForEach(options, id: \.self) { face($0).tag($0) } }
    }
  }
}

struct SeaField: ViewModifier {
  @FocusState private var isFocused: Bool

  func body(content: Content) -> some View {
    content
      .textFieldStyle(.plain)
      .focused($isFocused)
      .font(.system(size: 14))
      .padding(.horizontal, 11)
      .frame(minHeight: 32)
      .background(.black.opacity(0.2), in: .rect(cornerRadius: 9))
      .overlay { RoundedRectangle(cornerRadius: 9).strokeBorder(isFocused ? Sea.sun : .white.opacity(0.16), lineWidth: isFocused ? 2 : 1) }
      .animation(.easeOut(duration: 0.15), value: isFocused)
  }
}

struct Rows<Content: View>: View {
  @ViewBuilder let content: Content

  var body: some View {
    VStack(spacing: 0) {
      Group(subviews: content) { rows in
        ForEach(rows) { row in
          row.padding(.vertical, 9)
          if row.id != rows.last?.id { Rectangle().fill(.white.opacity(0.11)).frame(height: 1) }
        }
      }
    }
  }
}

struct Name: View {
  let title: String, detail: String?

  init(_ title: String, _ detail: String? = nil) {
    self.title = title
    self.detail = detail
  }

  var body: some View {
    VStack(alignment: .leading, spacing: 2) {
      Text(title).font(.system(size: 13.5, weight: .medium))
      if let detail { Text(detail).font(.system(size: 11.5)).foregroundStyle(Sea.quiet).fixedSize(horizontal: false, vertical: true) }
    }
    .multilineTextAlignment(.leading)
  }
}

struct Pick<Options: View>: View {
  var symbol: String?
  let name: String, detail: String?, value: String
  @ViewBuilder let options: Options

  var body: some View {
    HStack(spacing: 9) {
      if let symbol { Image(systemName: symbol).font(.system(size: 15, weight: .medium)).frame(width: 22).foregroundStyle(Sea.foam) }
      Name(name, detail)
      Spacer(minLength: 0)
      Menu { options } label: {
        HStack(spacing: 6) {
          Text(value).font(.system(size: 13, weight: .medium)).contentTransition(.opacity)
          Image(systemName: "chevron.up.chevron.down").font(.system(size: 10, weight: .bold)).opacity(0.75)
        }
        .padding(.horizontal, 12)
        .frame(height: 28)
        .background(.white.opacity(0.13), in: .capsule)
        .contentShape(.capsule)
      }
      .menuStyle(.button)
      .buttonStyle(.plain)
      .menuIndicator(.hidden)
      .fixedSize()
      .accessibilityLabel(name)
      .accessibilityValue(value)
    }
  }
}
