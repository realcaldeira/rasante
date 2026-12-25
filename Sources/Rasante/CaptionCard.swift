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
      .scaleEffect(model.isShown || reducesMotion ? 1 : 0.94, anchor: UnitPoint(model.corner))
      .opacity(model.isShown ? 1 : 0)
      .animation(reducesMotion ? nil : .smooth(duration: 0.26), value: model.caption)
      .animation(.smooth(duration: model.isShown ? 0.24 : 0.16), value: model.isShown)
      .padding(Self.margin)
      .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: model.corner)
  }
}

struct CaptionCard: View {
  static let textWidth = 400.0
  private static let mostWords = 34
  private static let foam = Color(red: 0.72, green: 0.89, blue: 0.92)
  let caption: Caption
  /// nil quando é só para medir.
  var model: CaptionModel?

  var body: some View {
    HStack(alignment: .top, spacing: 13) {
      if caption.look != .notice { glyph.frame(width: 26, height: 26).transition(.blurReplace) }
      VStack(alignment: .leading, spacing: 7) {
        ForEach(Array(caption.text.split(separator: "\n").enumerated()), id: \.offset) { _, line in words(line) }
        if let step = caption.step {
          Text(step).font(.system(size: 14, weight: .medium)).foregroundStyle(Self.foam).lineLimit(2)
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
      RoundedRectangle(cornerRadius: 24, style: .continuous)
        .fill(Color(red: 0.035, green: 0.16, blue: 0.2).opacity(0.95))
        .strokeBorder(.white.opacity(0.13))
        .shadow(color: .black.opacity(0.28), radius: 13, y: 5)
    }
    .environment(\.colorScheme, .dark)
  }

  /// Uma palavra por vez: as que já estavam ficam paradas, e só a nova entra.
  private func words(_ line: Substring) -> some View {
    let all = line.split(separator: " ").map(String.init), first = max(0, all.count - Self.mostWords)
    return WordFlow(maxWidth: Self.textWidth) {
      if first > 0 { Text("…") }
      ForEach(Array(all.enumerated().dropFirst(first)), id: \.offset) { _, word in
        Text(word).contentTransition(.opacity).transition(.blurReplace)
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
    case .done: Image(systemName: "checkmark.circle.fill").font(.system(size: 22)).foregroundStyle(.green)
    case .question: Image(systemName: "hand.raised.fill").font(.system(size: 19)).foregroundStyle(.orange)
    case .writing: Image(systemName: "pencil").font(.system(size: 20, weight: .semibold)).foregroundStyle(.orange)
    case .notice: EmptyView()
    }
  }

  private var buttons: some View {
    HStack(spacing: 9) {
      AnswerButton(title: "Fazer", isMain: true) { model?.onAnswer(true) }
      AnswerButton(title: "Não fazer", isMain: false) { model?.onAnswer(false) }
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

private struct AnswerButton: View {
  let title: String, isMain: Bool, action: () -> Void

  var body: some View {
    Button(action: action) {
      Text(title).font(.system(size: 14, weight: .semibold)).padding(.horizontal, 17).frame(height: 32)
        .foregroundStyle(isMain ? Color(red: 0.12, green: 0.07, blue: 0) : .white)
        .background(isMain ? Color.orange : .white.opacity(0.16), in: .capsule)
        .contentShape(.capsule)
    }
    .buttonStyle(.plain)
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
          Capsule().fill(.orange).frame(width: 4, height: 5 + 19 * voice * sway)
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
        .fill(.orange)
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
