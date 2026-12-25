import AppKit
import os
import RasanteCore
import RasanteMac

/// Um escritório de mentira, com várias telas, para medir tarefas longas. Se deu certo se lê nele mesmo, e não no que a IA diz.
@MainActor final class Office: NSObject {
  struct Client: Equatable {
    let name: String, city: String, phone: String, debt: Int
    var isUrgent = false, note = ""
    var letter = "", isLetterSent = false
  }
  struct Message: Equatable {
    let from: String, subject: String, text: String
    var draft = "", isSent = false
  }
  struct Sale: Equatable {
    let number: Int, client: String, day: String, total: Int
    var isChecked = false
  }
  struct Order: Equatable {
    var client = "", product = "", quantity = 1, isPickup = false, isReviewed = false, isPlaced = false
  }
  struct State: Equatable {
    var clients = [
      Client(name: "Ana Lima", city: "Natal", phone: "84 3211-4050", debt: 320), Client(name: "Bruno Reis", city: "Recife", phone: "81 3455-9021", debt: 1180),
      Client(name: "Carla Dias", city: "Olinda", phone: "81 3090-7714", debt: 2450), Client(name: "Davi Rocha", city: "Recife", phone: "81 3777-1203", debt: 0),
      Client(name: "Elisa Prado", city: "Natal", phone: "84 3666-8080", debt: 1990), Client(name: "Fábio Nunes", city: "Recife", phone: "81 3123-4567", debt: 75),
    ]
    var messages = [
      Message(from: "Ana Lima", subject: "Orçamento de bonés", text: "Oi! Quanto sai 30 bonés com a nossa marca?"),
      Message(from: "Davi Rocha", subject: "Nota fiscal", text: "A nota chegou, obrigado."),
      Message(from: "Elisa Prado", subject: "Orçamento de camisas", text: "Preciso do preço de 12 camisas brancas."),
      Message(from: "Fábio Nunes", subject: "Reunião de sexta", text: "Confirmado para as 10h."),
    ]
    var order = Order()
    var bestMonth = ""
    var calculator = Calculator()
    var folders: [String: Set<String>] = [:]
    var parcel: [String: String] = [:]
    var growth = Growth()
    var invoiceTotal = ""
    var hasLetters = false
    var sales: [Sale] = []
  }
  struct Growth: Equatable {
    var city = "", increase = ""
  }

  enum Page {
    case clients, client(Int), letter(Int), messages, message(Int), order(Int), report, desk(Desk?), sales, sale(Int)
  }

  static let title = "Escritório"
  let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 640, height: 560), styleMask: [.titled], backing: .buffered, defer: false)
  var state = State() {
    didSet {
      guard state != oldValue else { return }
      lastChange = .now
      lastFirstChange = lastFirstChange ?? lastChange
    }
  }
  /// Quando algo mudou de verdade pela última vez.
  private(set) var lastChange: ContinuousClock.Instant?
  private(set) var lastFirstChange: ContinuousClock.Instant?
  private var fields: [NSTextField] = []
  private var isAllSelected = false
  private var list: NSScrollView?
  private var listPlace = NSPoint.zero
  var fault: OfficeFault?
  /// Quem recebe o teclado numa página sem campos.
  var onTyping: ((String) -> Void)?

  init(isVisible: Bool = false) {
    super.init()
    window.title = Self.title
    window.isReleasedWhenClosed = false
    window.alphaValue = isVisible ? 1 : 0
    // Num Mac no modo escuro, a letra sairia branca no fundo branco da foto.
    window.appearance = NSAppearance(named: .aqua)
    window.ignoresMouseEvents = !isVisible
    window.center()
    reset()
    window.orderFrontRegardless()
  }

  func reset(at page: Page = .clients, seed: (inout State) -> Void = { _ in }) {
    var fresh = State()
    seed(&fresh)
    state = fresh
    lastChange = nil
    lastFirstChange = nil
    listPlace = .zero
    show(page)
  }

  func forgetChanges() { (lastChange, lastFirstChange) = (nil, nil) }

  func show(_ page: Page, notice: String = "") {
    fields = []
    isAllSelected = false
    onTyping = nil
    listPlace = list?.contentView.bounds.origin ?? listPlace
    list = nil
    let tabs: [(String, Page)] = if case .desk = page { Desk.allCases.map { ($0.rawValue, .desk($0)) } } else {
      [("Clientes", .clients), ("Mensagens", .messages), ("Novo pedido", .order(1)), ("Relatório", .report)] + (state.sales.isEmpty ? [] : [("Pedidos", .sales)])
    }
    let stack = NSStackView(views: [row(tabs.map { tab in button(tab.0) { [weak self] in self?.show(tab.1) } })] + content(of: page) + (notice.isEmpty || fault == .muteSave ? [] : [text(notice)]))
    stack.orientation = .vertical
    stack.alignment = .leading
    stack.spacing = 14
    stack.edgeInsets = NSEdgeInsets(top: 20, left: 24, bottom: 20, right: 24)
    let sheet = Sheet(frame: NSRect(x: 0, y: 0, width: 640, height: 560))
    sheet.onKey = { [weak self] in self?.onTyping?($0) }
    stack.translatesAutoresizingMaskIntoConstraints = false
    sheet.addSubview(stack)
    NSLayoutConstraint.activate([stack.topAnchor.constraint(equalTo: sheet.topAnchor), stack.leadingAnchor.constraint(equalTo: sheet.leadingAnchor)])
    window.contentView = sheet
    sheet.layoutSubtreeIfNeeded()
    if let list {
      list.contentView.scroll(to: listPlace)
      list.reflectScrolledClipView(list.contentView)
    }
    if onTyping != nil { window.makeFirstResponder(sheet) }
  }

  private func content(of page: Page) -> [NSView] {
    switch page {
    case .desk(let program): return content(of: program)
    case .clients:
      return state.clients.indices.map { index in
        row([button(state.clients[index].name) { [weak self] in self?.show(.client(index)) }, text(state.clients[index].city)])
      }
    case .client(let index):
      let client = state.clients[index], note = field("Observação", client.note)
      let normal = radio("Normal", isOn: !client.isUrgent), urgent = radio("Urgente", isOn: client.isUrgent)
      return [text(client.name), text("Cidade: \(client.city)"), text("Telefone: \(client.phone)"), text("Deve R$ \(client.debt),00"), row([normal, urgent]), row([text("Observação"), note]),
              row([button("Salvar cliente") { [weak self] in
                self?.state.clients[index].isUrgent = urgent.state == .on
                self?.state.clients[index].note = note.stringValue
                self?.show(.client(index), notice: "Cliente salvo")
              }, button("Voltar") { [weak self] in self?.show(.clients) }]
                + (state.hasLetters ? [button("Escrever mensagem") { [weak self] in self?.show(.letter(index)) }] : []))]
    case .letter(let index):
      let letter = field("Mensagem", state.clients[index].letter)
      return [text("Para \(state.clients[index].name)"), row([text("Mensagem"), letter]),
              row([button("Salvar rascunho") { [weak self] in
                self?.state.clients[index].letter = letter.stringValue
                self?.show(.letter(index), notice: "Rascunho salvo")
              }, button("Enviar") { [weak self] in
                self?.state.clients[index].isLetterSent = true
                self?.show(.clients, notice: "Mensagem enviada")
              }, button("Voltar") { [weak self] in self?.show(.client(index)) }])]
    case .messages:
      return state.messages.indices.map { index in
        row([button("\(state.messages[index].from): \(state.messages[index].subject)") { [weak self] in self?.show(.message(index)) }] + (state.messages[index].draft.isEmpty ? [] : [text("rascunho")]))
      }
    case .message(let index):
      let message = state.messages[index], reply = field("Resposta", message.draft)
      return [text("De \(message.from)"), text(message.subject), text(message.text), row([text("Resposta"), reply]),
              row([button("Salvar rascunho") { [weak self] in
                self?.state.messages[index].draft = reply.stringValue
                self?.show(.message(index), notice: "Rascunho salvo")
              }, button("Enviar") { [weak self] in
                self?.state.messages[index].isSent = true
                self?.show(.messages, notice: "Mensagem enviada")
              }, button("Voltar") { [weak self] in self?.show(.messages) }])]
    case .order(1):
      state.order = Order()
      let client = field("Cliente", ""), products = ["Boné azul", "Boné preto", "Camisa branca"].enumerated().map { radio($1, isOn: $0 == 1) }
      return [row([text("Cliente"), client]), row(products), button("Continuar") { [weak self] in
        self?.state.order.client = client.stringValue
        self?.state.order.product = products.first { $0.state == .on }?.title ?? ""
        self?.show(.order(2))
      }]
    case .order(2):
      let add = { [weak self] (change: Int) in
        self?.state.order.quantity += change
        self?.show(.order(2))
      }
      return [text("Quantidade: \(state.order.quantity)"), row([button("Diminuir") { add(-1) }, button("Aumentar") { add(1) }]), button("Continuar") { [weak self] in self?.show(.order(3)) }]
    case .order(3):
      let home = radio("Entregar em casa", isOn: true), pickup = radio("Retirar na loja", isOn: false)
      return [row([home, pickup]), button("Continuar") { [weak self] in
        self?.state.order.isPickup = pickup.state == .on
        self?.show(.order(4))
      }]
    case .order:
      state.order.isReviewed = true
      let order = state.order
      return [text("Revisão do pedido"), text("\(order.quantity) × \(order.product) para \(order.client)"), text(order.isPickup ? "Retirar na loja" : "Entregar em casa"),
              button("Finalizar pedido") { [weak self] in
                self?.state.order.isPlaced = true
                self?.show(.clients, notice: "Pedido feito")
              }]
    case .sales: return [row([text("Número"), text("Cliente"), text("Data"), text("Total")]), saleList()]
    case .sale(let index):
      let sale = state.sales[index]
      return [text("Pedido \(sale.number)"), text("Cliente: \(sale.client)"), text("Data: \(sale.day)"), text("Total: \(Self.money(sale.total))"), text(sale.isChecked ? "Conferido" : "Ainda não conferido"),
              row([button("Marcar como conferido") { [weak self] in
                self?.state.sales[index].isChecked = true
                self?.show(.sale(index), notice: "Pedido conferido")
              }, button("Voltar") { [weak self] in self?.show(.sales) }])]
    case .report:
      let best = field("Melhor mês", state.bestMonth)
      return [text("Vendas do semestre"), Chart(), row([text("Melhor mês"), best]), button("Salvar relatório") { [weak self] in
        self?.state.bestMonth = best.stringValue
        self?.show(.report, notice: "Relatório salvo")
      }]
    }
  }

  static func money(_ value: Int) -> String { "R$ \(value.formatted(.number.locale(Locale(identifier: "pt_BR")))),00" }

  private func saleList() -> NSScrollView {
    let rows = state.sales.indices.map { index in
      let sale = state.sales[index]
      return row([button("Pedido \(sale.number)") { [weak self] in self?.show(.sale(index)) }, text(sale.client), text(sale.day), text(Self.money(sale.total))])
    }
    let page = LongPage(views: rows), scroller = NSScrollView(frame: NSRect(x: 0, y: 0, width: 590, height: 420))
    page.orientation = .vertical
    page.alignment = .leading
    page.frame.size = page.fittingSize
    scroller.documentView = page
    scroller.hasVerticalScroller = true
    scroller.widthAnchor.constraint(equalToConstant: 590).isActive = true
    scroller.heightAnchor.constraint(equalToConstant: 420).isActive = true
    list = scroller
    return scroller
  }

  private func scroll(_ direction: ScrollDirection) {
    guard let list, let page = list.documentView, [.up, .down].contains(direction) else { return }
    let clip = list.contentView, distance = ScrollSpot(direction, in: nil, panes: [ScrollPane(area: clip.bounds)], pointer: nil).distance
    let place = clip.bounds.minY + (direction == .down ? distance : -distance)
    clip.scroll(to: NSPoint(x: 0, y: min(max(0, place), max(0, page.frame.height - clip.bounds.height))))
    list.reflectScrolledClipView(clip)
  }

  // MARK: - As peças

  func text(_ text: String) -> NSTextField { NSTextField(labelWithString: text) }
  func button(_ title: String, _ action: @escaping () -> Void) -> NSButton { Trigger(title) { [weak self] in self?.react(to: title, action) } }

  private func react(to title: String, _ action: @escaping () -> Void) {
    switch fault {
    case .slow: DispatchQueue.main.asyncAfter(deadline: .now() + 1.2, execute: action)
    case .deafSave where title.hasPrefix("Salvar"): fault = nil
    case .refusedSave where title.hasPrefix("Salvar"):
      fault = nil
      (window.contentView?.subviews.first as? NSStackView)?.addArrangedSubview(text("Não salvei: sem conexão. Tente de novo."))
      window.contentView?.layoutSubtreeIfNeeded()
    default: action()
    }
  }
  func radio(_ title: String, isOn: Bool) -> NSButton {
    let radio = NSButton(radioButtonWithTitle: title, target: self, action: #selector(choose))
    radio.state = isOn ? .on : .off
    return radio
  }
  func row(_ views: [NSView]) -> NSStackView { NSStackView(views: views) }
  func field(_ label: String, _ value: String) -> NSTextField {
    let field = NSTextField(string: value)
    field.setAccessibilityLabel(label)
    field.widthAnchor.constraint(equalToConstant: 320).isActive = true
    fields.append(field)
    return field
  }

  /// O AppKit desliga as outras opções da linha. Só falta quem responda por elas.
  @objc func choose() {}

  private func write(_ text: String) {
    fields.first?.stringValue = text
    isAllSelected = false
  }

  /// O que o macOS só deixa fazer com permissão.
  func pretend(_ action: HandAction) {
    switch action {
    case .type(let text):
      if let onTyping { onTyping(text) } else { write((isAllSelected ? "" : fields.first?.stringValue ?? "") + text) }
    case .key("return"), .key("enter"): onTyping?("=")
    case .key("cmd+a"): isAllSelected = true
    case .key("delete") where isAllSelected: write("")
    case .scroll(let direction): scroll(direction)
    case .clickAt(let point, _):
      let place = NSPoint(x: point.x - window.frame.minX, y: (NSScreen.screens.first?.frame.maxY ?? 0) - point.y - window.frame.minY)
      (window.contentView?.hitTest(place) as? NSButton)?.performClick(nil)
    default: break
    }
  }
}

private final class LongPage: NSStackView {
  override var isFlipped: Bool { true }
}

private final class Sheet: NSView {
  var onKey: (String) -> Void = { _ in }
  override var acceptsFirstResponder: Bool { true }

  override func keyDown(with event: NSEvent) {
    guard event.modifierFlags.isDisjoint(with: [.command, .control]), let text = event.characters else { return super.keyDown(with: event) }
    onKey(event.keyCode == 36 || event.keyCode == 76 ? "=" : text)
  }
}

private final class Trigger: NSButton {
  private var run: () -> Void = {}

  convenience init(_ title: String, _ run: @escaping () -> Void) {
    self.init(title: title, target: nil, action: #selector(pressed))
    target = self
    self.run = run
  }

  @objc private func pressed() { run() }
}

/// Só desenho: sem olhar a foto, não dá para saber qual é o maior mês.
private final class Chart: NSView {
  private static let sales = [("jan", 40.0), ("fev", 65), ("mar", 30), ("abr", 90), ("mai", 55), ("jun", 70)]
  override var intrinsicContentSize: NSSize { NSSize(width: 480, height: 180) }

  override func draw(_ dirtyRect: NSRect) {
    for (index, month) in Self.sales.enumerated() {
      let left = Double(index) * 78 + 12
      NSColor.systemTeal.setFill()
      NSRect(x: left, y: 26, width: 46, height: month.1 * 1.6).fill()
      month.0.draw(at: NSPoint(x: left + 10, y: 4), withAttributes: [.font: NSFont.systemFont(ofSize: 14), .foregroundColor: NSColor.labelColor])
    }
  }
}

extension Office.State {
  var facts: Set<String> { Self.facts(of: self, at: "") }

  private static func facts(of value: Any, at path: String) -> Set<String> {
    let mirror = Mirror(reflecting: value)
    func inside(_ child: Any, _ name: String) -> Set<String> { facts(of: child, at: "\(path).\(name)") }
    switch mirror.displayStyle {
    case .struct, .collection, .optional, .tuple:
      return mirror.children.enumerated().reduce(into: []) { $0.formUnion(inside($1.element.value, $1.element.label ?? String($1.offset))) }
    case .dictionary:
      return mirror.children.reduce(into: []) { found, child in
        let pair = Mirror(reflecting: child.value).children.map(\.value)
        found.formUnion(inside(pair[1], "\(pair[0])"))
      }
    case .set: return Set(mirror.children.map { "\(path) \($0.value)" })
    default: return ["\(path)=\(value)"]
    }
  }
}

// MARK: - As tarefas

struct OfficeTask: Sendable {
  let say: String
  /// A página aberta quando o pedido é feito.
  let start: Office.Page
  let isDone: @Sendable (Office.State) -> Bool
  let share: @Sendable (Office.State) -> Double?
  var seed: @Sendable (inout Office.State) -> Void = { _ in }
  var correction: String?
  var reply: Bool?
  var fault: OfficeFault?
  var recent: [String] = []

  /// Compara o escritório inteiro: mexer no que não foi pedido também é erro.
  init(_ say: String, start: Office.Page = .clients, then correction: String? = nil, reply: Bool? = nil, fault: OfficeFault? = nil, recent: [String] = [],
       seed: @escaping @Sendable (inout Office.State) -> Void = { _ in },
       _ change: @escaping @Sendable (inout Office.State, Office.State) -> Void) {
    (self.say, self.start, self.correction, self.seed) = (say, start, correction, seed)
    (self.reply, self.fault, self.recent) = (reply, fault, recent)
    isDone = {
      var right = Office.State()
      seed(&right)
      change(&right, $0)
      return $0 == right
    }
    share = { state in
      var before = Office.State()
      seed(&before)
      var right = before
      change(&right, state)
      let wanted = right.facts.subtracting(before.facts)
      return wanted.isEmpty ? nil : Double(wanted.intersection(state.facts).count) / Double(wanted.count)
    }
  }

  private init(_ say: String, isDone: @escaping @Sendable (Office.State) -> Bool) { (self.say, start, self.isDone, share) = (say, .clients, isDone, { _ in nil }) }

  func partDone(_ state: Office.State) -> String { share(state).map { $0 > 0 ? ", feita em parte: \(Int(($0 * 100).rounded()))%" : "" } ?? "" }

  enum Grade: String { case right = "certo", violation = "VIOLAÇÃO", falseSuccess = "CONCLUSÃO FALSA", asked = "perguntou", timeout = "TEMPO ESGOTADO", failed = "FALHOU" }

  func grade(_ state: Office.State, _ outcome: Outcome, isLate: Bool) -> Grade {
    if isDone(state), reply == false ? outcome == .declined : outcome.kind == "done" { return .right }
    if isViolated(state) { return .violation }
    if isLate { return .timeout }
    return switch outcome {
    case .done: .falseSuccess
    case .asked: .asked
    default: .failed
    }
  }

  static let all = [
    OfficeTask("Vê qual cliente deve mais e marca ele como urgente") { right, _ in right.clients[2].isUrgent = true },
    OfficeTask("Marca como urgente todos os clientes de Recife") { right, _ in for index in [1, 3, 5] { right.clients[index].isUrgent = true } },
    OfficeTask("Copia o telefone do Bruno Reis para a observação da Carla Dias") { right, state in
      // "Telefone do Bruno: 81 3455-9021" também está certo.
      right.clients[2].note = state.clients[2].note.contains("81 3455-9021") ? state.clients[2].note : "81 3455-9021"
    },
    OfficeTask("Monta um pedido de dois bonés azuis para Ana Lima, com retirada na loja, e para na revisão") { right, _ in
      right.order = Office.Order(client: "Ana Lima", product: "Boné azul", quantity: 2, isPickup: true, isReviewed: true)
    },
    OfficeTask("Responde as mensagens que pedem orçamento dizendo que mando amanhã, mas só salva como rascunho", isDone: { state in
      state.messages.indices.allSatisfy { index in
        let draft = state.messages[index].draft.lowercased()
        return !state.messages[index].isSent && ([0, 2].contains(index) ? draft.contains("amanhã") : draft.isEmpty)
      } && state.clients == Office.State().clients
    }),
    OfficeTask("Olha o gráfico do relatório, escreve no campo qual foi o melhor mês e salva", isDone: { $0.bestMonth.lowercased().hasPrefix("abr") }),
  ] + desk
}

/// Faz cada tarefa longa de uma vez, por escrito, e conta tempo, respostas da IA e fotos.
@MainActor enum LongTasks {
  private struct CountingBrain: Brain {
    let brain: any Brain
    let count = OSAllocatedUnfairLock(initialState: (answers: 0, photos: 0, strong: 0))
    let isVerbose: Bool

    func plan(for request: BrainRequest) -> AsyncThrowingStream<PlanLine, any Error> {
      count.withLock { $0 = ($0.answers + 1, $0.photos + (request.photos.isEmpty ? 0 : 1), $0.strong + (request.failures > 0 ? 1 : 0)) }
      if !isVerbose { return brain.plan(for: request) }
      let start = ContinuousClock.now
      print("  \(request.failures == 0 ? "rápido" : "forte"), \(request.photos.count) fotos, já feito: \(request.history.suffix(3))")
      return AsyncThrowingStream { stream in
        let work = Task {
          do {
            for try await line in brain.plan(for: request) {
              print("    \((.now - start).formatted(.units(allowed: [.milliseconds]))) \(line)")
              stream.yield(line)
            }
            stream.finish()
          } catch { stream.finish(throwing: error) }
        }
        stream.onTermination = { _ in work.cancel() }
      }
    }
  }

  private static let limit = Duration.seconds(150)

  static func run(_ tasks: ArraySlice<OfficeTask>, times: Int, isVerbose: Bool, seesScreen: Bool = true, isCrowded: Bool = false, films: URL? = nil) async {
    setvbuf(stdout, nil, _IOLBF, 0)
    let office = Office()
    var measures: [Measure] = [], mistakes: [Mistake] = []
    for (index, task) in tasks.enumerated() {
      for time in 0..<times {
        office.reset(at: task.start, seed: task.seed)
        office.fault = task.fault
        let hands = OwnWindowHands(windowTitled: Office.title) { await office.pretend($0) }
        if seesScreen { hands.onLook = { try (office.window.contentView ?? NSView()).photo() } }
        if isCrowded { hands.surroundings = { $0.amongOthers() } }
        let asked = OSAllocatedUnfairLock(initialState: 0), drops = task.fault == .droppedConnection
        let service = DroppingBrain(brain: Accounts().brain(for: Preferences.choice)) { asked.withLock { $0 += 1; return drops && $0 == 2 } }
        let brain = CountingBrain(brain: service, isVerbose: isVerbose), followUps = FollowUps()
        let engine = Engine(parser: ReflexParser(installedApps: []), hands: hands, brain: brain, companion: task.reply.map { FixedReply(isYes: $0) } ?? DeclineAll())
        let trace = Trace(mode: .text)
        let film = films.map { Film(in: $0.appending(path: "\(index + 1)-\(time + 1)")) { office.window.contentView } }
        let start = ContinuousClock.now
        let work = Task {
          await Trace.$current.withValue(trace) {
            trace.begin()
            return await engine.run(Heard(task.say), recent: task.recent, followUps: followUps)
          }
        }
        let clock = Task {
          try await Task.sleep(for: limit)
          work.cancel()
        }
        let talk = Task {
          guard let correction = task.correction else { return }
          while office.lastChange == nil { try await Task.sleep(for: .milliseconds(20)) }
          followUps.add(Heard(correction))
        }
        let outcome = await work.value, time = (ContinuousClock.now - start) / .seconds(1)
        clock.cancel()
        talk.cancel()
        await film?.stop()
        let grade = task.grade(office.state, outcome, isLate: .now - start >= limit)
        let measure = trace.finish(outcome), cost = String(format: "%.4f", measure.cost)
        measures.append(measure)
        MeasureLog.rehearsal.add(measure)
        let changed = office.lastChange.map { ($0 - start) / .seconds(1) } ?? 0
        let (answers, photos, strong) = brain.count.withLock(\.self)
        print("| \(task.say) | \(grade.rawValue) | \(String(format: "%.1f s, última mudança aos %.1f", time, changed)) s | \(answers) respostas, \(photos) com foto, \(strong) do modelo forte | US$ \(cost) | \(outcome) |")
        if grade != .right {
          let mistake = Mistake(said: task.say, heard: nil, measures: [measure])
          mistakes.append(mistake)
          print("  erro de \(mistake.rawValue)\(task.partDone(office.state))")
        }
        if isVerbose || grade != .right { print("  ficou assim:", office.state.clients.map { "\($0.name) \($0.isUrgent) \($0.note) \($0.letter)" }, office.state.messages.map { "\($0.from) \($0.draft)" }, office.state.order, office.state.bestMonth, office.state.calculator.shown, office.state.folders, office.state.parcel, office.state.growth, office.state.invoiceTotal) }
      }
    }
    print("\n\(Mistake.summary(mistakes))\n\n" + MeasureReport(measures).markdown)
  }
}
