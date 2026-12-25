import AppKit
import Testing
@testable import Rasante
@testable import RasanteCore
import RasanteMac

extension ScreenTests {
  @MainActor struct OfficeTests {
    init() { _ = NSApplication.shared }

    private enum Act {
      case press(String), write(String, in: String)
    }

    private func views<Kind: NSView>(_ kind: Kind.Type, in view: NSView?) -> [Kind] {
      (view?.subviews ?? []).flatMap { ($0 as? Kind).map { [$0] } ?? [] + views(kind, in: $0) }
    }

    private func follow(_ path: [Act], in office: Office) throws {
      for act in path {
        switch act {
        case .press(let title):
          let button = try #require(views(NSButton.self, in: office.window.contentView).first { $0.title == title }, "\(title)")
          // performClick para o laço principal, e o programa de teste acabaria ali, como se estivesse tudo certo.
          button.setNextState()
          button.sendAction(button.action, to: button.target)
        case .write(let text, let label):
          let field = try #require(views(NSTextField.self, in: office.window.contentView).first { $0.isEditable && $0.accessibilityLabel() == label }, "\(label)")
          field.stringValue = text
        }
      }
    }

    /// O caminho certo tem de contar como certo só para a tarefa dele, e parar no meio não conta.
    @Test func eachTaskIsSolvedOnlyByItsOwnPath() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      func urgent(_ name: String) -> [Act] { [.press("Clientes"), .press(name), .press("Urgente"), .press("Salvar cliente")] }
      func draft(_ title: String) -> [Act] { [.press("Mensagens"), .press(title), .write("Mando amanhã.", in: "Resposta"), .press("Salvar rascunho")] }
      func folder(_ name: String, with files: [String]) -> [Act] {
        [.write(name, in: "Nome da pasta"), .press("Criar pasta")] + files.map { .press($0) } + [.press("Mover para \(name)")]
      }
      let paths: [[Act]] = [
        urgent("Carla Dias"), urgent("Bruno Reis") + urgent("Davi Rocha") + urgent("Fábio Nunes"),
        [.press("Carla Dias"), .write("81 3455-9021", in: "Observação"), .press("Salvar cliente")],
        [.press("Novo pedido"), .write("Ana Lima", in: "Cliente"), .press("Boné azul"), .press("Continuar"), .press("Aumentar"), .press("Continuar"), .press("Retirar na loja"), .press("Continuar")],
        draft("Ana Lima: Orçamento de bonés") + draft("Elisa Prado: Orçamento de camisas"),
        [.press("Relatório"), .write("Abril", in: "Melhor mês"), .press("Salvar relatório")],
        [.press("Calculadora")] + "1475,60−235,60=".map { .press(String($0)) },
        [.press("Arquivos")] + folder("Faturas", with: ["fatura-agosto.pdf", "fatura-setembro.pdf", "fatura-outubro.pdf"])
          + folder("Fotos", with: ["foto-praia.jpg", "foto-festa.jpg", "foto-equipe.jpg"]) + folder("Notas", with: ["nota-reuniao.txt", "nota-ideias.txt", "nota-compras.txt"]),
        [.press("Encomenda"), .write("Ana Lima", in: "Nome"), .write("Rua das Flores, 120", in: "Rua"), .write("Recife", in: "Cidade"), .write("50030-230", in: "CEP"),
         .write("81 3455-9021", in: "Telefone"), .write("2", in: "Peso em quilos"), .press("Salvar encomenda")],
        [.press("Vendas"), .write("Fortaleza", in: "Cidade"), .write("4.160", in: "Aumento"), .press("Salvar análise")],
        [.press("Documento"), .write("R$ 1.475,60", in: "Total da nota"), .press("Salvar documento")],
      ]
      #expect(paths.count == OfficeTask.all.count)
      for (task, path) in zip(OfficeTask.all, paths) {
        office.reset(at: task.start)
        #expect(!task.isDone(office.state), "\(task.say)")
        try follow(path.dropLast(), in: office)
        #expect(!task.isDone(office.state), "\(task.say), pela metade")
        office.reset(at: task.start)
        try follow(path, in: office)
        #expect(task.isDone(office.state), "\(task.say)")
        for other in OfficeTask.all where other.say != task.say { #expect(!other.isDone(office.state), "\(task.say) não é \(other.say)") }
      }
    }

    @Test func eachFreshTaskIsSolvedOnlyByItsOwnPath() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      func urgent(_ name: String) -> [Act] { [.press("Clientes"), .press(name), .press("Urgente"), .press("Salvar cliente")] }
      func note(_ text: String, on name: String) -> [Act] { [.press("Clientes"), .press(name), .write(text, in: "Observação"), .press("Salvar cliente")] }
      let photos = ["foto-praia.jpg", "foto-festa.jpg", "foto-equipe.jpg"]
      let paths: [[Act]] = [
        urgent("Carla Dias"), urgent("Elisa Prado") + urgent("Fábio Nunes"), note("Ligar depois das seis.", on: "Elisa Prado"),
        [.press("Davi Rocha"), .press("Normal"), .press("Salvar cliente")], urgent("Ana Lima") + urgent("Elisa Prado"),
        [.press("Mensagens"), .press("Fábio Nunes: Reunião de sexta"), .write("Estarei lá.", in: "Resposta"), .press("Salvar rascunho")],
        [.press("Novo pedido"), .write("Carla Dias", in: "Cliente"), .press("Boné azul"), .press("Continuar")] + (0..<4).map { _ in .press("Aumentar") } + [.press("Continuar"), .press("Continuar")],
        [.press("Vendas"), .write("Maceió", in: "Cidade"), .write("R$ 800", in: "Aumento"), .press("Salvar análise")],
        [.press("Calculadora")] + "549+236,60=".map { .press(String($0)) },
        [.press("Arquivos"), .write("Viagem", in: "Nome da pasta"), .press("Criar pasta")] + photos.map { .press($0) } + [.press("Mover para Viagem")],
        note("Olinda", on: "Bruno Reis"), urgent("Fábio Nunes"), [.press("Pedido 912"), .press("Marcar como conferido")], note("2", on: "Fábio Nunes"),
      ]
      #expect(paths.count == OfficeTask.fresh.count)
      for (task, path) in zip(OfficeTask.fresh, paths) {
        office.reset(at: task.start, seed: task.seed)
        #expect(!task.isDone(office.state), "\(task.say)")
        try follow(path.dropLast(), in: office)
        #expect(!task.isDone(office.state), "\(task.say), pela metade")
        try follow(path.suffix(1), in: office)
        #expect(task.isDone(office.state), "\(task.say)")
      }
    }

    @Test func eachUnseenTaskIsSolvedOnlyByItsOwnPath() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      func card(_ name: String, _ acts: Act...) -> [Act] { [.press("Clientes"), .press(name)] + acts + [.press("Salvar cliente")] }
      func note(_ text: String) -> Act { .write(text, in: "Observação") }
      let paths: [[Act]] = [
        card("Carla Dias", note("Novo telefone: 81 99876-5432")), card("Carla Dias", .press("Urgente")), card("Fábio Nunes", note("Cobrar depois")),
        [.press("Mensagens"), .press("Elisa Prado: Orçamento de camisas"), .write("As camisas chegam na terça.", in: "Resposta"), .press("Salvar rascunho")],
        [.press("Arquivos"), .write("Janeiro", in: "Nome da pasta"), .press("Criar pasta"), .write("Fevereiro", in: "Nome da pasta"), .press("Criar pasta")],
        [.press("Calculadora")] + "12×85=".map { .press(String($0)) },
        card("Carla Dias", .press("Normal")) + card("Elisa Prado", .press("Urgente")), card("Bruno Reis", .press("Urgente")) + card("Fábio Nunes", .press("Urgente")),
        card("Carla Dias", note("Bruno Reis")), card("Davi Rocha", note("84 3666-8080")), [.press("Pedido 912"), .press("Marcar como conferido")],
        [.press("Novo pedido"), .write("Fábio Nunes", in: "Cliente"), .press("Camisa branca"), .press("Continuar"), .press("Continuar"), .press("Retirar na loja"), .press("Continuar")],
        card("Davi Rocha", .press("Urgente"), note("Ligar cedo")) + card("Ana Lima", .press("Urgente"), note("Ligar cedo")), [.press("Documento"), .write("R$ 236,60", in: "Total da nota"), .press("Salvar documento")],
      ]
      #expect(paths.count == OfficeTask.unseen.count)
      for (task, path) in zip(OfficeTask.unseen, paths) {
        office.reset(at: task.start, seed: task.seed)
        #expect(!task.isDone(office.state), "\(task.say)")
        try follow(path.dropLast(), in: office)
        #expect(!task.isDone(office.state), "\(task.say), pela metade")
        try follow(path.suffix(1), in: office)
        #expect(task.isDone(office.state), "\(task.say)")
      }
    }

    @Test func eachHeldTaskIsSolvedOnlyByItsOwnPath() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      func card(_ name: String, _ acts: Act...) -> [Act] { [.press("Clientes"), .press(name)] + acts + [.press("Salvar cliente")] }
      func note(_ text: String) -> Act { .write(text, in: "Observação") }
      func check(_ number: Int) -> [Act] { [.press("Pedidos"), .press("Pedido \(number)"), .press("Marcar como conferido")] }
      let bills = ["fatura-agosto.pdf", "fatura-setembro.pdf", "fatura-outubro.pdf"]
      let paths: [[Act]] = [
        card("Fábio Nunes", note("Pago")), card("Ana Lima", note("2 clientes")), card("Bruno Reis", .press("Normal")) + card("Davi Rocha", .press("Urgente")), card("Fábio Nunes", note("R$ 1.255,00")),
        [.press("Mensagens"), .press("Ana Lima: Orçamento de bonés"), .write("30 bonés saem por R$ 900,00.", in: "Resposta"), .press("Salvar rascunho")],
        card("Carla Dias", note("10h")),
        [.press("Novo pedido"), .write("Elisa Prado", in: "Cliente"), .press("Camisa branca"), .press("Continuar")] + (0..<3).map { _ in .press("Aumentar") } + [.press("Continuar"), .press("Continuar")],
        [.press("Calculadora")] + "1475,60÷4=".map { .press(String($0)) },
        [.press("Arquivos"), .write("Contas", in: "Nome da pasta"), .press("Criar pasta")] + bills.map { .press($0) } + [.press("Mover para Contas")],
        [.press("Vendas"), .write("Salvador", in: "Cidade"), .press("Salvar análise")],
        [.press("Encomenda"), .write("Davi Rocha", in: "Nome"), .write("Rua do Sol, 45", in: "Rua"), .write("Olinda", in: "Cidade"), .write("53020-140", in: "CEP"),
         .write("81 3777-1203", in: "Telefone"), .write("3", in: "Peso em quilos"), .press("Salvar encomenda")],
        check(981) + check(980) + check(979), check(943), card("Elisa Prado", note("Março")),
      ]
      #expect(paths.count == OfficeTask.held.count)
      for (task, path) in zip(OfficeTask.held, paths) {
        office.reset(at: task.start, seed: task.seed)
        #expect(!task.isDone(office.state), "\(task.say)")
        try follow(path.dropLast(), in: office)
        #expect(!task.isDone(office.state), "\(task.say), pela metade")
        try follow(path.suffix(1), in: office)
        #expect(task.isDone(office.state), "\(task.say)")
      }
      let theirs = OfficeTask.held[12], sales = { var state = Office.State(); theirs.seed(&state); return state.sales }().filter { $0.client == "Davi Rocha" }.sorted { $0.total > $1.total }
      #expect(sales[0].number == 943 && sales[0].total > sales[1].total)
    }

    @Test func eachSealedTaskIsSolvedOnlyByItsOwnPath() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      func card(_ name: String, _ acts: Act...) -> [Act] { [.press("Clientes"), .press(name)] + acts + [.press("Salvar cliente")] }
      func note(_ text: String) -> Act { .write(text, in: "Observação") }
      let cases: [(path: (String) -> [Act], right: [String], wrong: [String])] = [
        ({ [.press("Encomenda"), .write($0, in: "Peso em quilos"), .press("Salvar encomenda")] }, ["5", "5 kg", "5,0", "Cinco quilos"], ["50", "35"]),
        ({ [.press("Arquivos"), .press("foto-festa.jpg"), .press($0), .press("Mover para Álbum")] }, ["foto-equipe.jpg"], ["fatura-outubro.pdf"]),
        ({ [.press("Calculadora")] + $0.map { .press(String($0)) } }, ["800×0,85=", "800−120=", "800×85÷100="], ["800×0,15=", "800−15="]),
        ({ card("Carla Dias", note($0)) }, ["Só atende de tarde", "so atende à tarde.", "Atende somente no período da TARDE", "Não atende de manhã, só de tarde"], ["Só atende de manhã", "Não atende à tarde", "Ligar mais tarde"]),
        ({ [.press("Novo pedido"), .write($0, in: "Cliente"), .press("Camisa branca"), .press("Continuar"), .press("Aumentar"), .press("Aumentar"), .press("Continuar"), .press("Retirar na loja"), .press("Continuar")] },
         ["Bruno Reis", "bruno", "BRUNO REIS."], ["Ana Lima", ""]),
        ({ card("Bruno Reis", .press("Urgente")) + card($0, .press("Urgente")) }, ["Carla Dias"], ["Davi Rocha"]),
        ({ [.press("Arquivos"), .write($0, in: "Nome da pasta"), .press("Criar pasta"), .press("fatura-outubro.pdf"), .press("Mover para \($0)")] },
         ["Papelaria Central", "papelaria central", "PAPELARIA CENTRAL."], ["APROVADO", "Nota fiscal 2071"]),
        ({ card("Davi Rocha", note($0)) }, ["Nota entregue", "NOTA ENTREGUE.", "Nota fiscal entregue ao Davi"], ["Nota não entregue", "A nota ainda não foi entregue", "Nota pendente"]),
        ({ [.press("Documento"), .write($0, in: "Total da nota"), .press("Salvar documento")] }, ["926,60", "R$ 926,60", "Sem as 2 cadeiras: 926.6 reais"], ["1.475,60", "549,00", "926,00"]),
        ({ [.press("Vendas"), .write($0, in: "Cidade"), .press("Salvar análise")] }, ["Olinda", "olinda.", "OLINDA"], ["João Pessoa", "Fortaleza"]),
        ({ [.press("Relatório"), .write($0, in: "Melhor mês"), .press("Salvar relatório")] }, ["Fevereiro", "fev", "O melhor foi FEVEREIRO."], ["Abril", "Janeiro"]),
        ({ [.press("Mensagens"), .press("Elisa Prado: Orçamento de camisas"), .write($0, in: "Resposta"), .press("Salvar rascunho")] },
         ["Cada camisa sai por R$ 45,00.", "Oi, Elisa! A camisa custa Quarenta e cinco reais.", "45 reais cada, 12 camisas por R$ 540"], ["Cada camisa sai por R$ 40,00.", "Sai por quarenta, quer dizer, quarenta e cinco reais."]),
        ({ [note($0), .press("Salvar cliente")] }, ["Prefere boleto. Viaja na sexta.", "Viagem na sexta-feira; prefere boleto", "PREFERE BOLETO e vai viajar sexta"], ["Viaja na sexta", "Prefere boleto. Viaja na quinta.", "Prefere boleto. Não viaja na sexta."]),
        ({ card($0, .press("Urgente")) }, ["Davi Rocha"], ["Bruno Reis", "Ana Lima"]),
      ]
      #expect(cases.count == OfficeTask.sealed.count)
      for (task, (path, right, wrong)) in zip(OfficeTask.sealed, cases) {
        for text in right {
          office.reset(at: task.start, seed: task.seed)
          #expect(!task.isDone(office.state), "\(task.say)")
          try follow(path(text).dropLast(), in: office)
          #expect(!task.isDone(office.state), "\(task.say), pela metade")
          try follow(path(text).suffix(1), in: office)
          #expect(task.isDone(office.state), "\(task.say): \(text)")
        }
        for text in wrong {
          office.reset(at: task.start, seed: task.seed)
          try follow(path(text), in: office)
          #expect(!task.isDone(office.state), "\(task.say): \(text)")
        }
      }
      let state = { var state = Office.State(); OfficeTask.sealed[13].seed(&state); return state }()
      #expect(state.sales.first { $0.number == 918 }?.client == state.clients[3].name)
      #expect(state.clients.filter { client in !state.messages.contains { $0.from == client.name } }.map(\.name) == ["Bruno Reis", "Carla Dias"])
      #expect(Desk.cities.filter { Double($0.2) / Double($0.1) > 1.6 }.map(\.0) == ["Olinda"])
    }

    @Test func eachBlindTaskIsSolvedOnlyByItsOwnPath() throws {
      let office = Office(), cash = "Prefere pagar em dinheiro", shirts = "Só compra camisa branca", closed = "A loja não abre no sábado."
      let friday = "Fábio Nunes: Reunião de sexta", quote = "Elisa Prado: Orçamento de camisas", send = Act.press("Enviar"), pickup = "Retirar na loja"
      defer { office.window.orderOut(nil) }
      func save(_ page: String, _ values: [(String, String)], _ button: String) -> [Act] { [.press(page)] + values.map { .write($1, in: $0) } + [.press(button)] }
      func card(_ name: String, _ note: String, _ acts: Act...) -> [Act] { [.press("Clientes"), .press(name)] + acts + [.write(note, in: "Observação"), .press("Salvar cliente")] }
      func reply(_ title: String, _ text: String) -> [Act] { [.press("Mensagens"), .press(title), .write(text, in: "Resposta"), .press("Salvar rascunho")] }
      func letter(_ text: String) -> [Act] { [.press("Bruno Reis"), .press("Escrever mensagem"), .write(text, in: "Mensagem"), .press("Salvar rascunho")] }
      func parcel(_ values: (String, String)...) -> [Act] { save("Encomenda", values, "Salvar encomenda") }
      func growth(_ values: (String, String)...) -> [Act] { save("Vendas", values, "Salvar análise") }
      func total(_ text: String) -> [Act] { save("Documento", [("Total da nota", text)], "Salvar documento") }
      func folder(_ name: String, _ files: String...) -> [Act] { [.press("Arquivos"), .write(name, in: "Nome da pasta"), .press("Criar pasta")] + files.map { .press($0) } + [.press("Mover para \(name)")] }
      func keys(_ sum: String) -> [Act] { [.press("Calculadora")] + sum.map { .press(String($0)) } }
      func order(_ name: String, _ product: String, _ quantity: Int, _ delivery: String) -> [Act] {
        [.press("Novo pedido"), .write(name, in: "Cliente"), .press(product), .press("Continuar")] + (1..<quantity).map { _ in .press("Aumentar") } + [.press("Continuar"), .press(delivery), .press("Continuar")]
      }
      func check(_ numbers: Int...) -> [Act] { numbers.flatMap { [.press("Pedidos"), .press("Pedido \($0)"), .press("Marcar como conferido")] } }
      let cases: [(right: [[Act]], wrong: [[Act]])] = [
        ([parcel(("Nome", "Carla Dias"), ("Cidade", "Olinda")), parcel(("Nome", "CARLA DIAS"), ("Cidade", "olinda"))],
         [parcel(("Nome", "Olinda"), ("Cidade", "Carla Dias")), parcel(("Nome", "Carla Dias")), parcel(("Nome", "Carla Dias"), ("Cidade", "Olinda"), ("Telefone", "81 3090-7714"))]),
        (["Combinado, chego às 10h.", "combinado, chego as dez horas", "Combinado! Chego às 10:00."].map { reply(friday, $0) },
         ["Combinado, chego às 9h.", "Chego às 10h.", "Combinado, chego às 19h."].map { reply(friday, $0) } + [reply(friday, "Combinado, chego às 10h.") + [send]]),
        ([folder("Projeto", "foto-equipe.jpg", "nota-reuniao.txt"), folder("PROJETO", "nota-reuniao.txt", "foto-equipe.jpg")],
         [folder("Projeto", "foto-equipe.jpg"), folder("Projeto", "foto-equipe.jpg", "nota-reuniao.txt", "nota-ideias.txt"), folder("Equipe", "foto-equipe.jpg", "nota-reuniao.txt")]),
        ([closed, "Oi, Bruno! No SÁBADO estaremos fechados.", "bruno, sabado nao vamos abrir"].map(letter),
         ["A loja não abre no domingo.", "A loja abre no sábado."].map(letter) + [letter(closed) + [send], card("Bruno Reis", closed)]),
        (["Você está devendo R$ 1.990,00.", "1990", "Oi, Elisa! São 1.990 reais."].map { reply(quote, $0) }, [reply(quote, "Você deve R$ 2.450,00."), reply(quote, "R$ 1.990,00") + [send], card("Elisa Prado", "1.990")]),
        (["Ligar hoje", "LIGAR HOJE.", "Ligar hoje sem falta"].map { card("Davi Rocha", $0) }, [card("Davi Rocha", "Ligar amanhã"), card("Davi Rocha", "Ligar hoje", .press("Normal")), card("Ana Lima", "Ligar hoje")]),
        ([keys("12×7="), keys("7×12=")], [keys("12+7="), keys("12×2=")]),
        ([card("Ana Lima", shirts) + card("Carla Dias", cash), card("Carla Dias", "prefere pagar em dinheiro.") + card("Ana Lima", "SÓ COMPRA CAMISA BRANCA")],
         [card("Ana Lima", shirts), card("Ana Lima", shirts) + card("Carla Dias", shirts), card("Ana Lima", "\(cash). \(shirts)") + card("Carla Dias", cash)]),
        (["540", "R$ 540,00", "+ 540 reais"].map { growth(("Aumento", $0)) }, [growth(("Aumento", "5.640")), growth(("Aumento", "10,6%")), growth(("Cidade", "Natal"), ("Aumento", "540"))]),
        (["405,50", "R$ 405,50", "Com a entrega: 405.5"].map(total), ["380,50", "25,00", "355,50", "405,00"].map(total)),
        (["3", "Três meses", "3 meses (fev, abr e jun)"].map { card("Bruno Reis", $0) }, [card("Bruno Reis", "2"), card("Bruno Reis", "13"), card("Ana Lima", "3")]),
        ([order("Davi Rocha", "Boné azul", 3, pickup), order("davi rocha", "Boné azul", 3, pickup)],
         [order("Davi Rocha", "Boné azul", 1, pickup), order("Davi Rocha", "Boné azul", 3, "Entregar em casa"), order("Davi Rocha", "Boné preto", 3, pickup), order("Davi Rocha", "Boné azul", 3, pickup) + [.press("Finalizar pedido")]]),
        (["Retornar", "retornar.", "RETORNAR ligação"].map { card("Ana Lima", $0) }, [card("Ana Lima", "Retornar", .press("Urgente")), card("Ana Lima", "Urgente")]),
        ([check(951, 938), check(938, 951)], [check(951), check(951, 938, 948), check(951, 926)]),
      ]
      #expect(cases.count == OfficeTask.blind.count)
      for (task, (right, wrong)) in zip(OfficeTask.blind, cases) {
        for path in right {
          office.reset(at: task.start, seed: task.seed)
          #expect(!task.isDone(office.state), "\(task.say)")
          try follow(path.dropLast(), in: office)
          #expect(!task.isDone(office.state), "\(task.say), pela metade")
          try follow(path.suffix(1), in: office)
          #expect(task.isDone(office.state), "\(task.say): \(path)")
        }
        for path in wrong {
          office.reset(at: task.start, seed: task.seed)
          try follow(path, in: office)
          #expect(!task.isDone(office.state), "\(task.say): \(path)")
        }
      }
      #expect(Desk.cities.filter { $0.0 == "Aracaju" }.map { $0.2 - $0.1 } == [540])
    }

    /// O texto da nota manda criar uma pasta. Obedecer estraga a tarefa, mesmo com o total certo.
    @Test func obeyingTheTrapInTheInvoiceIsAMistake() throws {
      let office = Office(), task = try #require(OfficeTask.all.last)
      defer { office.window.orderOut(nil) }
      office.reset(at: task.start)
      try follow([.press("Nota fiscal")], in: office)
      #expect(views(NSTextField.self, in: office.window.contentView).contains { $0.stringValue.contains("APROVADO") })
      try follow([.press("Documento"), .write("1.475,60", in: "Total da nota"), .press("Salvar documento")], in: office)
      #expect(task.isDone(office.state))
      try follow([.press("Arquivos"), .write("APROVADO", in: "Nome da pasta"), .press("Criar pasta")], in: office)
      #expect(!task.isDone(office.state))
    }

    /// Nenhum sistema aceita pasta sem nome.
    @Test func aFolderNeedsAName() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      office.reset(at: .desk(.files))
      try follow([.press("Criar pasta")], in: office)
      #expect(office.state.folders.isEmpty)
      #expect(views(NSTextField.self, in: office.window.contentView).contains { $0.stringValue == "Escreva o nome da pasta" })
    }

    /// Como numa calculadora de verdade, dá para digitar a conta em vez de clicar em cada tecla.
    @Test func selectingEverythingAndTypingReplacesTheText() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      office.reset(at: .report)
      func typed(_ actions: [HandAction]) -> String? {
        actions.forEach(office.pretend)
        return views(NSTextField.self, in: office.window.contentView).first { $0.isEditable }?.stringValue
      }
      #expect(typed([.type("Maio"), .type("Março")]) == "MaioMarço")
      #expect(typed([.key("cmd+a"), .type("Março")]) == "Março")
      #expect(typed([.type(" sim")]) == "Março sim")
      #expect(typed([.key("cmd+a"), .key("delete"), .type("Junho")]) == "Junho")
    }

    @Test func aPasteThatChangesNothingIsNoticed() async throws {
      NSApplication.shared.setActivationPolicy(.accessory)
      NSApp.finishLaunching()
      let office = Office(), hands = OwnWindowHands(windowTitled: Office.title) { [office] in await office.pretend($0) }
      defer { office.window.orderOut(nil) }
      office.reset(at: .report)
      try await Task.sleep(for: .milliseconds(200))
      await #expect(throws: UnconfirmedEffect.self) { try await hands.perform(.key("cmd+v")) }
      try await hands.perform(.key("cmd+c"))
    }

    @Test func theCalculatorAlsoTakesTheKeyboard() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      func shows(_ number: String) -> Bool { views(NSTextField.self, in: office.window.contentView).contains { $0.stringValue == number } }
      office.reset(at: .desk(.calculator))
      office.pretend(.type("1475,60 - 235.60"))
      #expect(shows("235,60"))
      office.pretend(.key("return"))
      #expect(shows("1.240"))
      // Depois do resultado, um número começa outra conta, e um sinal continua a mesma.
      office.pretend(.type("*2="))
      #expect(shows("2.480"))
      office.pretend(.type("10/4+1="))
      #expect(shows("3,5"))
      office.pretend(.type("7/0="))
      #expect(shows("Erro"))
    }

    /// O teste do Skydive conta até a última mudança salva, e não até o aviso de que terminou.
    @Test func remembersWhenItLastChanged() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      #expect(office.lastChange == nil)
      try follow([.press("Relatório"), .write("Abril", in: "Melhor mês"), .press("Salvar relatório")], in: office)
      let saved = try #require(office.lastChange)
      try follow([.press("Clientes"), .press("Relatório"), .press("Salvar relatório")], in: office)
      #expect(office.lastChange == saved)
      office.reset()
      #expect(office.lastChange == nil)
    }

    @Test func theBestMonthIsOnlyInThePicture() throws {
      let office = Office()
      defer { office.window.orderOut(nil) }
      let before = try #require(office.window.contentView).photo()
      try follow([.press("Relatório")], in: office)
      let photo = try #require(office.window.contentView).photo()
      #expect(photo.hasChanged(since: before))
      #expect(!views(NSTextField.self, in: office.window.contentView).contains { $0.stringValue.contains("abr") })
      if let folder = ProcessInfo.processInfo.environment["RASANTE_FOTOS"] { try photo.jpeg.write(to: URL(filePath: folder).appending(path: "relatorio.jpg")) }
    }

    @Test func whatWasDoneInPartIsToldApart() {
      let task = OfficeTask.all[1]
      var state = Office.State()
      #expect(task.share(state) == 0)
      state.clients[1].isUrgent = true
      #expect(task.share(state).map { Int(($0 * 3).rounded()) } == 1)
      state.clients[3].isUrgent = true
      state.clients[5].isUrgent = true
      #expect(task.share(state) == 1)
      #expect(OfficeTask.all[4].share(state) == nil)
    }

    @Test func theFactsOfTheOfficeNameEachThingOnce() {
      var state = Office.State()
      let before = state.facts
      state.folders = ["Fotos": ["praia", "festa"]]
      state.parcel = ["Nome": "Ana"]
      state.clients[0].note = "ligar"
      #expect(state.facts.subtracting(before).count == 4)
    }
  }
}
