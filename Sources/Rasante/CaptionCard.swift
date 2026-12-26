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
      .blur(radius: model.isShown || reducesMotion ? 0 : 3)
      .opacity(model.isShown ? 1 : 0)
      .animation(reducesMotion ? nil : .spring(duration: 0.32, bounce: 0.16), value: model.caption)
      .animation(reducesMotion ? nil : model.isShown ? .spring(duration: 0.36, bounce: 0.18) : .smooth(duration: 0.14), value: model.isShown)
      .padding(Self.margin)
      .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: model.corner)
  }
}

struct CaptionCard: View {
  static let textWidth = 394.0
  private static let mostWords = 34
  let caption: Caption
  /// nil quando é só para medir.
  var model: CaptionModel?

  @Environment(\.accessibilityReduceMotion) private var reducesMotion
  @Environment(\.accessibilityReduceTransparency) private var opaque

  var body: some View {
    let writing = caption.look == .writing
    let shape = RoundedRectangle(cornerRadius: caption.needsYou ? 22 : 27, style: .continuous)
    HStack(alignment: caption.needsYou && !caption.text.isEmpty ? .top : .center, spacing: 12) {
      if caption.look == .done {
        Tick().transition(.opacity)
      } else {
        Horizon(look: caption.look, level: model?.isShown == true ? model?.level : nil)
          .frame(width: 28, height: 28)
      }
      VStack(alignment: .leading, spacing: 6) {
        ForEach(Array(caption.text.split(separator: "\n").enumerated()), id: \.offset) { _, line in words(line) }
        if let step = caption.step {
          Text(step).font(.system(size: 14, weight: .medium)).foregroundStyle(Sea.foam).lineLimit(2)
            .frame(maxWidth: Self.textWidth, alignment: .leading).fixedSize()
            .contentTransition(.opacity).transition(.opacity)
        }
        if caption.look == .question { buttons.padding(.top, 6) }
        if writing { field }
      }
      if caption.look == .heard {
        VoiceBars(level: model?.isShown == true ? model?.level : nil).transition(.opacity)
      }
    }
    .padding(.leading, 13)
    .padding(.trailing, writing ? 13 : 18)
    .padding(.vertical, caption.look == .question ? 15 : 12)
    .background {
      shape.fill(Color(white: 0.085).opacity(opaque ? 1 : 0.965))
        .shadow(color: .black.opacity(0.32), radius: 12, y: 6)
        .shadow(color: .black.opacity(0.18), radius: 2, y: 1)
      shape.fill(LinearGradient(colors: [.white.opacity(0.07), .clear], startPoint: .top, endPoint: .bottom))
      shape.strokeBorder(LinearGradient(colors: [.white.opacity(0.28), .white.opacity(0.09)], startPoint: .top, endPoint: .bottom))
    }
    .environment(\.colorScheme, .dark)
  }

  /// Uma palavra por vez: as que já estavam ficam paradas, e só a nova entra.
  private func words(_ line: Substring) -> some View {
    let all = line.split(separator: " ").map(String.init), first = max(0, all.count - Self.mostWords)
    return WordFlow(maxWidth: Self.textWidth) {
      if first > 0 { Text("…") }
      ForEach(Array(all.enumerated().dropFirst(first)), id: \.offset) { _, word in
        Text(word).contentTransition(.opacity).transition(reducesMotion ? AnyTransition.opacity : .opacity.combined(with: .offset(y: 4)))
      }
    }
    .font(.system(size: 16, weight: .medium))
    .foregroundStyle(.white)
    .accessibilityElement(children: .ignore)
    .accessibilityLabel(String(line))
  }

  private var buttons: some View {
    HStack(spacing: 9) {
      Button(tr("Fazer", "Do it")) { model?.onAnswer(true) }.buttonStyle(SeaButton(weight: .main))
      Button(tr("Não fazer", "Don't do it")) { model?.onAnswer(false) }.buttonStyle(SeaButton())
    }
  }

  private var field: some View {
    HStack(spacing: 10) {
      Group {
        if let model { FieldHolder(field: model.field) } else { Color.clear }
      }
      .frame(width: 300, height: 24)
      Image(systemName: "return")
        .font(.system(size: 12, weight: .semibold))
        .foregroundStyle(.white.opacity(0.86))
        .frame(width: 29, height: 23)
        .background(.white.opacity(0.1), in: .rect(cornerRadius: 7))
        .overlay { RoundedRectangle(cornerRadius: 7).strokeBorder(.white.opacity(0.13)) }
        .accessibilityHidden(true)
        .allowsHitTesting(false)
    }
    .frame(height: 28)
  }
}

private struct Horizon: View {
  let look: Caption.Look, level: VoiceLevel?
  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    let working = look == .working
    let still = reducesMotion || level == nil || (!working && look != .heard)
    TimelineView(.animation(minimumInterval: 1 / 30, paused: still)) { timeline in
      let time = still ? 0 : timeline.date.timeIntervalSinceReferenceDate * (working ? 3.5 : 1.8)
      let voice = !still && look == .heard ? level?.current ?? 0 : 0
      ZStack {
        Circle().fill(LinearGradient(colors: [.indigo, .pink, Sea.sun], startPoint: .topLeading, endPoint: .bottom))
        Circle().fill(LinearGradient(colors: [.white, Sea.sun], startPoint: .top, endPoint: .bottom))
          .frame(width: 15, height: 15)
          .offset(y: -1 + 2 * sin(time) - 3 * voice)
          .shadow(color: Sea.sun, radius: 4)
        Canvas { context, size in
          for layer in 0..<3 {
            let depth = Double(layer)
            var wave = Path()
            wave.move(to: CGPoint(x: 0, y: size.height))
            for x in stride(from: 0.0, through: size.width, by: 1) {
              let phase = x * 0.19 + depth * 2 - time * (1 + depth * 0.3)
              wave.addLine(to: CGPoint(x: x, y: 15 + depth * 3 + (2 + voice * 2) * sin(phase)))
            }
            wave.addLine(to: CGPoint(x: size.width, y: size.height))
            wave.closeSubpath()
            let colors: [Color] = [.cyan, .blue, .indigo]
            context.fill(wave, with: .color(colors[layer].opacity(0.86)))
          }
        }
        Circle().strokeBorder(.white.opacity(0.24))
      }
      .clipShape(Circle())
      .shadow(color: .blue.opacity(0.32), radius: 5, y: 1)
      .scaleEffect(1 + 0.07 * voice)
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

/// O campo de texto do AppKit, que recebe o teclado assim que aparece.
private struct FieldHolder: NSViewRepresentable {
  let field: NSTextField

  func makeNSView(context: Context) -> NSTextField { field }
  func updateNSView(_ view: NSTextField, context: Context) {}
}

/// As barrinhas acompanham a sua voz.
private struct VoiceBars: View {
  let level: VoiceLevel?

  @Environment(\.accessibilityReduceMotion) private var reducesMotion

  var body: some View {
    let still = reducesMotion || level == nil
    TimelineView(.animation(minimumInterval: 1 / 30, paused: still)) { timeline in
      let time = still ? 0 : timeline.date.timeIntervalSinceReferenceDate
      let voice = still ? 0.5 : level?.current ?? 0
      HStack(spacing: 2) {
        ForEach(0..<5, id: \.self) { index in
          let sway = 0.78 + 0.22 * sin(time * 9 + Double(index) * 1.7)
          let reach = 18.0 - 6 * abs(Double(index) - 2)
          Capsule().fill(.white).frame(width: 2.5, height: 4 + reach * voice * sway)
        }
      }
      .frame(width: 22, height: 24)
    }
    .accessibilityHidden(true)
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
