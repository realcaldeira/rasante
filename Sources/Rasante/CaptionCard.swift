import AppKit
import RasanteCore
import SwiftUI

/// O que a legenda mostra agora.
struct Caption: Equatable {
  enum Look { case heard, working, done, notice, question, writing }

  var text = ""
  /// O que está sendo feito, embaixo do que foi ouvido.
  var step: String?
  var look = Look.notice

  /// Numa linha só, para a barra do topo.
  var line: String { (step ?? text).split(separator: "\n").joined(separator: " ") }
  /// Sem a sua resposta, nada anda: estas aparecem mesmo sem espaço livre.
  var needsYou: Bool { look == .question || look == .writing }
}

@MainActor @Observable final class CaptionModel {
  var caption = Caption()
  var isShown = false
  /// O canto em que o cartão se apoia. Ele cresce a partir dali.
  var corner = Alignment.topTrailing
  @ObservationIgnored var level = VoiceLevel()
  @ObservationIgnored let field = NSTextField()
  @ObservationIgnored var onAnswer: (Bool) -> Void = { _ in }
}

/// O cartão dentro da área transparente do painel. O painel não muda de tamanho: quem se anima é só o cartão, sem trancos.
struct CaptionStage: View {
  static let margin = 28.0
  let model: CaptionModel
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    CaptionCard(caption: model.caption, model: model)
      .scaleEffect(model.isShown || reducesMotion ? 1 : 0.9, anchor: UnitPoint(model.corner))
      .blur(radius: model.isShown || reducesMotion ? 0 : 6)
      .opacity(model.isShown ? 1 : 0)
      .animation(reducesMotion ? nil : .spring(duration: 0.32, bounce: 0.16), value: model.caption)
      .animation(model.isShown ? .spring(duration: 0.34, bounce: 0.24) : .smooth(duration: 0.16), value: model.isShown)
      .padding(Self.margin)
      .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: model.corner)
  }
}

struct CaptionCard: View {
  static let textWidth = 400.0
  private static let mostWords = 34
  let caption: Caption
  /// nil quando é só para medir.
  var model: CaptionModel?

  var body: some View {
    HStack(alignment: .top, spacing: 13) {
      if caption.look != .notice { glyph.frame(width: 26, height: 26).transition(.blurReplace) }
      VStack(alignment: .leading, spacing: 7) {
        ForEach(Array(caption.text.split(separator: "\n").enumerated()), id: \.offset) { _, line in words(line) }
        if let step = caption.step {
          Text(step).font(.system(size: 14, weight: .medium)).foregroundStyle(Sea.foam).lineLimit(2)
            .frame(maxWidth: Self.textWidth, alignment: .leading).fixedSize()
            .contentTransition(.opacity).transition(.blurReplace)
        }
        if caption.look == .question { buttons.padding(.top, 5) }
        if caption.look == .writing { field.padding(.top, 3) }
      }
    }
    .padding(.horizontal, 20)
    .padding(.vertical, 16)
    .background {
      let shape = RoundedRectangle(cornerRadius: 24, style: .continuous)
      shape.fill(LinearGradient(colors: [Color(red: 0.05, green: 0.25, blue: 0.31), Color(red: 0.02, green: 0.12, blue: 0.155)], startPoint: .top, endPoint: .bottom).opacity(0.97))
        .shadow(color: .black.opacity(0.3), radius: 14, y: 6)
      Tide(look: caption.look, level: model?.level).clipShape(shape)
      shape.strokeBorder(LinearGradient(colors: [.white.opacity(0.32), .white.opacity(0.07)], startPoint: .top, endPoint: .bottom))
    }
    .environment(\.colorScheme, .dark)
  }

  /// Uma palavra por vez: as que já estavam ficam paradas, e só a nova entra.
  private func words(_ line: Substring) -> some View {
    let all = line.split(separator: " ").map(String.init), first = max(0, all.count - Self.mostWords)
    return WordFlow(maxWidth: Self.textWidth) {
      if first > 0 { Text("…") }
      ForEach(Array(all.enumerated().dropFirst(first)), id: \.offset) { _, word in
        Text(word).contentTransition(.opacity).transition(.blurReplace.combined(with: .offset(y: 7)))
      }
    }
    .font(.system(size: 19, weight: .medium))
    .foregroundStyle(.white)
    .accessibilityElement(children: .ignore)
    .accessibilityLabel(String(line))
  }

  @ViewBuilder private var glyph: some View {
    switch caption.look {
    case .heard: VoiceBars(level: model?.level)
    case .working: FlyingArrow()
    case .done: Tick()
    case .question: Greeting(symbol: "hand.raised.fill")
    case .writing: Greeting(symbol: "pencil")
    case .notice: EmptyView()
    }
  }

  private var buttons: some View {
    HStack(spacing: 9) {
      Button(tr("Fazer", "Do it")) { model?.onAnswer(true) }.buttonStyle(SeaButton(weight: .main))
      Button(tr("Não fazer", "Don't do it")) { model?.onAnswer(false) }.buttonStyle(SeaButton())
    }
  }

  private var field: some View {
    Group {
      if let model { FieldHolder(field: model.field) } else { Color.clear }
    }
    .frame(width: Self.textWidth - 24, height: 24)
    .padding(.horizontal, 12)
    .padding(.vertical, 8)
    .background(.white.opacity(0.1), in: .rect(cornerRadius: 12))
  }
}

private struct Tide: View {
  let look: Caption.Look, level: VoiceLevel?
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  private var color: Color {
    switch look {
    case .question, .writing: Sea.ember
    case .done: Sea.mint
    default: Color(red: 0.16, green: 0.56, blue: 0.65)
    }
  }

  var body: some View {
    TimelineView(.animation(minimumInterval: 1 / 60, paused: reducesMotion || level == nil)) { timeline in
      let time = reducesMotion ? 0 : timeline.date.timeIntervalSinceReferenceDate
      Canvas { context, size in
        let voice = look == .heard ? level?.current ?? 0 : 0, pace = look == .working ? 2.1 : 1
        for (rest, reach, length, speed, strength) in [(9.0, 13.0, 47.0, 1.5, 0.26), (5.0, 9.0, 33.0, 2.3, 0.34)] {
          var water = Path()
          water.move(to: CGPoint(x: 0, y: size.height))
          for x in stride(from: 0, through: size.width + 4, by: 4) {
            let sway = 0.7 * sin(x / length - time * speed * pace) + 0.3 * sin(x / (length * 0.45) - time * speed * pace * 1.7 + rest)
            water.addLine(to: CGPoint(x: x, y: size.height - rest - reach * 0.7 * voice - (1.6 + reach * 0.42 * voice) * sway))
          }
          water.addLine(to: CGPoint(x: size.width, y: size.height))
          water.closeSubpath()
          context.fill(water, with: .color(color.opacity(strength)))
        }
      }
    }
    .accessibilityHidden(true)
  }
}

private struct Tick: View {
  @State private var isDrawn = false
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    ZStack {
      Circle().fill(Sea.mint).scaleEffect(isDrawn ? 1 : 0.3)
      Path { $0.addLines([CGPoint(x: 7.5, y: 13.5), CGPoint(x: 11.4, y: 17.4), CGPoint(x: 18.4, y: 9.2)]) }
        .trim(from: 0, to: isDrawn ? 1 : 0)
        .stroke(Color(red: 0.02, green: 0.17, blue: 0.2), style: StrokeStyle(lineWidth: 2.8, lineCap: .round, lineJoin: .round))
        .animation(reducesMotion ? nil : .easeOut(duration: 0.24).delay(0.1), value: isDrawn)
    }
    .frame(width: 26, height: 26)
    .animation(reducesMotion ? nil : .spring(duration: 0.34, bounce: 0.45), value: isDrawn)
    .onAppear { isDrawn = true }
  }
}

private struct Greeting: View {
  let symbol: String
  @State private var arrivals = 0

  var body: some View {
    Image(systemName: symbol).font(.system(size: 20, weight: .semibold)).foregroundStyle(Sea.warmth)
      .symbolEffect(.wiggle, options: .nonRepeating, value: arrivals)
      .onAppear { arrivals += 1 }
  }
}

/// O campo de texto do AppKit, que recebe o teclado assim que aparece.
private struct FieldHolder: NSViewRepresentable {
  let field: NSTextField

  func makeNSView(context: Context) -> NSTextField { field }
  func updateNSView(_ view: NSTextField, context: Context) {}
}

/// As barrinhas acompanham a sua voz.
private struct VoiceBars: View {
  let level: VoiceLevel?

  var body: some View {
    TimelineView(.animation(minimumInterval: 1 / 60)) { timeline in
      let time = timeline.date.timeIntervalSinceReferenceDate, voice = level?.current ?? 0
      HStack(spacing: 3.5) {
        ForEach(0..<4, id: \.self) { index in
          let sway = 0.72 + 0.28 * sin(time * 9 + Double(index) * 1.7)
          Capsule().fill(Sea.warmth).frame(width: 4, height: 5 + 19 * voice * sway)
        }
      }
      .frame(width: 26, height: 26)
    }
  }
}

/// A seta do cursor, em voo, enquanto ele trabalha.
private struct FlyingArrow: View {
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    TimelineView(.animation(minimumInterval: 1 / 60, paused: reducesMotion)) { timeline in
      let time = reducesMotion ? 0 : timeline.date.timeIntervalSinceReferenceDate
      Path(Guide.arrow).applying(CGAffineTransform(translationX: 25, y: 11).scaledBy(x: 0.68, y: 0.68).rotated(by: 1.75).scaledBy(x: 1, y: -1))
        .fill(Sea.warmth)
        .rotationEffect(.degrees(6 * sin(time * 3.4)))
        .offset(x: 2 * sin(time * 2.3), y: 2.5 * cos(time * 3.4))
    }
  }
}

/// Palavras lado a lado, quebrando a linha. Ocupa só a largura que usa.
private struct WordFlow: Layout {
  let maxWidth: Double
  private let gap = 5.0, leading = 3.0

  private func arrange(_ words: Subviews) -> (places: [CGRect], size: CGSize) {
    var places: [CGRect] = [], x = 0.0, y = 0.0, lineHeight = 0.0, width = 0.0
    for word in words {
      let natural = word.sizeThatFits(.unspecified), size = CGSize(width: min(natural.width, maxWidth), height: natural.height)
      if x > 0, x + size.width > maxWidth {
        x = 0
        y += lineHeight + leading
        lineHeight = 0
      }
      places.append(CGRect(origin: CGPoint(x: x, y: y), size: size))
      x += size.width + gap
      width = max(width, x - gap)
      lineHeight = max(lineHeight, size.height)
    }
    return (places, CGSize(width: width, height: y + lineHeight))
  }

  func sizeThatFits(proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) -> CGSize { arrange(subviews).size }

  func placeSubviews(in bounds: CGRect, proposal: ProposedViewSize, subviews: Subviews, cache: inout ()) {
    for (word, place) in zip(subviews, arrange(subviews).places) {
      word.place(at: CGPoint(x: bounds.minX + place.minX, y: bounds.minY + place.minY), proposal: ProposedViewSize(place.size))
    }
  }
}

private extension UnitPoint {
  init(_ corner: Alignment) {
    self = switch corner {
    case .topLeading: .topLeading
    case .bottomLeading: .bottomLeading
    case .bottomTrailing: .bottomTrailing
    case .bottom: .bottom
    default: .topTrailing
    }
  }
}
