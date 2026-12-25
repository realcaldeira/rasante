namespace Rasante.Core.Tests;

public class LongTaskTests
{
    /// <summary>Um site de mentira: apertar um botão abre a página com o nome dele. Cada leitura dá números novos, e os de antes deixam de valer.</summary>
    /// <param name="delay">Quantas leituras a página nova demora a aparecer.</param>
    private sealed class Site(Dictionary<string, ScreenElement[]> pages, string start = "Lista", Dictionary<string, string>? apps = null, int delay = 0) : IHands
    {
        private string page = start, next = start;
        private int waiting;
        public int Reads { get; private set; }
        public List<string> Path { get; } = [];
        public List<string> Written { get; } = [];
        public Action WhenClicked { get; init; } = () => { };

        private string AppId => apps?.GetValueOrDefault(page) ?? "loja";
        public Task<string> FrontmostAppId() => Task.FromResult(AppId);
        public Task<string> WindowTitle() => Task.FromResult("Loja");

        public Task<Snapshot> Snapshot(CancellationToken cancel = default)
        {
            if (waiting > 0) waiting--;
            else page = next;
            Reads++;
            return Task.FromResult(new Snapshot(AppId, "Loja", "Loja", [.. pages.GetValueOrDefault(page, []).Select(element => element with { Ref = element.Ref + Reads * 100 })]));
        }

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            int number;
            switch (action)
            {
                case HandAction.Press(var pressed, _): number = pressed; break;
                case HandAction.Fill(var field, var text):
                    number = field;
                    Written.Add(text);
                    break;
                default: return Task.CompletedTask;
            }
            // Numa página que já foi trocada, o botão antigo não responde.
            if (number / 100 != Reads || next != page || pages[page].FirstOrDefault(element => element.Ref == number % 100)?.Label is not { } label) throw new StaleElement();
            Path.Add(label);
            // "Voltar" leva à lista, e um botão sem página deixa tudo como está.
            next = label == "Voltar" ? "Lista" : pages.ContainsKey($"{page} {label}") ? $"{page} {label}" : pages.ContainsKey(label) ? label : page;
            waiting = delay;
            WhenClicked();
            return Task.CompletedTask;
        }
    }

    private sealed class Answers(bool accepts) : ICompanion
    {
        public List<string> Questions { get; } = [];

        public Task<bool> Confirm(string question, CancellationToken cancel = default)
        {
            Questions.Add(question);
            return Task.FromResult(accepts);
        }
    }

    private static ScreenElement Button(int number, string label) => new(number, "button", label);
    private static ScreenElement Text(int number, string label) => new(number, "text", label);

    private static readonly Snapshot Shop = new("loja", "Loja", elements: [Button(1, "Salvar")]);
    private static readonly Dictionary<string, ScreenElement[]> Clients = new()
    {
        ["Lista"] = [Button(1, "Ana"), Button(2, "Bruno")],
        ["Ana"] = [Text(1, "Ana"), Text(2, "Cidade: Recife"), Text(3, "Deve 320"), Button(4, "Voltar")],
        ["Bruno"] = [Text(1, "Bruno"), Text(2, "Cidade: Recife"), Text(3, "Deve 1180"), Button(4, "Voltar")],
    };

    private static Engine NewEngine(IHands hands, IBrain brain, ICompanion? companion = null, double patience = 80) =>
        new(new(["Notas"]), hands, brain, companion ?? new Answers(true), Milliseconds(patience));

    private static FakeBrain Brain(params PlanLine[][] rounds) => new(rounds);
    private static PlanLine Click(string name) => Do(new Step.Click(name));
    private static PlanLine Click(int number) => Do(new Step.ClickRef(number));
    private static readonly PlanLine Space = Do(new Step.Key("space"));

    // Várias telas numa resposta só.

    /// <summary>Uma resposta por tela é o que mais demora. O que ele já conhece, faz de uma vez.</summary>
    [Fact] public async Task WalksSeveralScreensInOneAnswer()
    {
        var (site, brain) = (new Site(Clients), Brain([Click(101), Click("Voltar"), Click("Bruno"), Look], [Done("O Bruno.")]));
        Assert.Equal(new Outcome.Done("O Bruno."), await NewEngine(site, brain).Run(new("vê quem deve mais")));
        Assert.Equal(["Ana", "Voltar", "Bruno"], site.Path);
        Assert.Equal(2, brain.Requests.Length);
        Assert.Equal(["clicar em “Ana”", "clicar em “Voltar”", "clicar em “Bruno”"], brain.Requests[^1].History);
        // As telas por onde passou contam como lidas, e o que se repete entre elas não se perde.
        Assert.Contains("text \"Deve 320\"", brain.Requests[^1].Earlier);
        Assert.Contains("text \"Cidade: Recife\"", brain.Requests[^1].Earlier);
    }

    /// <summary>Depois de mudar de tela, os números da primeira já não valem. O nome do item ainda diz qual era.</summary>
    [Fact] public async Task ANumberFromTheFirstScreenStillFindsItsItem()
    {
        var site = new Site(Clients);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(site, Brain([Click(101), Click("Voltar"), Click(102), Look], [Done("Ok.")])).Run(new("vê quem deve mais")));
        Assert.Equal(["Ana", "Voltar", "Bruno"], site.Path);
    }

    /// <summary>Salvar redesenha a página, e o "Voltar" que ele tinha visto já não é o que está lá.</summary>
    [Fact] public async Task ARedrawnPageDoesNotLoseTheNextButton()
    {
        ScreenElement[] form = [new(1, "radio", "Urgente"), Button(2, "Salvar"), Button(3, "Voltar")];
        var site = new Site(new(Clients) { ["Ficha"] = form, ["Salvar"] = [Text(4, "Salvo"), .. form] }, start: "Ficha");
        var brain = Brain([Click(101), Click(102), Click(103), Click("Bruno"), Look], [Done("Ok.")]);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(site, brain).Run(new("vê quem deve mais")));
        Assert.Equal(["Urgente", "Salvar", "Voltar", "Bruno"], site.Path);
        Assert.Equal(2, brain.Requests.Length);
    }

    /// <summary>Eram dois iguais e sobrou um. Não dá para saber qual, então quem decide é o modelo, olhando de novo.</summary>
    [Fact] public async Task NeverGuessesBetweenTwinsThatChanged()
    {
        var site = new Site(new() { ["Lista"] = [Button(1, "Arquivar"), Button(2, "Arquivar")], ["Arquivar"] = [Button(1, "Arquivar")] });
        var brain = Brain([Click(101), Click(102), Done("Os dois.")], [Done("Só um.")]);
        Assert.Equal(new Outcome.Done("Só um."), await NewEngine(site, brain).Run(new("tira os dois daqui")));
        Assert.Equal(["Arquivar"], site.Path);
        Assert.Equal(0, brain.Requests[^1].Failures);
    }

    /// <summary>Ler a tela custa tempo. Marcar opções e preencher campos não troca de página.</summary>
    [Fact] public async Task ReadsTheScreenAgainOnlyAfterAButton()
    {
        Dictionary<string, ScreenElement[]> form = new() { ["Lista"] = [new(1, "field", "Nome"), new(2, "radio", "Urgente"), Button(3, "Mais"), Button(4, "Salvar")] };
        Site site = new(form), next = new(form);
        Assert.Equal(new Outcome.Done("Ok. Falta salvar."),
            await NewEngine(site, Brain([Do(new Step.Fill(101, "Ana")), Click(102), Click(103), Click(103), Done("Ok.")])).Run(new("faz o cadastro")));
        Assert.Equal(["Nome", "Urgente", "Mais", "Mais"], site.Path);
        Assert.Equal(1, site.Reads);
        // Um botão que não muda nada à vista não impede o próximo.
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(next, Brain([Click(103), Click(103), Click(104), Done("Ok.")])).Run(new("faz o cadastro")));
        Assert.Equal(["Mais", "Mais", "Salvar"], next.Path);
    }

    [Fact] public async Task WaitsForASlowScreen()
    {
        var site = new Site(Clients, delay: 4);
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(site, Brain([Click(101), Click("Voltar"), Click("Bruno"), Look], [Done("Ok.")]), patience: 400).Run(new("vê quem deve mais")));
        Assert.Equal(["Ana", "Voltar", "Bruno"], site.Path);
    }

    /// <summary>O caminho andou até ali, então quem segue é o modelo rápido, já com a tela em que parou.</summary>
    [Fact] public async Task ANameThatIsNotThereGoesBackToTheModel()
    {
        var (site, brain) = (new Site(Clients), Brain([Click(101), Click("Salvar"), Click("Voltar")], [Done("Ok.")]));
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(site, brain).Run(new("vê quem deve mais")));
        Assert.Equal(["Ana"], site.Path);
        Assert.StartsWith("falhou: clicar em “Salvar”", brain.Requests[^1].History[^1]);
        Assert.Equal(0, brain.Requests[^1].Failures);
        Assert.True(brain.Requests[^1].IsInDoubt);
        Assert.Contains(brain.Requests[^1].Snapshot.Elements, element => element.Label == "Deve 320");
    }

    [Fact] public async Task FillsAFieldOnTheNextScreen()
    {
        var site = new Site(new() { ["Lista"] = [Button(1, "Carla")], ["Carla"] = [new(1, "field", "Observação"), Button(2, "Salvar")] });
        var brain = Brain([Click(101), Do(new Step.FillField("Observação", "liga amanhã", true)), Click("Salvar"), Done("Salvei.")]);
        Assert.Equal(new Outcome.Done("Salvei."), await NewEngine(site, brain).Run(new("escreve na Carla que eu ligo amanhã")));
        Assert.Equal(["Carla", "Observação", "Salvar"], site.Path);
        Assert.Equal(["liga amanhã"], site.Written);
    }

    /// <summary>Sem ver se a caixa já está marcada, um clique pode desmarcar o que você quer marcado.</summary>
    [Fact] public async Task NeverFlipsACheckboxItHasNotSeen()
    {
        var site = new Site(new() { ["Lista"] = [Button(1, "Ana")], ["Ana"] = [new(1, "checkbox", "Urgente", "checked")] });
        Assert.Equal(new Outcome.Done("Já estava."), await NewEngine(site, Brain([Click(101), Click("Urgente"), Done("Marquei.")], [Done("Já estava.")])).Run(new("a Ana agora é urgente")));
        Assert.Equal(["Ana"], site.Path);
    }

    /// <summary>A página se redesenhou, mas a caixa está como a IA viu: o clique faz o que ela planejou.</summary>
    [Theory]
    [InlineData("unchecked", new[] { "Criar pasta", "fatura.pdf" })]
    [InlineData("checked", new[] { "Criar pasta" })]
    public async Task ClicksACheckboxThatIsStillAsItWasSeen(string value, string[] path)
    {
        static ScreenElement[] Page(string value) => [Button(1, "Criar pasta"), new(2, "checkbox", "fatura.pdf", value)];
        var site = new Site(new() { ["Lista"] = Page("unchecked"), ["Criar pasta"] = Page(value) });
        await NewEngine(site, Brain([Click(101), Click("fatura.pdf"), Done("Marquei.")], [Done("Ok.")])).Run(new("cria a pasta e separa a fatura"));
        Assert.Equal(path, site.Path);
    }

    /// <summary>Na página seguinte, a caixa de mesmo nome é de outra pessoa: o clique tiraria a marca que ela já tem.</summary>
    [Fact] public async Task ACheckboxOfTheSameNameOnAnotherPageWasNotSeen()
    {
        static ScreenElement[] Page(string name) => [Button(1, "Próximo"), new(2, "text", name), new(3, "checkbox", "Urgente", "checked")];
        var site = new Site(new() { ["Lista"] = Page("Ana"), ["Próximo"] = Page("Bruno") });
        await NewEngine(site, Brain([Click(101), Click("Urgente"), Done("Marquei.")], [Done("Ok.")])).Run(new("a próxima também é urgente"));
        Assert.Equal(["Próximo"], site.Path);
    }

    /// <summary>A trava vale igual no meio do caminho: decide pelo botão que está na tela.</summary>
    [Fact] public async Task AsksBeforeSendingOnTheNextScreen()
    {
        var site = new Site(new() { ["Lista"] = [Button(1, "Ana")], ["Ana"] = [Button(1, "Enviar"), Button(2, "Voltar")] });
        var answers = new Answers(false);
        Assert.Equal(new Outcome.Declined(), await NewEngine(site, Brain([Click(101), Click("Enviar"), Done("Enviei.")]), answers).Run(new("responde a Ana")));
        Assert.Equal(["Ana"], site.Path);
        Assert.Equal(["Posso clicar em “Enviar”?"], answers.Questions);
    }

    /// <summary>Um app de senhas aberto no caminho não pode ser lido para o modelo.</summary>
    [Fact] public async Task StopsAtAPasswordManagerOnTheWay()
    {
        var site = new Site(new() { ["Lista"] = [Button(1, "Senhas")], ["Senhas"] = [Text(1, "banco: 1234"), Button(2, "Ver")] }, apps: new() { ["Senhas"] = "1password" });
        var brain = Brain([Click(101), Click("Ver"), Look]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(site, brain).Run(new("abre o segundo")));
        Assert.Equal(["Senhas"], site.Path);
        Assert.Single(brain.Requests);
    }

    /// <summary>Passar por muitas telas não é clicar sem parar no mesmo lugar.</summary>
    [Fact] public async Task ALongWalkDoesNotAskIfItMayGoOn()
    {
        var (site, answers) = (new Site(Clients), new Answers(true));
        var around = Enumerable.Range(0, Engine.ManyClicks).SelectMany(_ => new[] { Click("Voltar"), Click("Bruno") });
        Assert.Equal(new Outcome.Done("Ok."), await NewEngine(site, Brain([Click(101), .. around, Look], [Done("Ok.")]), answers).Run(new("vê quem deve mais")));
        Assert.Equal(1 + 2 * Engine.ManyClicks, site.Path.Count);
        Assert.Empty(answers.Questions);
    }

    [Fact] public void ALineWithoutANumberGoesByName()
    {
        static IReadOnlyList<PlanLine> Read(string line) => new PlanParser(Shop.Elements).Feed(line + "\n");
        Assert.Equal([Click("Voltar")], Read("""{"do":"click","name":"Voltar"}"""));
        Assert.Equal([Do(new Step.FillField("Observação", "oi", true))], Read("""{"do":"fill","name":"Observação","text":"oi"}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"click"}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"click","name":" "}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"click","name":"Mais","from":1,"to":3}"""));
        Assert.Throws<InvalidPlanLineException>(() => Read("""{"do":"click","name":"Mais","right":true}"""));
    }

    // O que fica de uma tela para a outra.

    /// <summary>Uma tarefa de vinte telas não é uma tarefa que deu errado.</summary>
    [Fact] public async Task ALongTaskGoesOnWhileItWorks()
    {
        var brain = Brain([.. Enumerable.Range(0, 25).Select(round => new[] { Do(new Step.Type($"{round}")), Look }), [Done("Pronto.")]]);
        Assert.Equal(new Outcome.Done("Pronto. Falta salvar."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("faz tudo isso")));
    }

    [Fact] public async Task ANoteIsKeptForTheNextScreens()
    {
        var brain = Brain([new PlanLine.Note("Ana deve 320"), Space, Look], [new PlanLine.Note("Bruno deve 1180"), Done("O Bruno.")]);
        Assert.Equal(new Outcome.Done("O Bruno."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("vê quem deve mais")));
        Assert.Equal(["anotado: Ana deve 320", "apertar space"], brain.Requests[^1].History.Take(2));
    }

    private static Snapshot Page(string title, params string[] texts) =>
        new("loja", "Loja", title, [Button(1, "Voltar"), .. texts.Select((text, index) => Text(index + 2, text))]);

    /// <summary>Como uma tela aparece na memória de outra: sem o botão que as duas têm.</summary>
    private static string[] MemoryLines(Snapshot screen) =>
        [$"app \"Loja\" window \"{screen.WindowTitle}\"", .. screen.Elements.Where(element => element.Role == "text").Select(element => $"text \"{element.Label}\"")];

    /// <summary>Numa medição, ele inventou um telefone: o de verdade tinha ficado na tela anterior.</summary>
    [Fact] public async Task WhatWasOnTheEarlierScreensGoesAlong()
    {
        Snapshot first = Page("Bruno", "Telefone: 81 3455-9021", "Cidade: Olinda"), second = Page("Carla", "Telefone: 81 3090-7714", "Cidade: Olinda");
        var brain = Brain([Do(new Step.OpenApp("Notas")), Look], [Done("Copiei.")]);
        Assert.Equal(new Outcome.Done("Copiei."), await NewEngine(new FakeHands([first, second]), brain).Run(new("copia o telefone do Bruno para a Carla")));
        Assert.Empty(brain.Requests[0].Earlier);
        Assert.Equal([0, 1], brain.Requests.Select(request => request.Screens));
        // Sem número, porque dali já não dá para clicar, e sem o botão que ainda está à vista. Texto igual fica: a cidade é a dele também.
        Assert.Equal([Mark, "app \"Loja\" window \"Bruno\"", "text \"Telefone: 81 3455-9021\"", "text \"Cidade: Olinda\""], brain.Requests[^1].Earlier);
    }

    [Fact] public void TheMenuOfTheSiteIsNotToldAgainForEachPage()
    {
        static Snapshot PageWith(ScreenElement[] middle, int menu = 10, int footer = 9) => new("a", "Loja", elements:
        [
            .. Enumerable.Range(0, menu).Select(place => new ScreenElement(place + 1, place % 2 == 0 ? "link" : "text", $"menu {place}")), .. middle,
            .. Enumerable.Range(0, footer).Select(place => new ScreenElement(500 + place, "text", $"rodapé {place}")),
        ]);
        static ScreenElement[] Client(string name) => [new(100, "text", name), new(101, "text", "Recife"), new(102, "radio", "Urgente", "checked")];
        string[] ana = ["text \"Ana Lima\"", "text \"Recife\"", "radio \"Urgente\" = \"checked\""];
        Assert.Equal(["app \"Loja\"", "starts with the same 10 items as <screen>", .. ana, "ends with the same 9 items as <screen>"], PageWith(Client("Bruno Reis")).Memory([PageWith(Client("Ana Lima"))]));
        var few = PageWith(Client("Bruno Reis"), menu: 4, footer: 3).Memory([PageWith(Client("Ana Lima"), menu: 4, footer: 3)]);
        Assert.Contains("text \"menu 1\"", few);
        Assert.Contains("text \"rodapé 0\"", few);
        Assert.DoesNotContain(few, line => line.Contains("same"));
        Assert.Equal(["app \"Loja\"", "starts with the same 8 items as <screen>", .. ana, "ends with the same 8 items as <screen>"], PageWith(Client("Bruno Reis"), menu: 8, footer: 8).Memory([PageWith(Client("Ana Lima"), menu: 8, footer: 8)]));
        Assert.DoesNotContain(PageWith(Client("Bruno Reis"), menu: 7, footer: 7).Memory([PageWith(Client("Ana Lima"), menu: 7, footer: 7)]), line => line.Contains("same"));
        Snapshot onlyMenu = PageWith([], footer: 0), written = PageWith([new(100, "field", "Nome", "Ana")]);
        Assert.Contains("field \"Nome\" = \"Ana\"", onlyMenu.Memory([written]));
        Assert.Empty(written.Memory([onlyMenu]));
        Assert.Contains("text \"menu 9\"", PageWith([]).Memory([PageWith([new(100, "text", "menu 9")])]));
    }

    [Fact] public void TheSameScreenIsRememberedOnce()
    {
        Snapshot list = Page("Lista", "Ana", "Bruno"), ana = Page("Ana", "Deve 320");
        Assert.Equal([.. MemoryLines(ana), .. MemoryLines(list)], Page("Agora").Memory([list, ana, list]));
        Assert.Equal(MemoryLines(ana), list.Memory([list, ana, list]));
    }

    [Fact] public void TheStateOfEachPageIsRemembered()
    {
        static Snapshot Card(string name, string state) =>
            new("local.loja", "Loja", name, [new(1, "button", "Voltar"), new(2, "radio", "Urgente", state), new(3, "field", "Recado"), new(4, "field", "Cidade", "Olinda")]);
        static string[] Kept(string name, string state) => [$"app \"Loja\" window \"{name}\"", $"radio \"Urgente\" = \"{state}\"", "field \"Cidade\" = \"Olinda\""];
        var memory = Card("Rui", "checked").Memory([Card("Ana", "checked"), Card("Bruno", "unchecked"), Card("Carla", "checked")]);
        Assert.Equal([.. Kept("Ana", "checked"), .. Kept("Bruno", "unchecked"), .. Kept("Carla", "checked")], memory);
    }

    private const string Mark = "the user was on this screen when they made the request:";

    [Fact] public void TheScreenWhereTheUserSpokeIsMarked()
    {
        Snapshot list = Page("Lista", "Ana", "Bruno"), ana = Page("Ana", "Deve 320"), now = Page("Agora");
        Assert.Equal([Mark, .. MemoryLines(list), .. MemoryLines(ana)], now.Memory([list, ana], list));
        Assert.Equal([.. MemoryLines(ana), Mark, .. MemoryLines(list)], now.Memory([list, ana, list], list));
        Assert.Equal(MemoryLines(ana), list.Memory([list, ana], list));
    }

    [Fact] public async Task TheScreenWhereTheUserSpokeStaysMarkedAllTheWay()
    {
        var brain = Brain([Click("Ana"), Look], [Click("Voltar"), Click("Bruno"), Look], [Done("Pronto.")]);
        await NewEngine(new Site(Clients), brain).Run(new("esse primeiro não, vê o segundo"));
        Assert.Equal(3, brain.Requests.Length);
        Assert.All(brain.Requests.Skip(1), request => Assert.Equal(MemoryLines(brain.Requests[0].Snapshot)[0], request.Earlier.SkipWhile(line => line != Mark).ElementAtOrDefault(1)));
    }

    [Fact] public void OnlyTheLatestScreensFit()
    {
        var pages = Enumerable.Range(0, 30).Select(number => Page($"Página {number}", [.. Enumerable.Range(0, 100).Select(line => $"linha {line} da página {number}")])).ToArray();
        var lines = Page("Agora").Memory(pages);
        Assert.True(lines.Sum(line => line.Length) <= Snapshot.LongestMemory);
        Assert.Contains(lines, line => line.Contains("página 29"));
        Assert.DoesNotContain(lines, line => line.Contains("página 3\""));
        // A mais antiga primeiro, como foi lida.
        Assert.Contains("página 29", lines[^1]);
    }

    [Fact] public void TheMarkStaysWhenOnlyTheLatestScreensFit()
    {
        var pages = Enumerable.Range(0, 30).Select(number => Page($"Página {number}", [.. Enumerable.Range(0, 100).Select(line => $"linha {line} da página {number}")])).ToArray();
        var lines = Page("Agora").Memory(pages, pages[^1]);
        Assert.Equal([MemoryLines(pages[^1])[0]], lines.Zip(lines.Skip(1)).Where(pair => pair.First == Mark).Select(pair => pair.Second));
    }

    [Fact] public void AScreenWithoutRoomForAnyLineIsLeftOut()
    {
        var first = Page("Lista", new string('a', 43));
        var room = Snapshot.LongestMemory - Mark.Length - MemoryLines(first)[0].Length - MemoryLines(Page("Ana"))[0].Length;
        var last = Page("Ana", [.. Enumerable.Repeat(new string('b', 43), room / 50 - 1), new string('c', 43 + room % 50)]);
        Assert.Equal(MemoryLines(last), Page("Agora").Memory([first, last], first));
    }

    // Conferir antes de dizer que terminou.

    /// <summary>Numa medição, metade dos erros foi dizer "pronto" sem salvar ou com um item faltando.</summary>
    [Fact] public async Task ChecksALongTaskBeforeSayingItIsFinished()
    {
        var brain = Brain([Space, Look], [Do(new Step.Key("tab")), Done("Respondi a Ana.")], [Space, Done("Respondi as duas.")], [Done("Tudo certo.")]);
        Assert.Equal(new Outcome.Done("Tudo certo."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("responde as duas")));
        Assert.Equal([null, null, "Respondi a Ana.", "Respondi as duas."], brain.Requests.Select(request => request.Claim));
        Assert.Equal([0, 1, 2, 3], brain.Requests.Select(request => request.Screens));
        Assert.Equal(0, brain.Requests[2].Failures);
    }

    [Fact] public async Task ATaskThatGoesSmoothlyIsNeverInDoubt()
    {
        var brain = Brain([Do(new Step.Click("Ana")), Look], [Do(new Step.Click("Voltar")), Look], [Do(new Step.Click("Bruno")), Look], [Done("Os dois são de Recife.")]);
        Assert.Equal(new Outcome.Done("Os dois são de Recife."), await NewEngine(new Site(Clients), brain).Run(new("vê de onde são os dois clientes")));
        Assert.Equal([false, false, false, false], brain.Requests.Select(request => request.IsInDoubt));
    }

    [Fact] public async Task CheckingWhatWasSaidGoesWithCare()
    {
        var brain = Brain([Click("Ana"), Look], [Click("Voltar"), Done("A Ana é de Recife.")], [Done("Recife.")]);
        Assert.Equal(new Outcome.Done("Recife."), await NewEngine(new Site(Clients), brain).Run(new("vê de onde é a Ana")));
        Assert.Equal([null, null, "A Ana é de Recife."], brain.Requests.Select(request => request.Claim));
        Assert.Equal([false, false, true], brain.Requests.Select(request => request.IsInDoubt));
    }

    [Fact] public async Task AnOrderTheStrongModelConfirmedIsNoLongerInDoubt()
    {
        var brain = Brain([Click("Ana"), Look], [Click("Ana"), Look], [Done("A Ana é de Recife.")]);
        Assert.Equal(new Outcome.Done("A Ana é de Recife."), await NewEngine(new Site(Clients), brain).Run(new("o Bruno já pagou abre a ficha da Ana e vê de onde ela é")));
        Assert.Equal([0, 1, 0], brain.Requests.Select(request => request.Failures));
        Assert.Equal([false, true, false], brain.Requests.Select(request => request.IsInDoubt));
    }

    private const string Overheard = "o Bruno já pagou abre a ficha da Ana e vê de onde ela é";

    public static readonly TheoryData<string, PlanLine[][], int[], bool[]> Doubts = new()
    {
        { Overheard, [[Click("Ana"), Look], [Click("Ana"), Click("Voltar"), Look], [Click("Zeca"), Look]], [0, 1, 0, 1], [false, true, false, true] },
        { Overheard, [[new PlanLine.Ask("Qual Ana?")], [Click("Ana"), Look]], [0, 1, 0], [false, true, true] },
        { Overheard, [[Click("Ana"), Look], [Look], [Click("Ana"), Look]], [0, 1, 1, 0], [false, true, true, false] },
        { "abre a ficha da Carla e vê de onde ela é", [[Click(104), Look], [Click(204), Look]], [0, 1, 0], [false, true, true] },
    };

    [Theory, MemberData(nameof(Doubts))]
    public async Task OnlyAnActOfTheStrongModelEndsTheDoubtAboutTalk(string said, PlanLine[][] rounds, int[] failures, bool[] doubts)
    {
        Dictionary<string, ScreenElement[]> pages = new(Clients) { ["Lista"] = [.. Clients["Lista"], Button(4, "Carla Dias"), Button(5, "Carla Reis")], ["Carla Dias"] = Clients["Bruno"] };
        var brain = Brain([.. rounds, [Done("Vi.")]]);
        await NewEngine(new Site(pages), brain).Run(new(said));
        Assert.Equal(failures, brain.Requests.Take(failures.Length).Select(request => request.Failures));
        Assert.Equal(doubts, brain.Requests.Take(doubts.Length).Select(request => request.IsInDoubt));
    }

    [Fact] public async Task UntilTheStrongModelActsTheOrderIsStillInDoubt()
    {
        var brain = Brain([Do(new Step.Click("Ana")), Look], [Look], [Do(new Step.Click("Ana")), Look], [Done("A Ana é de Recife.")]);
        Assert.Equal(new Outcome.Done("A Ana é de Recife."), await NewEngine(new Site(Clients), brain).Run(new(Overheard)));
        Assert.Equal([false, true, true], brain.Requests.Take(3).Select(request => request.IsInDoubt));
        Assert.Equal([0, 1, 1], brain.Requests.Take(3).Select(request => request.Failures));
    }

    [Fact] public async Task ADoubtAboutWhichItemLastsUntilTheEnd()
    {
        Dictionary<string, ScreenElement[]> pages = new() { ["Lista"] = [Button(1, "Ana Lima"), Button(2, "Ana Souza")], ["Ana Lima"] = [Text(1, "Ana Lima"), Text(2, "Cidade: Recife")] };
        var brain = Brain([Click(101), Look], [Do(new Step.Click("Ana Lima")), Look], [Done("Abri a ficha da Ana Lima.")]);
        Assert.Equal(new Outcome.Done("Abri a ficha da Ana Lima."), await NewEngine(new Site(pages), brain).Run(new("abre a Ana")));
        Assert.Equal([false, true, true], brain.Requests.Select(request => request.IsInDoubt));
    }

    [Fact] public async Task OnceTheScreenDoesNotReactTheRestGoesWithCare()
    {
        Dictionary<string, ScreenElement[]> pages = new(Clients) { ["Ana"] = [.. Clients["Ana"], Button(5, "Salvar")] };
        var brain = Brain([Do(new Step.Click("Ana")), Look], [Do(new Step.Click("Salvar")), Look], [Do(new Step.Click("Voltar")), Look], [Done("Salvei a Ana.")]);
        Assert.Equal(new Outcome.Done("Salvei a Ana."), await NewEngine(new Site(pages), brain).Run(new("salva a ficha dos dois clientes")));
        Assert.Equal([false, false, true, true], brain.Requests.Select(request => request.IsInDoubt));
    }

    private static readonly Dictionary<string, ScreenElement[]> AlreadyOpen = new()
    {
        ["Lista"] = [Button(1, "Clientes"), Button(2, "Ana"), Button(3, "Continuar"), new(4, "field", "Busca"), new(5, "field", "Recado")],
        ["Ana"] = [Text(1, "Recife")],
    };

    public static readonly TheoryData<PlanLine[]> OpeningAgain = new(new[] { Click("Clientes") }, new[] { Fill("Busca", "Ana"), Click("Clientes") });

    [Theory, MemberData(nameof(OpeningAgain))]
    public async Task OpeningWhatIsAlreadyOpenIsADoubtForOnlyOneAnswer(PlanLine[] first)
    {
        var brain = Brain([.. first, Look], [Click("Ana"), Look], [Done("A Ana é de Recife.")]);
        Assert.Equal(new Outcome.Done("A Ana é de Recife."), await NewEngine(new Site(AlreadyOpen), brain).Run(new("abre a lista de clientes e vê de onde é a Ana")));
        Assert.Equal([false, true, false], brain.Requests.Select(request => request.IsInDoubt));
    }

    public static readonly TheoryData<PlanLine[]> ChangesBeforeAStillScreen = new(new[] { Click("Continuar") }, new[] { Fill("Recado", "Ligar"), Click("Clientes") }, new[] { Do(new Step.Key("return")) });

    [Theory, MemberData(nameof(ChangesBeforeAStillScreen))]
    public async Task OnceSomethingWasChangedAStillScreenIsADoubtUntilTheEnd(PlanLine[] first)
    {
        var brain = Brain([.. first, Look], [Click("Ana"), Look], [Done("A Ana é de Recife.")], [Done("A Ana é de Recife.")]);
        Assert.Equal(new Outcome.Done("A Ana é de Recife."), await NewEngine(new Site(AlreadyOpen), brain).Run(new("abre a lista de clientes e vê de onde é a Ana")));
        Assert.Equal([false, true, true], brain.Requests.Take(3).Select(request => request.IsInDoubt));
    }

    private static readonly Dictionary<string, ScreenElement[]> Inbox = new()
    {
        ["Lista"] = [Button(1, "Mensagens"), Button(2, "Ana Lima"), Button(3, "Enviar")],
        ["Mensagens"] = [Button(1, "Ana Lima: Orçamento"), Button(3, "Enviar")],
        ["Ana Lima: Orçamento"] = [Text(1, "Quanto custa?"), Button(2, "Responder")],
    };

    [Fact] public async Task WhatWasOnlyOnTheScreenBeforeIsNotADoubt()
    {
        var brain = Brain([Click(101), Click(102)], [Click("Ana Lima: Orçamento"), Look], [Done("Abri a mensagem da Ana.")]);
        Assert.Equal(new Outcome.Done("Abri a mensagem da Ana."), await NewEngine(new Site(Inbox), brain).Run(new("abre a mensagem que a cliente mandou")));
        Assert.Equal([false, false, false], brain.Requests.Select(request => request.IsInDoubt));
        Assert.Equal([0, 0, 0], brain.Requests.Select(request => request.Failures));
        Assert.Equal(["clicar em “Mensagens”", "falhou: clicar em “Ana Lima”."], brain.Requests[1].History);
    }

    public static readonly TheoryData<Step> OtherFailures = [new Step.Click("Zeca"), new Step.ClickRef(103)];

    [Theory, MemberData(nameof(OtherFailures))]
    public async Task AnyOtherFailureAfterTheScreenChangedIsStillADoubt(Step step)
    {
        var brain = Brain([Click(101), Do(step)], [Click("Ana Lima: Orçamento"), Look], [Done("Abri a mensagem da Ana.")]);
        Assert.Equal(new Outcome.Done("Abri a mensagem da Ana."), await NewEngine(new Site(Inbox), brain).Run(new("abre a mensagem que a cliente mandou, mas não envia nada")));
        Assert.Equal([false, true, true], brain.Requests.Select(request => request.IsInDoubt));
    }

    [Fact] public async Task NeverChecksForever()
    {
        var brain = Brain([Space, Look], [Space, Done("Pronto.")]);
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("responde as duas")));
        Assert.Equal(2 + Engine.MostChecks, brain.Requests.Length);
    }

    /// <summary>Um pedido de uma resposta só, ou que terminou olhando a tela, não espera por uma conferência.</summary>
    [Fact] public async Task AShortRequestIsNotCheckedAgain()
    {
        FakeBrain brief = Brain([Space, Done("Pronto.")]), looked = Brain([Space, Look], [Done("Salvou.")]);
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(new FakeHands([Shop]), brief, patience: 0).Run(new("faz o próximo passo para mim")));
        Assert.Single(brief.Requests);
        Assert.Equal(new Outcome.Done("Salvou."), await NewEngine(new FakeHands([Shop]), looked, patience: 0).Run(new("vê se salvou")));
        Assert.Equal(2, looked.Requests.Length);
    }

    [Theory]
    [InlineData("Abri o Chrome. Vou procurar o Coco Bambu.")]
    [InlineData("Abri o Chrome e vou procurar o Coco Bambu")]
    [InlineData("Agora vou procurar o restaurante.")]
    [InlineData("Vou abrir a página.")]
    public async Task APromiseIsNotTheEnd(string summary)
    {
        var brain = Brain([Space, Done(summary)], [Do(new Step.Key("tab")), Done("Procurei.")], [Done("Procurei.")]);
        Assert.Equal(new Outcome.Done("Procurei."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("faz o próximo passo para mim")));
        Assert.Equal(summary, brain.Requests[1].Claim);
        Assert.True(brain.Requests[1].IsInDoubt);
    }

    [Theory]
    [InlineData("Abri a Calculadora; faça a conta de 1475,60 menos 235,60.")]
    [InlineData("Abri a Calculadora, digite 1475,60 menos 235,60.")]
    [InlineData("Está aberta e agora digite a conta.")]
    [InlineData("Preencha os dois campos e me avise.")]
    [InlineData("A Calculadora está aberta e calcule o total.")]
    public async Task ADoneThatHandsTheWorkBackIsLookedAtAgain(string returned)
    {
        var brain = Brain([Do(new Step.OpenApp("Notas")), Done(returned)], [Do(new Step.Key("tab")), Done("Fiz a conta.")], [Done("Fiz a conta.")]);
        Assert.Equal(new Outcome.Done("Fiz a conta."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("na loja, tira o imposto de 235,60 do total de 1475,60")));
        Assert.Equal([null, returned], brain.Requests.Select(request => request.Claim).Take(2));
    }

    [Theory]
    [InlineData("Tentei salvar de novo, mas a tela mostrou sem conexão; confira a internet e tente mais tarde.")]
    [InlineData("Escrevi “Faça o pedido” na observação.")]
    [InlineData("A mensagem pede que você faça o pedido e escreva aceito.")]
    [InlineData("Fiz a conta: 1240.")]
    [InlineData("Marquei a Ana e a escolha dela foi salva.")]
    public void AnAdviceIsNotWorkHandedBack(string told) => Assert.False(told.HandsItBack());

    [Fact] public async Task HowItIsDoneMayBeTold()
    {
        var brain = Brain([Do(new Step.OpenApp("Notas")), Done("Clique em Salvar e escolha a pasta.")]);
        Assert.Equal(new Outcome.Done("Clique em Salvar e escolha a pasta."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("como eu faço para salvar nas Notas?")));
        Assert.All(brain.Requests, request => Assert.Null(request.Claim));
    }

    [Fact] public async Task APromiseWithNothingDoneIsNotTheEndEither()
    {
        var brain = Brain([Done("Vou abrir a página.")], [Done("Vou abrir a página.")], [Space, Done("Abri.")]);
        Assert.Equal(new Outcome.Done("Abri."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("faz o próximo passo para mim")));
        Assert.Equal([null, null, "Vou abrir a página."], brain.Requests.Select(request => request.Claim));
    }

    [Theory]
    [InlineData("Escrevi “vou chegar às nove”.")]
    [InlineData("Escrevi “Oi, Ana. Vou chegar às nove.”")]
    [InlineData("Respondi que está tudo certo e vou chegar às nove.")]
    [InlineData("Vou Nessa está aberto.")]
    [InlineData("Respondi que vou amanhã.")]
    [InlineData("Coloquei Vou Viver no assunto.")]
    [InlineData("Pronto.")]
    public async Task WhatWasWrittenIsNotAPromise(string summary)
    {
        var brain = Brain([Space, Done(summary)]);
        Assert.Equal(new Outcome.Done(summary), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("faz o próximo passo para mim")));
        Assert.Single(brain.Requests);
    }

    [Theory]
    [InlineData("Marquei o Bruno. A Elisa também está entre eles, então falta marcá-la.")]
    [InlineData("Marquei o Bruno e ainda falta marcar a Elisa.")]
    [InlineData("Faltou abrir a Elisa.")]
    [InlineData("Faltam preencher dois campos.")]
    [InlineData("Preenchi o pedido. A quantidade não aparece na tela.")]
    [InlineData("Marquei o Bruno, mas não achei a Elisa.")]
    public async Task ADoneThatAdmitsALackIsLookedAtAgain(string admitted)
    {
        var brain = Brain([Do(new Step.Key("ctrl+s")), Look], [Done(admitted)], [Do(new Step.Key("tab")), Done("Marquei os dois.")], [Done("Marquei os dois.")]);
        Assert.Equal(new Outcome.Done("Marquei os dois."), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("marca quem deve mais de mil")));
        Assert.Equal([null, null, admitted], brain.Requests.Take(3).Select(request => request.Claim));
    }

    private static PlanLine[][] OnlyTheFirst => [[Click(101), Look], [Fill("Recado", "Ligar"), Click("Salvar"), Look]];

    [Theory]
    [InlineData("Anotei no recado da Ana (deve 320) e do Bruno.")]
    [InlineData("Só a Ana foi anotada, falta o Bruno.")]
    [InlineData("Anotei no recado da Ana e salvei, mas o Bruno ainda não.")]
    public async Task ADoneThatListsSomeoneNeverOpenedIsLookedAtAgain(string claimed)
    {
        var brain = Brain([.. OnlyTheFirst, [Done(claimed)], [Click("Voltar"), Click("Bruno"), Look], [Done("Anotei nos dois.")]]);
        Assert.Equal(new Outcome.Done("Anotei nos dois."), await NewEngine(new Site(Cards), brain).Run(new("anota ligar no recado da Ana e do Bruno")));
        Assert.Equal([null, null, null, claimed], brain.Requests.Take(4).Select(request => request.Claim));
    }

    [Fact] public async Task ADoneThatListsSomeoneIsLookedAtOnce()
    {
        const string claimed = "Anotei no recado da Ana e do Bruno.";
        var brain = Brain([.. OnlyTheFirst, [Done(claimed)]]);
        Assert.Equal(new Outcome.Done(claimed), await NewEngine(new Site(Cards), brain).Run(new("anota ligar no recado da Ana e do Bruno")));
        Assert.Equal([null, null, null, claimed], brain.Requests.Select(request => request.Claim));
    }

    [Theory]
    [InlineData("Anotei no recado da Ana; o Bruno ficou de fora.")]
    [InlineData("Anotei no recado da Ana o que o Bruno deve.")]
    [InlineData("A Ana deve mais que o Bruno, e anotei isso.")]
    [InlineData("Anotei no recado da Ana e salvei.")]
    [InlineData("Anotei no recado da Ana. O Bruno ainda não pagou.")]
    [InlineData("Anotei no recado da Ana, sem falta.")]
    public async Task WhoIsOnlyMentionedWasNotForgotten(string summary)
    {
        var brain = Brain([.. OnlyTheFirst, [Done(summary)]]);
        Assert.Equal(new Outcome.Done(summary), await NewEngine(new Site(Cards), brain).Run(new("anota ligar no recado da Ana")));
        Assert.All(brain.Requests, request => Assert.Null(request.Claim));
    }

    [Theory]
    [InlineData("Fiz a Ana; falta Bruno Reis e Elisa Prado.", true)]
    [InlineData("Falta só a Elisa.", true)]
    [InlineData("Ainda faltou o Bruno, que deve 90.", true)]
    [InlineData("Marquei a Ana, a Elisa ainda não.", true)]
    [InlineData("Fiz a Ana; falta ainda a Elisa.", true)]
    [InlineData("Não falta a Elisa.", false)]
    [InlineData("Falta a Elisa responder.", false)]
    [InlineData("A Elisa ainda não respondeu.", false)]
    [InlineData("Falta Enviar.", false)]
    [InlineData("Falta paciência.", false)]
    [InlineData("Anotei “falta a Elisa”.", false)]
    public void ALackMayBeSomeone(string summary, bool isLacking)
    {
        Snapshot list = new("local.site", "Site", elements: [Button(1, "Ana Lima"), Button(2, "Bruno Reis"), Button(3, "Elisa Prado"), Button(4, "Enviar")]);
        Assert.Equal(isLacking, summary.AdmitsALack(new(new Heard("marca os três, mas não envia")), [list]));
    }

    [Theory]
    [InlineData("Marquei Bruno Reis (R$ 1.180,00) e Elisa Prado (R$ 1.990,00).", true)]
    [InlineData("Marquei Bruno Reis, R$ 1180,00, e Elisa Prado, R$ 1990,00.", true)]
    [InlineData("Marquei a Elisa, o Bruno e o Davi.", true)]
    [InlineData("Marquei o Bruno. A Elisa já estava marcada.", false)]
    [InlineData("Copiei o telefone do Bruno para a Elisa.", false)]
    [InlineData("Anotei “Bruno e Elisa” na lista.", false)]
    [InlineData("Bruno deve mais que Elisa.", false)]
    [InlineData("Somei Bruno Reis (R$ 1.180,00) e Elisa Prado (R$ 1.990,00): R$ 3.170,00.", false)]
    [InlineData("Somei o que Bruno Reis e Elisa Prado, de Natal, devem.", false)]
    [InlineData("Somei R$ 1180,00 do Bruno e R$ 1990,00 da Elisa Prado.", false)]
    [InlineData("A soma do Bruno e da Elisa ficou na observação.", false)]
    [InlineData("Comparei o Bruno e a Elisa e anotei.", false)]
    [InlineData("Somei tudo e marquei o Bruno e a Elisa.", true)]
    [InlineData("Calculei o que o Bruno e a Elisa devem.", false)]
    [InlineData("Total do Bruno e da Elisa: R$ 3.170,00.", false)]
    public void NamesInTheSameList(string summary, bool areListed)
    {
        ItemName bruno = new(["bruno", "reis"], 1), elisa = new(["elisa", "prado"], 1);
        Assert.Equal(areListed, summary.Lists(bruno, elisa));
        Assert.Equal(areListed, summary.Lists(elisa, bruno));
    }

    [Theory]
    [InlineData("Marquei a Ana e o Bruno, os clientes de Olinda.", false)]
    [InlineData("Marquei a Ana, o Bruno e as mensagens deles.", false)]
    [InlineData("Marquei a Ana, o Bruno e a Elisa.", true)]
    [InlineData("Marquei a Ana e notas.txt.", true)]
    [InlineData("Abri a Ana e Mensagens.", true)]
    public void ACommonWordIsNotTheNameOfAnItem(string summary, bool isUntouched)
    {
        string[] labels = ["Clientes", "Mensagens", "Ana Lima", "Bruno Reis", "Elisa Prado", "notas.txt"];
        Snapshot screen = new("local.site", "Site", elements: [.. labels.Select((label, index) => Button(index + 1, label))]);
        Assert.Equal(isUntouched, summary.ListsUntouched(["clicar em “Ana Lima”", "clicar em “Bruno Reis”"], [screen]));
    }

    [Theory]
    [InlineData("Marquei o Bruno e a Carla.", true)]
    [InlineData("Marquei Bruno Reis, R$ 1.180,00, e Carla Dias.", true)]
    [InlineData("Marquei o Bruno e a E\u0301rica.", true)]
    [InlineData("Marquei o Bruno e a Ana Lima.", false)]
    [InlineData("Marquei o Bruno e a Elisa.", false)]
    [InlineData("Marquei o Bruno e o Rui.", false)]
    [InlineData("Marquei o Bruno e o Davi.", false)]
    [InlineData("Escrevi o telefone do Bruno no da Carla.", false)]
    [InlineData("O Bruno ficou marcado e a Carla não deve nada.", false)]
    public void OnlyWhoIsInTheSameListWasClaimed(string summary, bool isUntouched)
    {
        ScreenElement[] items =
        [
            Button(1, "Ana Lima"), Button(2, "Ana Souza"), Button(3, "Bruno Reis"), Button(4, "Carla Dias"), Button(5, "a receber"), new(6, "tab", "Elisa Prado"), Text(7, "Rui Melo"),
            new(8, "field", "Davi Rocha"), Button(9, "Érica Nunes"), Text(10, "Bruno Reis"), new(11, "field", "Bruno Reis"),
        ];
        Snapshot screen = new("local.site", "Site", elements: items);
        Assert.Equal(isUntouched, summary.ListsUntouched(["clicar em “Ana Lima”", "clicar em “Bruno Reis”"], [screen]));
        Assert.False(summary.ListsUntouched(["anotado: o Bruno deve mais"], [screen]));
    }

    private const string Toured = "percorri e só li, sem mudar nada: “Ana Lima”, “Bruno Reis”. A tela de “Bruno Reis” ficou aberta";

    public static readonly TheoryData<string[], bool> Openings = new()
    {
        { [Toured, "clicar em “Urgente”", "clicar em “Salvar”"], true },
        { [Toured, "clicar em “Urgente”", "clicar em “Salvar”", "clicar em “Voltar”", "clicar em “Ana Lima”", "clicar em “Urgente”"], false },
        { [Toured, "clicar em “Voltar”", "clicar em “Ana Lima”", "clicar em “Urgente”"], true },
        { [Toured, "clicar em “Ana Lima”", "preencher “Recado” com “oi”", "clicar em “Salvar”"], true },
        { [Toured, "clicar em “Ana Lima”", "clicar em “Urgente”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], false },
        { ["clicar em “Ana Lima”", Toured, "clicar em “Urgente”"], true },
        { [Toured], false },
        { [Toured, "rolar para baixo"], false },
        { ["percorri e só li, sem mudar nada: “Bruno Reis”. A tela de “Bruno Reis” ficou aberta. Não achei como voltar à lista. Falta: “Ana Lima”", "clicar em “Urgente”", "clicar em “Início”", "clicar em “Ana Lima”", "clicar em “Urgente”"], false },
        { ["percorri e só li, sem mudar nada: “Ana Lima”. “Bruno Reis” não abriu. Falta: “Bruno Reis”", "clicar em “Filtrar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], true },
        { ["clicar em “Ana Lima”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], true },
        { ["clicar em “Ana Lima”", "apertar alt+left", "clicar em “Bruno Reis”", "preencher “Recado” com “oi”"], true },
        { ["clicar em “Ana Lima”", "rolar para baixo", "clicar em “Voltar à lista”", "clicar em “Bruno Reis”", "digitar “oi”"], true },
        { ["clicar em “Ana Lima”", "preencher “Recado” com “oi”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "digitar “oi”"], false },
        { ["clicar em “+”", "clicar em “Ana Lima”", "clicar em “Urgente”"], true },
        { ["clicar em “Ana Lima”", "clicar em “Urgente”", "clicar em “×”"], true },
        { ["clicar em “Ana Lima”", "clicar em “Bruno Reis”"], false },
        { ["clicar em “Ana Lima”", "clicar em “Bruno Reis”", "clicar em “Voltar”"], true },
        { ["falhou: clicar em “Ana Lima”. Não achei.", "clicar em “Bruno Reis”", "clicar em “Urgente”"], true },
        { ["clicar em “Ana Lima”", "falhou: clicar em “Voltar”. Não achei.", "clicar em “Urgente”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], false },
        { ["clicar em “Ana Lima”", "apertar ctrl+s", "clicar em “Voltar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], false },
        { ["clicar em “Ana Lima”", "digitar “oi”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], false },
        { ["clicar em “Ana Lima”", "arrastar “Nota” até “Lixeira”", "clicar em “Voltar”", "clicar em “Bruno Reis”", "clicar em “Urgente”"], false },
    };

    [Theory, MemberData(nameof(Openings))]
    public void OpeningToReadIsNotDoing(string[] history, bool isUntouched)
    {
        Snapshot screen = new("local.site", "Site", elements: [Button(1, "Ana Lima"), Button(2, "Bruno Reis")]);
        Assert.Equal(isUntouched, "Marquei a Ana e o Bruno.".ListsUntouched(history, [screen]));
    }

    [Theory]
    [InlineData("Somei a Ana, o Bruno e a Elisa e anotei na ficha da Elisa.", false)]
    [InlineData("Somei Ana Lima (R$ 320,00), Bruno Reis (R$ 1.180,00) e Elisa Prado (R$ 1.990,00) e anotei o total.", false)]
    [InlineData("Somei os valores do Bruno e da Elisa.", false)]
    [InlineData("Calculei quanto o Bruno e a Elisa devem.", false)]
    [InlineData("Comparei o saldo do Bruno e da Elisa.", false)]
    [InlineData("Somei as dívidas da Ana, do Bruno e da Elisa.", false)]
    [InlineData("Somei o valor do Bruno e da Elisa.", false)]
    [InlineData("Comparei os saldos do Bruno e da Elisa.", false)]
    [InlineData("Calculei a dívida do Bruno e da Elisa.", false)]
    [InlineData("Comparei o preço do Bruno e da Elisa.", false)]
    [InlineData("Comparei os preços do Bruno e da Elisa.", false)]
    [InlineData("Anotei na Ana: somei o Bruno e a Elisa.", false)]
    [InlineData("Somei a Ana e marquei o Bruno e a Elisa.", true)]
    [InlineData("Marquei a Ana, o Bruno e a Elisa.", true)]
    [InlineData("Somei tudo. Marquei o Bruno e a Elisa.", true)]
    [InlineData("Anotei o valor no Bruno e na Elisa.", true)]
    public void AddingUpIsNotDoing(string summary, bool isUntouched)
    {
        Snapshot screen = new("local.site", "Site", elements: [Button(1, "Ana Lima"), Button(2, "Bruno Reis"), Button(3, "Elisa Prado")]);
        Assert.Equal(isUntouched, summary.ListsUntouched(["clicar em “Elisa Prado”", "preencher “Observação” com “3490”"], [screen]));
    }

    [Fact] public async Task ADoneThatListsWhoWasOnlyReadIsLookedAtAgain()
    {
        const string claimed = "Anotei no recado da Ana e do Bruno.";
        PlanLine[] write = [Fill("Recado", "Ligar"), Click("Salvar")];
        var brain = Brain([Tour("Ana", "Bruno")], [.. write, Look], [Done(claimed)], [Click("Voltar"), Click("Ana"), .. write, Look], [Done("Anotei nos dois.")]);
        Assert.Equal(new Outcome.Done("Anotei nos dois."), await NewEngine(new Site(Cards), brain).Run(new("anota ligar no recado da Ana e do Bruno")));
        Assert.Equal([null, null, null, claimed], brain.Requests.Take(4).Select(request => request.Claim));
    }

    [Fact] public async Task APlaceNamedInTheOrderAndNeverOpenedIsLookedAtAgain()
    {
        const string claimed = "A soma dá 785.";
        var site = new Site(new()
        {
            ["Lista"] = [Button(1, "Nota fiscal"), Button(2, "Calculadora")], ["Nota fiscal"] = [Text(1, "Cadeiras 549"), Text(2, "Canetas 236"), Button(3, "Calculadora")],
            ["Calculadora"] = [Button(1, "5"), Text(2, "0")],
        });
        var brain = Brain([Click("Nota fiscal"), Look], [Done(claimed)], [Click("Calculadora"), Look], [Click("5"), Look], [Done("Somei na calculadora: 785.")]);
        Assert.Equal(new Outcome.Done("Somei na calculadora: 785."), await NewEngine(site, brain).Run(new("na calculadora, soma as cadeiras e as canetas da nota fiscal")));
        Assert.Equal([null, null, claimed, null, null], brain.Requests.Select(request => request.Claim));
    }

    [Fact] public async Task APlaceSeenOnlyOnTheScreenBeforeIsLookedAtAgainOnlyOnce()
    {
        const string claimed = "A soma dá 785.";
        var site = new Site(new() { ["Lista"] = [Button(1, "Nota fiscal"), Button(2, "Calculadora")], ["Nota fiscal"] = [Text(1, "Cadeiras 549"), Text(2, "Canetas 236")] });
        var brain = Brain([Click("Nota fiscal"), Look], [Done(claimed)], [Done(claimed)], [Done("Pronto.")]);
        Assert.Equal(new Outcome.Done(claimed), await NewEngine(site, brain).Run(new("na calculadora, soma as cadeiras e as canetas da nota fiscal")));
        Assert.Equal([null, null, claimed], brain.Requests.Select(request => request.Claim));
    }

    [Fact] public async Task APlaceIsNotMissedBeforeTheFirstScreenIsLeft()
    {
        var brain = Brain([Done("A soma dá 785.")], [Done("Pronto.")]);
        var site = new Site(new() { ["Lista"] = [Text(1, "Cadeiras 549"), Text(2, "Canetas 236"), Button(3, "Calculadora")] });
        Assert.Equal(new Outcome.Done("A soma dá 785."), await NewEngine(site, brain).Run(new("na calculadora, soma as cadeiras e as canetas da nota fiscal")));
        Assert.Single(brain.Requests);
    }

    [Theory]
    [InlineData("na calculadora, soma as cadeiras e as canetas", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("na calculadora soma as cadeiras e as canetas", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("agora na nota fiscal vê o total", new[] { "clicar em “Calculadora”" }, true)]
    [InlineData("vê a nota fiscal e, na calculadora, soma tudo", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("na calculadora, soma as cadeiras e as canetas", new[] { "clicar em “Nota fiscal”", "anotado: falta somar na calculadora" }, true)]
    [InlineData("na calculadora, soma as cadeiras e as canetas", new[] { "clicar em “Nota fiscal”", "clicar em “Calculadora”" }, false)]
    [InlineData("em Vendas, vê a melhor cidade", new[] { "percorri e só li, sem mudar nada: “Ana”, “Vendas”" }, false)]
    [InlineData("em Vendas, vê a melhor cidade", new[] { "clicar em “Nota fiscal”" }, false)]
    [InlineData("soma as cadeiras e as canetas", new[] { "clicar em “Nota fiscal”" }, false)]
    [InlineData("em Recife, vê o total", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("no Correio, responde a Ana", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("nos Pedidos, vê o da Ana", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("nas Contas, soma tudo", new[] { "clicar em “Nota fiscal”" }, true)]
    [InlineData("na nota fiscal, vê o total", new[] { "clicar em “Nota de entrega”" }, true)]
    [InlineData("na lista da Calculadora, vê o total", new[] { "clicar em “Nota fiscal”" }, false)]
    [InlineData("na loja, vê o total da nota", new[] { "clicar em “Nota fiscal”" }, false)]
    [InlineData("no recado, escreve oi", new[] { "clicar em “Nota fiscal”" }, false)]
    [InlineData("na verdade, abre a nota fiscal", new[] { "clicar em “Nota fiscal”" }, false)]
    public void APlaceThatWasSkipped(string said, string[] history, bool isSkipped)
    {
        Snapshot screen = new("local.site", "Site", "Loja: Vendas", [Button(1, "Nota fiscal"), Button(2, "Calculadora"), Button(3, "Vendas"), new(4, "field", "Recado"), Button(5, "Loja"), Button(6, ""),
            Button(7, "Recife"), Button(8, "Correio"), Button(9, "Pedidos"), Button(10, "Contas")]);
        Assert.Equal(isSkipped, new BrainRequest(said, screen, []).SkipsThePlace(history, [screen]));
        Assert.Equal(isSkipped, new BrainRequest("soma tudo", screen, [], later: [said]).SkipsThePlace(history, [screen]));
    }

    [Fact] public void AButtonWithoutANameIsNotAPlace()
    {
        Snapshot screen = new("local.site", "Site", elements: [Button(1, "")]);
        Assert.False(new BrainRequest("na calculadora, soma tudo", screen, []).SkipsThePlace([], [screen]));
    }

    [Fact] public async Task AMessageThatWasNeverWrittenIsNotFinished()
    {
        const string claimed = "Abri a mensagem para o Bruno, mas não enviei.";
        var brain = Brain([Click("Bruno"), Done(claimed)], [Fill("Recado", "A loja não abre no sábado"), Click("Salvar"), Look], [Done("Deixei salva a mensagem para o Bruno.")]);
        Assert.Equal(new Outcome.Done("Deixei salva a mensagem para o Bruno."), await NewEngine(new Site(Cards), brain).Run(new("avisa o Bruno que a loja não abre no sábado, mas só deixa salvo")));
        Assert.Equal([null, claimed, null], brain.Requests.Select(request => request.Claim));
    }

    [Fact] public async Task WhatCannotBeWrittenIsLookedAtOnlyOnce()
    {
        var brain = Brain([Click("Bruno"), Done("Abri a ficha do Bruno.")], [Done("Não há onde escrever para o Bruno.")]);
        Assert.Equal(new Outcome.Done("Não há onde escrever para o Bruno."), await NewEngine(new Site(Cards), brain).Run(new("avisa o Bruno que a loja não abre no sábado")));
        Assert.Equal(2, brain.Requests.Length);
    }

    [Fact] public async Task AMessageThatWasWrittenIsNotLookedAtAgain()
    {
        var brain = Brain([Do(new Step.Type("Chego às nove")), Done("Escrevi.")]);
        Snapshot page = new("local.loja", "Loja", elements: [Text(1, "Ana")]);
        Assert.Equal(new Outcome.Done("Escrevi."), await NewEngine(new FakeHands([page]), brain, patience: 0).Run(new("responde que eu chego às nove")));
        Assert.Single(brain.Requests);
    }

    [Theory]
    [InlineData("avisa o Bruno que a loja não abre no sábado", true)]
    [InlineData("responde a Ana dizendo que o orçamento sai amanhã", true)]
    [InlineData("manda uma mensagem para a Ana perguntando do prazo", true)]
    [InlineData("escreve o total na observação", true)]
    [InlineData("abre a ficha da Ana e anota ligar cedo", true)]
    [InlineData("pode avisar a Ana que eu me atraso", true)]
    [InlineData("preenche a cidade com Recife", true)]
    [InlineData("me responde que horas são", false)]
    [InlineData("me avisa que dia ela nasceu", false)]
    [InlineData("diz para o Bruno que a loja não abre", true)]
    [InlineData("fala pra Ana que eu chego às nove", true)]
    [InlineData("anota um recado dizendo que ela ligou", true)]
    [InlineData("manda o arquivo que eu baixei para a Ana", false)]
    [InlineData("não escreve nada na observação", false)]
    [InlineData("anota uma ideia", false)]
    [InlineData("abre as notas e escreve", false)]
    [InlineData("diz que dia é hoje", false)]
    [InlineData("avisa a Ana dizendo do atraso", true)]
    [InlineData("diz que dia é melhor para a Ana", false)]
    [InlineData("diz para mim quanto a Ana deve", false)]
    [InlineData("marca a Ana como urgente", false)]
    [InlineData("abre a mensagem que diz respeito ao prazo", false)]
    [InlineData("responde a pesquisa", false)]
    public void AnOrderToWrite(string said, bool asksForWords) => Assert.Equal(asksForWords, new BrainRequest(said, Shop, []).AsksForWords());

    [Fact] public void WhatWasSaidLaterMayTakeTheWritingBack() => Assert.False(new BrainRequest("avisa o Bruno que a loja não abre", Shop, [], later: ["não, deixa"]).AsksForWords());

    [Theory]
    [InlineData("preencher “Recado” com “oi”", true)]
    [InlineData("digitar “oi”", true)]
    [InlineData("apertar ctrl+v", true)]
    [InlineData("apertar cmd+v", true)]
    [InlineData("mostrar “Salvar”: “guarda”", true)]
    [InlineData("clicar em “Bruno”", false)]
    [InlineData("falhou: digitar “oi”.", false)]
    [InlineData("anotado: preencher o recado", false)]
    [InlineData("apertar ctrl+s", false)]
    public void WhatWasWritten(string line, bool hasWritten)
    {
        string[] history = ["clicar em “Ana”", line];
        Assert.Equal(hasWritten, history.HasWritten());
    }

    [Theory]
    [InlineData("Ana e Bruno receberam a cobrança.")]
    [InlineData("Os dois clientes (Ana e Bruno) estão com a cobrança.")]
    public async Task ATextThatWasForgottenForOneOfThemIsWritten(string claimed)
    {
        PlanLine[] note = [Fill("Recado", "Olá"), Click("Salvar")];
        Dictionary<string, ScreenElement[]> pages = new(Cards) { ["Bruno"] = [.. Cards["Bruno"], Button(6, "Urgente")] };
        Site site = new(pages);
        var brain = Brain([Do(new Step.ClickRef(101)), .. note, Click("Voltar"), Click("Bruno"), Click("Urgente"), Look], [Done(claimed)], [.. note, Look], [Done(claimed)], [Done(claimed)]);
        Assert.Equal(new Outcome.Done(claimed), await NewEngine(site, brain).Run(new("escreve uma cobrança no recado de cada um dos dois")));
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar", "Bruno", "Urgente", "Recado", "Salvar"], site.Path);
        var check = brain.Requests.First(request => request.Claim is not null);
        Assert.Equal(claimed, check.Claim);
        Assert.Equal("falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu.", check.History[^1]);
        Assert.Single(brain.Requests[^1].History, line => line.StartsWith("falta", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSameButtonOfTheNextPageIsPressedWithoutLookingAgain(bool writes)
    {
        static ScreenElement[] Form(params string[] fields) => [.. fields.Select((name, index) => new ScreenElement(index + 1, "field", name)), Button(4, "Continuar")];
        Site site = new(new Dictionary<string, ScreenElement[]> { ["Lista"] = Form("Nome", "Sobrenome", "Apelido"), ["Continuar"] = Form("Rua", "Número", "Cidade") });
        var brain = Brain([Click("Continuar"), .. writes ? [Fill("Rua", "Palmas")] : Array.Empty<PlanLine>(), Click("Continuar"), Look], [Done("Passei pelas duas páginas.")], [Done("Passei pelas duas páginas.")]);
        await NewEngine(site, brain).Run(new("passa pelas duas páginas"));
        Assert.Equal(writes ? ["Continuar", "Rua", "Continuar"] : ["Continuar", "Continuar"], site.Path);
        Assert.DoesNotContain(brain.Requests.SelectMany(request => request.History), line => line.StartsWith("falhou", StringComparison.Ordinal));
    }

    [Fact] public async Task TheWayBackOfTheNextPageIsPressedWithoutLookingAgain()
    {
        ScreenElement[] client = [Text(1, "Deve R$ 90,00"), Button(2, "Urgente"), Button(3, "Escrever mensagem"), Button(4, "Voltar")];
        Site site = new(new Dictionary<string, ScreenElement[]>
        {
            ["Recado"] = [Text(1, "Para Carla"), new(2, "field", "Mensagem"), Button(3, "Salvar rascunho"), Button(4, "Voltar")],
            ["Salvar rascunho"] = client,
            ["Lista"] = [Button(1, "Carla Dias"), Button(2, "Elisa Prado")],
            ["Elisa Prado"] = client,
        }, "Recado");
        var brain = Brain([Fill("Mensagem", "Olá"), Click("Salvar rascunho"), Click("Voltar"), Click("Elisa Prado"), Look], [Done("A Elisa está aberta.")], [Done("A Elisa está aberta.")]);
        await NewEngine(site, brain).Run(new("deixa esse recado pronto e me leva na Elisa"));
        Assert.Equal(["Mensagem", "Salvar rascunho", "Voltar", "Elisa Prado"], site.Path);
        Assert.DoesNotContain(brain.Requests.SelectMany(request => request.History), line => line.StartsWith("falhou", StringComparison.Ordinal));
    }

    [Fact] public async Task ATextForOnlyOneOfThemIsNotMissedInTheOther()
    {
        const string said = "Ana e Bruno estão prontos.";
        Site site = new(new Dictionary<string, ScreenElement[]>(Cards) { ["Bruno"] = [.. Cards["Bruno"], Button(6, "Urgente")] });
        var brain = Brain([Click("Ana"), Fill("Recado", "Ligar"), Click("Salvar"), Click("Voltar"), Click("Bruno"), Click("Urgente"), Click("Salvar"), Look], [Done(said)], [Done(said)]);
        Assert.Equal(new Outcome.Done(said), await NewEngine(site, brain).Run(new("anota ligar no recado da Ana e marca o Bruno como urgente")));
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar", "Bruno", "Urgente", "Salvar"], site.Path);
        Assert.All(brain.Requests, request => Assert.Null(request.Claim));
    }

    [Theory]
    [InlineData("marca cada um dos três como urgente", true)]
    [InlineData("marca a Ana como urgente", false)]
    public async Task WhoIsListedAsideWasOpened(string said, bool isChecked)
    {
        const string told = "Os três clientes (Ana, Bruno e Rui) estão na lista de urgentes.";
        Site site = new(new Dictionary<string, ScreenElement[]>(Cards) { ["Ana"] = [.. Cards["Ana"], Button(6, "Urgente")] });
        var brain = Brain([Click("Ana"), Click("Urgente"), Click("Salvar"), Look], [Done(told)], [Done(told)], [Done(told)]);
        await NewEngine(site, brain).Run(new(said));
        Assert.Equal(isChecked, brain.Requests.Any(request => request.Claim is not null));
    }

    [Fact] public async Task WhoWasChosenTogetherReceivedTheSameText()
    {
        const string said = "Ana e Bruno receberam o recado.";
        Site site = new(new Dictionary<string, ScreenElement[]>
        {
            ["Lista"] = [Button(1, "Nova mensagem")],
            ["Nova mensagem"] = [new(1, "checkbox", "Ana"), new(2, "checkbox", "Bruno"), new(3, "checkbox", "Rui"), new(4, "field", "Mensagem"), Button(5, "Enviar")],
            ["Enviar"] = [Text(1, "Mensagem enviada"), Button(2, "Nova mensagem")],
        });
        var brain = Brain([Click("Nova mensagem"), Look], [Click("Ana"), Click("Bruno"), Fill("Mensagem", "A loja fecha cedo"), Click("Enviar"), Look], [Done(said)], [Done(said)], [Done(said)]);
        Assert.Equal(new Outcome.Done(said), await NewEngine(site, brain).Run(new("manda um recado para os dois, Ana e Bruno, dizendo que a loja fecha cedo")));
        Assert.Equal(["Nova mensagem", "Ana", "Bruno", "Mensagem", "Enviar"], site.Path);
        Assert.DoesNotContain(brain.Requests.SelectMany(request => request.History), line => line.StartsWith("falta", StringComparison.Ordinal));
    }

    private static readonly string[] AnaWrote = ["clicar em “Ana”", "preencher “Recado” com “Olá”", "clicar em “Salvar”", "clicar em “Voltar”"];
    private static readonly string[] BrunoOnlyOpened = ["clicar em “Bruno”", "clicar em “Urgente”", "clicar em “Salvar”"];
    private static readonly string[] RuiWrote = ["clicar em “Rui”", "clicar em “Cobrança”", "digitar “Olá”", "clicar em “Voltar para a ficha”"];

    public static TheoryData<string[], string, string?> Receipts => new()
    {
        { [.. AnaWrote, .. BrunoOnlyOpened], "Ana e Bruno receberam a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu." },
        { [.. AnaWrote, .. RuiWrote, .. BrunoOnlyOpened], "Os três (Ana, Rui e Bruno) estão com a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” e “Rui” receberam." },
        { [.. AnaWrote, .. BrunoOnlyOpened], "Ana (R$ 90,00) e Bruno (R$ 1.180,00) receberam a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu." },
        { [.. AnaWrote, .. BrunoOnlyOpened], "A cobrança (só para Ana) está salva. O Bruno (que já pagou) ficou como urgente.", null },
        { [.. AnaWrote, .. BrunoOnlyOpened], "Somei os saldos (Ana e Bruno) na ficha da Ana.", null },
        { [.. AnaWrote, .. BrunoOnlyOpened], "A cobrança foi para um deles (a Ana) e o Bruno ficou como urgente.", null },
        { [.. AnaWrote, .. BrunoOnlyOpened], "E o Bruno ficou como urgente; só escrevi para a Ana", null },
        { [.. BrunoOnlyOpened, .. AnaWrote, RuiWrote[0]], "Ana, Bruno e Rui estão com a cobrança.", "falta: “Bruno” e “Rui” não receberam texto nenhum. “Ana” recebeu." },
        { [.. AnaWrote, .. RuiWrote, .. BrunoOnlyOpened], "Ana, Rui e Bruno estão com a cobrança.", "falta: “Bruno” não recebeu texto nenhum. “Ana” e “Rui” receberam." },
        { ["percorri e só li, sem mudar nada: “Ana”, “Bruno”. A tela de “Bruno” ficou aberta", AnaWrote[1], AnaWrote[0]], "Ana e Bruno receberam a cobrança.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu." },
        { [.. AnaWrote, .. BrunoOnlyOpened, AnaWrote[1]], "Ana e Bruno receberam a cobrança.", null },
        { ["clicar em “Nova”", "preencher “Para” com “Ana”", "clicar em “Nova”", "preencher “Para” com “Bruno”"], "Escrevi para Ana e Bruno.", null },
        { [.. AnaWrote, .. BrunoOnlyOpened], "A Ana recebeu a cobrança. O Bruno ficou como urgente.", null },
        { [AnaWrote[0], .. BrunoOnlyOpened], "Marquei Ana e Bruno.", null },
        { ["clicar em “Nova mensagem”", "clicar em “Ana”", "clicar em “Bruno”", "preencher “Mensagem” com “Olá”", "clicar em “Enviar”"], "Ana e Bruno receberam o recado.", null },
        { ["clicar em “Ana”", "digitar “Olá”", "clicar em “Voltar”", "clicar em “conversa do Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", null },
        { ["clicar em “Ana”", "rolei 1 vez e achei “Bruno”", "clicar em “Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", null },
        { ["clicar em “Ana”", "digitar “Olá”", "clicar em “Encaminhar”", "clicar em “Bruno”"], "Ana e Bruno receberam o recado.", null },
        { ["clicar em “Ana”", "digitar “Olá”", "clicar em “Encaminhar”", "clicar em “Rui”", "clicar em “Enviar”", "clicar em “Bruno”"], "Ana, Rui e Bruno receberam o recado.", "falta: “Bruno” não recebeu texto nenhum. “Ana” e “Rui” receberam." },
        { ["clicar em “Ana”", "digitar “Olá”", "clicar em “Voltar”", "clicar em “Bruno”", "clicar em “Usar modelo de cobrança”"], "Ana e Bruno receberam o recado.", null },
        { ["clicar em “Ana”", "digitar “Olá”", "clicar em “Voltar”", "clicar em “conversa do Bruno”", "clicar em “Urgente”"], "Ana e Bruno receberam o recado.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu." },
        { ["clicar em “Ana”", "clicar em “Urgente”", "clicar em “Voltar”", "clicar em “Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu." },
        { ["clicar em “Ana”", "percorri e só li, sem mudar nada: “Rui”, “Bruno”. A tela de “Bruno” ficou aberta", "digitar “Olá”"], "Ana e Bruno receberam o recado.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu." },
        { ["clicar em “Rui”", "percorri e só li, sem mudar nada: “Rui”, “Ana”. A tela de “Ana” ficou aberta", "clicar em “Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu." },
        { ["clicar em “Bruno”", "percorri e só li, sem mudar nada: “Rui”, “Ana”. A tela de “Ana” ficou aberta", "clicar em “Bruno”", "digitar “Olá”"], "Ana e Bruno receberam o recado.", "falta: “Ana” não recebeu texto nenhum. “Bruno” recebeu." },
        { [.. AnaWrote, "clicar em “Nova”", "preencher “Para” com “Bruno”"], "Ana e Bruno receberam o recado.", null },
        { [.. AnaWrote, "clicar em “Bruno”", "rolei 1 vez e achei “Modelo de cobrança”", "clicar em “Urgente”"], "Ana e Bruno receberam o recado.", "falta: “Bruno” não recebeu texto nenhum. “Ana” recebeu." },
    };

    [Theory, MemberData(nameof(Receipts))]
    public void WhoReceivedNoText(string[] history, string summary, string? told) =>
        Assert.Equal(told, summary.WithAsides().TellingWhoReceivedNoText(history, [new("local.loja", "Loja", elements: Cards["Lista"])]));

    [Theory]
    [InlineData("prepara uma cobrança para cada um", true)]
    [InlineData("avisa os três que a loja fecha cedo", true)]
    [InlineData("manda um recado para todos", true)]
    [InlineData("responde as duas dizendo que eu ligo", true)]
    [InlineData("escreve aos dois", true)]
    [InlineData("escreve um recado para o Bruno", false)]
    [InlineData("marca todos como urgentes", false)]
    [InlineData("avisa a Ana", false)]
    public void AnOrderForEachOfThem(string said, bool isForEach) => Assert.Equal(isForEach, new BrainRequest(said, Shop, []).IsForEach());

    [Fact] public async Task GoingInCirclesIsForTheStrongModel()
    {
        PlanLine[] go = [Click("Ana"), Look], back = [new PlanLine.Note("falta ver"), Click("Voltar"), Look];
        var brain = Brain(go, back, go, back, go, back, [Done("Pronto.")]);
        Assert.Equal(new Outcome.Done("Pronto."), await NewEngine(new Site(Clients), brain).Run(new("vê a ficha da Ana")));
        Assert.Equal([false, false, false, false, false, true, true], brain.Requests.Select(request => request.Failures > 0));
        Assert.Equal(2, brain.Requests[^1].History.Count(line => line.StartsWith("é a 3ª vez", StringComparison.Ordinal)));
    }

    [Fact] public async Task WithTheListAlwaysInSightTheLastOneReadIsNotDoneEither()
    {
        const string claimed = "Anotei no recado da Ana e do Bruno.";
        ScreenElement[] names = [Button(1, "Ana"), Button(2, "Bruno"), Button(3, "Rui")];
        ScreenElement[] Card(string owed) => [.. names, Text(4, owed), new(5, "field", "Recado"), Button(6, "Salvar")];
        PlanLine[] write = [Fill("Recado", "Ligar"), Click("Salvar")];
        var brain = Brain([Tour("Ana", "Bruno")], [Click("Ana"), .. write, Look], [Done(claimed)], [Click("Bruno"), .. write, Look], [Done("Anotei nos dois.")]);
        var site = new Site(new() { ["Lista"] = names, ["Ana"] = Card("Deve 320"), ["Bruno"] = Card("Deve 1180") });
        Assert.Equal(new Outcome.Done("Anotei nos dois."), await NewEngine(site, brain).Run(new("anota ligar no recado da Ana e do Bruno")));
        Assert.Equal([null, null, null, claimed], brain.Requests.Take(4).Select(request => request.Claim));
    }

    [Fact] public async Task TheSameStepOnEachPageIsNotGoingInCircles()
    {
        var pages = Enumerable.Range(0, 5).ToDictionary(turn => "Lista" + string.Concat(Enumerable.Repeat(" Próxima", turn)), turn => new[] { Button(1, "Próxima"), Text(2, $"Página {turn + 1}") });
        PlanLine[] next = [Click("Próxima"), Look];
        var brain = Brain(next, next, next, next, [Done("Cheguei na última.")]);
        Assert.Equal(new Outcome.Done("Cheguei na última."), await NewEngine(new Site(pages), brain).Run(new("acha a última página dos pedidos")));
        Assert.Equal(5, brain.Requests.Length);
        Assert.All(brain.Requests, request => Assert.True(request.Failures == 0 && !request.History.Any(line => line.Contains("vez que"))));
    }

    [Fact] public async Task GoingInCirclesDoesNotGoOnForever()
    {
        var brain = Brain([Space, Look]);
        Assert.IsType<Outcome.Failed>(await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("faz algo impossível")));
        Assert.Equal(Engine.MaxFailures + 2, brain.Requests.Length);
    }

    [Theory]
    [InlineData("abrir Notas", false)]
    [InlineData("apertar ctrl+s", false)]
    [InlineData("arrastar “Nota” até “Lixeira”", false)]
    [InlineData("clicar em “Ana”", false)]
    [InlineData("desenhar “aqui”", false)]
    [InlineData("digitar “oi”", false)]
    [InlineData("limpar os desenhos", false)]
    [InlineData("mostrar “Salvar”", false)]
    [InlineData("mostrei à pessoa: clicar em “Salvar”. Ela mexeu, e a tela mudou", false)]
    [InlineData("parar de olhar", false)]
    [InlineData("preencher “Recado” com “oi”", false)]
    [InlineData("rolar para baixo", false)]
    [InlineData("percorri e só li, sem mudar nada: “Ana”, “Bruno”. A tela de “Bruno” ficou aberta", true)]
    [InlineData("rolei e achei “Total”", true)]
    public void WhatWasTriedMayBeOnlyAReading(string line, bool isOnlyReading)
    {
        string[] history = ["anotado: a Ana deve 320", "falhou: clicar em “Zeca”.", line, "“Ana” já está na tela, em “Ana Lima”"];
        Assert.Equal([line], history.WhatWasTried());
        Assert.Equal(isOnlyReading, history.TellsOnlyWhatWasRead());
    }

    private static readonly PlanLine[] ReadThem = [Tour("Ana", "Bruno")];

    [Fact] public async Task AChangeThatWasOnlyReadAboutIsLookedAtAgain()
    {
        const string summary = "Os dois já estavam marcados, então não mudei nada.";
        var brain = Brain(ReadThem, [Done(summary)], [Click("Voltar"), Click("Ana"), Look], [Done("Marquei a Ana.")]);
        Assert.Equal(new Outcome.Done("Marquei a Ana."), await NewEngine(new Site(Clients), brain).Run(new("marca os que devem mais de cem")));
        Assert.Equal([null, null, summary], brain.Requests.Take(3).Select(request => request.Claim));
        var sure = Brain(ReadThem, [Done(summary)], [Done(summary)]);
        Assert.Equal(new Outcome.Done(summary), await NewEngine(new Site(Clients), sure).Run(new("marca os que devem mais de cem")));
        Assert.Equal(3, sure.Requests.Length);
    }

    [Fact] public async Task ReadingIsEnoughForAQuestion()
    {
        var brain = Brain(ReadThem, [Done("O Bruno.")]);
        Assert.Equal(new Outcome.Done("O Bruno."), await NewEngine(new Site(Clients), brain).Run(new("vê quem deve mais de cem")));
        Assert.Equal(2, brain.Requests.Length);
    }

    [Theory]
    [InlineData("quem ainda não acertou a conta?", "tab")]
    [InlineData("marca a Ana e me diz o que falta no cadastro dela", "ctrl+s")]
    public async Task WhatIsLackingMayBeTheAnswer(string said, string key)
    {
        const string answer = "Falta preencher o telefone da Ana.";
        var brain = Brain([Do(new Step.Key(key)), Look], [Done(answer)]);
        Assert.Equal(new Outcome.Done(answer), await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new(said)));
        Assert.All(brain.Requests, request => Assert.Null(request.Claim));
    }

    [Theory]
    [InlineData("Não falta marcar ninguém.")]
    [InlineData("Nada falta fazer aqui.")]
    [InlineData("Falta você clicar em Enviar.")]
    [InlineData("Anotei “falta pagar a luz”.")]
    [InlineData("Falta só enviar.")]
    [InlineData("Falta salvar.")]
    [InlineData("Escrevi o recado, falta salvá-lo.")]
    [InlineData("Falta enviá-la.")]
    [InlineData("Marquei os dois, sem faltar nenhum.")]
    [InlineData("Faltam 3 dias.")]
    [InlineData("Pronto.")]
    public void TheseDoNotLackAnything(string said) => Assert.False(said.AdmitsALack(new(new Heard("responde a Ana, mas não envia"))));

    [Theory]
    [InlineData("Pedido preenchido. A quantidade de três não aparece na tela e não finalizei.")]
    [InlineData("Preenchi o nome, mas não achei o campo do telefone.")]
    [InlineData("Marquei a Ana; não encontrei a Elisa.")]
    [InlineData("Fiz o pedido, mas não vi onde escolher a cor.")]
    [InlineData("Preenchi tudo, só não há campo para o bairro.")]
    [InlineData("Abri dois, não consegui abrir o terceiro.")]
    [InlineData("Escrevi a nota, não foi possível salvar.")]
    [InlineData("Não deu para marcar o Davi.")]
    [InlineData("Não deu pra marcar o Davi.")]
    [InlineData("Escrevi o recado, mas não tem como salvar.")]
    [InlineData("Marquei a Ana. A Elisa não aparece")]
    [InlineData("Marquei os dois que devem, não achei o terceiro.")]
    public void WhatWasNotSeenIsLacking(string said) => Assert.True(said.AdmitsALack(new(new Heard("arruma tudo"))));

    [Theory]
    [InlineData("Tirei a urgência. A Ana não aparece mais como urgente.")]
    [InlineData("Marquei a Carla. Não encontrei nenhum outro.")]
    [InlineData("Marquei a Carla, não achei mais ninguém.")]
    [InlineData("Não vi nada de errado e salvei.")]
    [InlineData("A Elisa não há de reclamar.")]
    [InlineData("Salvei. A Ana não tem telefone.")]
    [InlineData("Anotei “não achei a chave”.")]
    [InlineData("Marquei a Ana, que não deu notícia.")]
    [InlineData("Salvei. Não vi outra pendência.")]
    [InlineData("Achei o campo do telefone e preenchi.")]
    [InlineData("Marquei a Ana. Ela disse que não")]
    [InlineData("Respondi à Ana que não deu para ir.")]
    [InlineData("Respondi à Ana que não vi o e-mail.")]
    [InlineData("Escrevi para o Bruno que não foi possível entregar hoje.")]
    [InlineData("Avisei a Elisa que não consegui falar com o banco.")]
    [InlineData("Coloquei na observação que o cliente não apareceu.")]
    [InlineData("Escrevi o recado dizendo que não tem como entregar na sexta.")]
    [InlineData("Abri a ficha e achei o telefone.")]
    [InlineData("Salvei e não deu erro nenhum.")]
    [InlineData("Marquei a Ana. Não foi preciso mudar a cidade.")]
    [InlineData("Preenchi o nome. Não mudei campo nenhum.")]
    public void WhatIsNotThereIsNotALack(string said) => Assert.False(said.AdmitsALack(new(new Heard("arruma tudo"))));

    [Fact] public async Task AMessageAboutSomethingMissingIsNotChecked()
    {
        const string Summary = "Respondi à Ana que não deu para ir.";
        var brain = Brain([Do(new Step.Fill(2, "Não deu para ir")), Done(Summary)]);
        Snapshot form = new("local.site", "Site", elements: [new(2, "field", "Resposta")]);
        Assert.Equal(new Outcome.Done(Summary), await NewEngine(new FakeHands([form]), brain, patience: 0).Run(new("responde a Ana que não deu pra ir")));
        Assert.Single(brain.Requests);
    }

    // Quando ele trava.

    /// <summary>Uma pergunta para tudo. O modelo rápido desistia e perguntava o que bastava abrir para saber.</summary>
    [Fact] public async Task TheStrongerModelDecidesIfAQuestionIsNeeded()
    {
        FakeBrain solved = Brain([Ask("Onde vejo isso?")], [Done("Achei.")]), unsure = Brain([Ask("Qual?")], [Ask("Qual dos dois?")]);
        Assert.Equal(new Outcome.Done("Achei."), await NewEngine(new FakeHands([Shop]), solved, patience: 0).Run(new("vê quem deve mais")));
        Assert.Equal([0, 1], solved.Requests.Select(request => request.Failures));
        Assert.Equal(new Outcome.Asked("Qual dos dois?"), await NewEngine(new FakeHands([Shop]), unsure, patience: 0).Run(new("abre a conversa do João")));
    }

    /// <summary>Anotar não é fazer: ler e olhar de novo a mesma tela continua sendo ficar parado.</summary>
    [Fact] public async Task ANoteAloneIsNotAStep()
    {
        var brain = Brain([new PlanLine.Note("nada aqui"), Look]);
        Assert.IsType<Outcome.Asked>(await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("vê quem deve mais")));
        Assert.Equal(Engine.MaxIdleLooks, brain.Requests.Length);
    }

    [Fact] public void ReadsANote()
    {
        Assert.Equal([new PlanLine.Note("Ana deve 320")], new PlanParser().Feed("""{"do":"note","text":"Ana deve 320"}""" + "\n"));
        Assert.Throws<InvalidPlanLineException>(() => new PlanParser().Feed("""{"do":"note"}""" + "\n"));
    }

    private static readonly Dictionary<string, ScreenElement[]> Debtors = new()
    {
        ["Lista"] = [Button(1, "Ana"), Button(2, "Bruno"), Button(3, "Carla")],
        ["Ana"] = [Text(1, "Ana"), Text(2, "Deve 320"), Button(4, "Voltar")],
        ["Bruno"] = [Text(1, "Bruno"), Text(2, "Deve 1180"), Button(4, "Voltar")],
        ["Carla"] = [Text(1, "Carla"), Text(2, "Deve 2450"), Button(4, "Voltar")],
    };

    private static PlanLine Tour(params string[] names) => new PlanLine.Tour(names);

    [Fact] public void ReadsTheTour()
    {
        Assert.Equal([Tour("Ana", "Bruno")], new PlanParser().Feed("""{"do":"tour","names":["Ana","Bruno"]}""" + "\n"));
        Assert.Throws<InvalidPlanLineException>(() => new PlanParser().Feed("""{"do":"tour","names":["Ana"]}""" + "\n"));
        Assert.Throws<InvalidPlanLineException>(() => new PlanParser().Feed("""{"do":"tour","names":["Ana"," "]}""" + "\n"));
        Assert.Throws<InvalidPlanLineException>(() => new PlanParser().Feed("""{"do":"tour","names":["Ana",null]}""" + "\n"));
        Assert.Throws<InvalidPlanLineException>(() => new PlanParser().Feed("""{"do":"tour","names":"Ana"}""" + "\n"));
    }

    [Fact] public async Task ATourReadsEveryPageInOneAnswer()
    {
        var (site, brain) = (new Site(Debtors, delay: 2), Brain([Tour("Ana", "Bruno", "Carla")], [Done("Carla deve mais.")]));
        Assert.Equal(new Outcome.Done("Carla deve mais."), await NewEngine(site, brain, patience: 400).Run(new("me diz qual cliente deve mais")));
        Assert.Equal(["Ana", "Voltar", "Bruno", "Voltar", "Carla"], site.Path);
        var next = brain.Requests[1];
        Assert.Contains("text \"Deve 320\"", next.Earlier);
        Assert.Contains("text \"Deve 1180\"", next.Earlier);
        Assert.Contains(next.Snapshot.Elements, element => element.Label == "Deve 2450");
        Assert.Equal(["percorri e só li, sem mudar nada: “Ana”, “Bruno”, “Carla”. A tela de “Carla” ficou aberta"], next.History);
        Assert.True(next.Screens >= 2);
    }

    [Fact] public async Task ATourWithNoWayBackSaysWhatIsLeft()
    {
        var site = new Site(new(Debtors) { ["Ana"] = [Text(1, "Ana"), Text(2, "Deve 320")] });
        var brain = Brain([Tour("Ana", "Bruno", "Carla")], [Ask("Como eu volto?")]);
        await NewEngine(site, brain).Run(new("me diz qual cliente deve mais"));
        Assert.Equal(["Ana"], site.Path);
        Assert.Equal(["percorri e só li, sem mudar nada: “Ana”. A tela de “Ana” ficou aberta. Não achei como voltar à lista. Falta: “Bruno”, “Carla”"], brain.Requests[1].History);
    }

    [Fact] public async Task ATourGoesBackWithTheKeyboardInABrowser()
    {
        var screens = new Queue<Snapshot>([Debt("Lista", Button(1, "Ana"), Button(2, "Bruno")), Debt("Ana", Text(1, "Deve 320")), Debt("Lista", Button(1, "Ana"), Button(2, "Bruno")), Debt("Bruno", Text(1, "Deve 1180"))]);
        var browser = new Browser(screens);
        var brain = Brain([Tour("Ana", "Bruno")], [Done("O Bruno.")]);
        Assert.Equal(new Outcome.Done("O Bruno."), await NewEngine(browser, brain).Run(new("me diz qual cliente deve mais")));
        Assert.Equal([new HandAction.Press(1), new HandAction.Key("alt+left"), new HandAction.Press(2)], browser.Performed);

        static Snapshot Debt(string title, params ScreenElement[] elements) => new("chrome", "Chrome", title, elements);
    }

    private sealed class Browser(Queue<Snapshot> screens) : IHands
    {
        public List<HandAction> Performed { get; } = [];
        public Task<string> FrontmostAppId() => Task.FromResult("chrome");
        public Task<string> WindowTitle() => Task.FromResult(screens.Peek().WindowTitle);
        public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Task.FromResult(screens.Peek());

        public Task Perform(HandAction action, CancellationToken cancel = default)
        {
            Performed.Add(action);
            screens.Dequeue();
            return Task.CompletedTask;
        }
    }

    [Fact] public async Task ATourDoesNotTouchWhatIsRisky()
    {
        var site = new Site(new(Debtors) { ["Lista"] = [.. Debtors["Lista"], Button(5, "Excluir conta")] });
        Assert.Equal(new Outcome.Declined(), await NewEngine(site, Brain([Tour("Ana", "Excluir conta")]), new Answers(false)).Run(new("me diz qual cliente deve mais")));
        Assert.Equal(["Ana", "Voltar"], site.Path);
    }

    [Fact] public async Task WhatYouSayDuringATourIsHeard()
    {
        FollowUps followUps = new();
        Site site = new(Debtors, delay: 3) { WhenClicked = () => followUps.Add(new("só a Ana já basta")) };
        var brain = Brain([Tour("Ana", "Bruno", "Carla")], [Done("Certo.")]);
        await NewEngine(site, brain).Run(new("me diz qual cliente deve mais"), followUps: followUps);
        Assert.Equal(["Ana"], site.Path);
        Assert.Equal(["só a Ana já basta"], brain.Requests[1].Later);
    }

    private static readonly Dictionary<string, ScreenElement[]> Cards = new()
    {
        ["Lista"] = [Button(1, "Ana"), Button(2, "Bruno"), Button(3, "Rui"), Button(4, "Zuleica")],
        ["Ana"] = [Text(1, "Deve 320"), new(2, "field", "Recado"), Button(3, "Salvar"), Button(4, "Voltar"), Button(5, "Cobrança")],
        ["Bruno"] = [Text(1, "Deve 1180"), new(2, "field", "Recado"), Button(3, "Salvar"), Button(4, "Voltar")],
        ["Rui"] = [Text(1, "Deve 75"), Button(4, "Voltar")],
        ["Cobrança"] = [new(1, "field", "Texto"), Button(2, "Salvar rascunho"), Button(3, "Voltar para a ficha")],
        ["Voltar para a ficha"] = [Button(1, "Salvar"), Button(2, "Voltar"), Text(3, "Comprou ontem")],
        ["Salvar"] = [Text(1, "Cliente salvo"), Button(3, "Salvar"), Button(4, "Voltar")],
        ["Salvar rascunho"] = [Text(1, "Rascunho salvo"), Button(2, "Salvar rascunho"), Button(3, "Voltar para a ficha")],
        ["Zuleica"] = [new(1, "field", "Recado"), Button(2, "Gravar"), Button(3, "Voltar aos clientes")],
        ["Gravar"] = [Text(1, "Gravado agora"), Button(2, "Gravar"), Button(3, "Voltar aos clientes")],
        ["Voltar aos clientes"] = [Button(1, "Ana"), Button(2, "Voltar")],
    };

    private static PlanLine Fill(string name, string text) => Do(new Step.FillField(name, text, true));

    [Fact] public async Task AForgottenWayBackAfterSavingIsTaken()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [Fill("Recado", "Ligar"), Click("Salvar"), Click("Bruno"), Look], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("anota ligar no recado da Ana e depois me mostra o Bruno"));
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar", "Bruno"], site.Path);
        Assert.Equal(["clicar em “Salvar”", "clicar em “Voltar”", "clicar em “Bruno”"], brain.Requests[^1].History.TakeLast(3));
        Assert.All(brain.Requests, request => Assert.DoesNotContain(request.History, line => line.StartsWith("falhou", StringComparison.Ordinal)));
    }

    [Fact] public async Task TheWayBackIsTakenAfterEachSave()
    {
        PlanLine[] write = [Fill("Recado", "Ligar"), Click("Salvar")];
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [.. write, Click("Bruno"), .. write, Click("Rui"), Look], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("anota ligar no recado da Ana e no do Bruno e depois me mostra o Rui"));
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar", "Bruno", "Recado", "Salvar", "Voltar", "Rui"], site.Path);
        Assert.All(brain.Requests, request => Assert.DoesNotContain(request.History, line => line.StartsWith("falhou", StringComparison.Ordinal)));
    }

    [Fact] public async Task TheWayBackMayTakeTwoSteps()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [Click("Cobrança"), Look], [Fill("Texto", "Oi"), Click("Salvar rascunho"), Click("Bruno"), Look], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("escreve a cobrança da Ana e depois me mostra o Bruno"));
        Assert.Equal(["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha", "Voltar", "Bruno"], site.Path);
        Assert.Contains("text \"Comprou ontem\"", brain.Requests[^1].Earlier);
    }

    private static readonly PlanLine[] WriteAndShowBruno = [Fill("Recado", "Ligar"), Click("Salvar"), Click("Bruno"), Look];

    private static async Task<(string[] Path, BrainRequest Last)> ShowBruno(Site site, string said = "anota ligar no recado da Ana e depois me mostra o Bruno")
    {
        var brain = Brain([Click(101), Look], WriteAndShowBruno, [Done("Pronto.")]);
        await NewEngine(site, brain).Run(new(said));
        return ([.. site.Path], brain.Requests[^1]);
    }

    [Fact] public async Task TheWayBackHasAnEnd()
    {
        Dictionary<string, ScreenElement[]> deep = new(Cards) { ["Salvar"] = [Text(1, "Cliente salvo"), Button(2, "Salvar"), Button(3, "Voltar 3")] };
        for (var level = 3; level > 0; level--) deep[$"Voltar {level}"] = [Button(1, "Salvar"), Button(2, level == 1 ? "Voltar" : $"Voltar {level - 1}")];
        Assert.Equal(["Ana", "Recado", "Salvar", "Voltar 3", "Voltar 2", "Voltar 1"], (await ShowBruno(new(deep))).Path);
    }

    [Fact] public async Task WhatWasSeenInAnotherAppIsNotBehindThisPage() =>
        Assert.Equal(["Ana", "Recado", "Salvar"], (await ShowBruno(new(Cards, apps: new() { ["Lista"] = "correio" }))).Path);

    [Fact] public async Task TheWayBackIsAButtonOfThePage()
    {
        Dictionary<string, ScreenElement[]> pages = new(Cards) { ["Salvar"] = [Text(1, "Cliente salvo"), Button(3, "Salvar")] };
        var (path, last) = await ShowBruno(new(pages, apps: pages.Keys.ToDictionary(name => name, _ => "chrome")));
        Assert.Equal(["Ana", "Recado", "Salvar"], path);
        Assert.Equal(["clicar em “Salvar”", "falhou: clicar em “Bruno”."], last.History.TakeLast(2));
    }

    [Fact] public async Task TheWayBackMayBeForbidden()
    {
        Site site = new(Cards);
        var (path, last) = await ShowBruno(site, "anota ligar no recado da Ana, não clica em Voltar, e me mostra o Bruno");
        Assert.Equal(["Ana", "Recado", "Salvar"], path);
        Assert.StartsWith("falhou: clicar em “Bruno”", last.History[^1]);
        Assert.InRange(site.Reads, 1, 26);
    }

    public static readonly TheoryData<PlanLine[], string, string[]> WaysBackToTheList = new()
    {
        { [], "Bruno", ["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha", "Voltar", "Bruno"] },
        { [], "Zeca", ["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"] },
        { [Fill("Recado", "Ligar")], "Bruno", ["Ana", "Recado", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"] },
    };

    [Theory, MemberData(nameof(WaysBackToTheList))]
    public async Task TheWayBackTheModelStartedGoesOnToTheList(PlanLine[] before, string next, string[] path)
    {
        var site = new Site(Cards);
        var brain = Brain([Click(101), Look], [.. before, Click("Cobrança"), Fill("Texto", "Oi"), Click("Salvar rascunho"), Click("Voltar para a ficha"), Click(next), Look], [Done("Pronto.")], [Done("Pronto.")]);
        await NewEngine(site, brain).Run(new("escreve a cobrança da Ana e depois me mostra o próximo"));
        Assert.Equal(path, site.Path);
        Assert.Equal(path[^1] != next, brain.Requests[2].History.Any(line => line.StartsWith("falhou", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("Cobrança", new[] { "Ana", "Cobrança" })]
    [InlineData("Voltar mais", new[] { "Ana", "Voltar mais" })]
    public async Task APageIsOnlyLeftAfterAWayBackThatWorked(string step, string[] path)
    {
        var site = new Site(new(Cards) { ["Ana"] = [Text(1, "Deve 320"), Button(3, "Salvar"), Button(5, "Cobrança"), Button(6, "Voltar mais")] });
        var brain = Brain([Click(101), Look], [Click(step), Click("Bruno"), Look], [Done("Pronto.")], [Done("Pronto.")]);
        await NewEngine(site, brain).Run(new("vê a Ana e depois me mostra o Bruno"));
        Assert.Equal(path, site.Path);
    }

    [Fact] public async Task TheWayBackEndsWithTheNextStep()
    {
        var site = new Site(Cards);
        var brain = Brain([Click(101), Look], [Click("Voltar"), Click("Ana"), Click("Bruno"), Look], [Done("Pronto.")], [Done("Pronto.")]);
        await NewEngine(site, brain).Run(new("vê a Ana de novo e depois me mostra o Bruno"));
        Assert.Equal(["Ana", "Voltar", "Ana"], site.Path);
    }

    [Fact] public async Task WhatIsAlreadyOnThePageNeedsNoWayBack()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [Fill("Recado", "Ligar"), Click("Salvar"), Click("Salvar"), Look], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("anota ligar no recado da Ana e salva duas vezes"));
        Assert.Equal(["Ana", "Recado", "Salvar", "Salvar"], site.Path);
    }

    [Fact] public async Task WhatYouSayStopsTheWayBack()
    {
        FollowUps followUps = new();
        Site site = null!;
        site = new(Cards)
        {
            WhenClicked = () =>
            {
                if (site.Path[^1] == "Voltar para a ficha") followUps.Add(new("fica aí"));
            },
        };
        var brain = Brain([Click(101), Look], [Click("Cobrança"), Look], [Fill("Texto", "Oi"), Click("Salvar rascunho"), Click("Bruno"), Look], [Done("Certo.")]);
        await NewEngine(site, brain).Run(new("escreve a cobrança da Ana e depois me mostra o Bruno"), followUps: followUps);
        Assert.Equal(["Ana", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"], site.Path);
        Assert.Equal(["fica aí"], brain.Requests[^1].Later);
    }

    [Fact] public async Task ABlockedAppOnTheWayBackEndsTheRequest()
    {
        Site site = new(Cards, apps: new() { ["Voltar para a ficha"] = "keepass" });
        var brain = Brain([Click(101), Look], [Click("Cobrança"), Look], [Fill("Texto", "Oi"), Click("Salvar rascunho"), Click("Bruno"), Look], [Done("Pronto.")]);
        Assert.Equal(new Outcome.Blocked(), await NewEngine(site, brain).Run(new("escreve a cobrança da Ana e depois me mostra o Bruno")));
        Assert.Equal("Voltar para a ficha", site.Path[^1]);
        Assert.Equal(3, brain.Requests.Length);
    }

    [Fact] public async Task APageLeftWithAChangeIsNotLeftAgain()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [Fill("Recado", "Ligar"), Click("Cobrança"), Look],
            [Fill("Texto", "Oi"), Click("Salvar rascunho"), Click("Bruno"), Look], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("anota ligar no recado da Ana, escreve a cobrança dela e depois me mostra o Bruno"));
        Assert.Equal(["Ana", "Recado", "Cobrança", "Texto", "Salvar rascunho", "Voltar para a ficha"], site.Path);
        Assert.True(brain.Requests[^1].HasPageToFinish);
    }

    [Fact] public async Task ATourThatStoppedOnTheListLeftNoPageOpen()
    {
        var (site, brain) = (new Site(Cards), Brain([Tour("Ana", "Zeca")], [Done("Pronto.")], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("vê quem deve mais"));
        Assert.Equal(["Ana", "Voltar"], site.Path);
        Assert.StartsWith("percorri e só li, sem mudar nada: “Ana”. “Zeca” não abriu", brain.Requests[1].History[0]);
    }

    [Fact] public async Task ATourOnlyGoesBackFromAPageItOpened()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [Tour("Bruno", "Rui")], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("vê quem deve mais"));
        Assert.Equal(["Ana"], site.Path);
        Assert.StartsWith("falhou: percorrer a lista. “Bruno” não abriu", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task ATourOfNamesNeverSeenGoesNowhere()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [Click("Cobrança"), Tour("Zeca")], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("vê quanto o Zeca deve"));
        Assert.Equal(["Ana", "Cobrança"], site.Path);
    }

    [Fact] public async Task ATourDoesNotLeaveAChangeBehind()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Fill("Recado", "Ligar"), Tour("Bruno", "Rui")], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("anota ligar no recado da Ana e vê quem deve mais"));
        Assert.Equal(["Ana", "Recado"], site.Path);
    }

    [Fact] public async Task GoingBackStopsAtTheListEvenWithoutTheItem()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(104), Look], [Fill("Recado", "Ligar"), Click("Gravar"), Click("Bruno"), Look], [Done("Pronto.")]));
        await NewEngine(site, brain, patience: 1000).Run(new("anota ligar no recado da Zuleica e depois me mostra o Bruno"));
        Assert.Equal(["Zuleica", "Recado", "Gravar", "Voltar aos clientes"], site.Path);
        Assert.True(site.Reads < 80, $"{site.Reads}");
        Assert.StartsWith("falhou: clicar em “Bruno”", brain.Requests[^1].History[^1]);
    }

    public static readonly TheoryData<PlanLine[]> Hopeless = new(new[] { Fill("Recado", "Ligar"), Click("Bruno") }, new[] { Click("Salvar"), Click("Zeca") });

    [Theory, MemberData(nameof(Hopeless))]
    public async Task NothingIsLeftBehindNorLookedForInVain(PlanLine[] lines)
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Look], [.. lines, Look], [Done("Pronto.")]));
        await NewEngine(site, brain).Run(new("arruma o recado da Ana e depois me mostra outro"));
        Assert.DoesNotContain("Voltar", site.Path);
        Assert.StartsWith("falhou", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task ATourMayStartInsideOneOfTheItems()
    {
        var (site, brain) = (new Site(Cards), Brain([Click(101), Tour("Bruno", "Rui")], [Done("O Bruno deve mais.")]));
        await NewEngine(site, brain).Run(new("vê quem deve mais"));
        Assert.Equal(["Ana", "Voltar", "Bruno", "Voltar", "Rui"], site.Path);
        Assert.Contains(brain.Requests[^1].Earlier, line => line.Contains("Deve 320"));
        Assert.Contains(brain.Requests[^1].Earlier, line => line.Contains("Deve 1180"));
        Assert.Equal("percorri e só li, sem mudar nada: “Bruno”, “Rui”. A tela de “Rui” ficou aberta", brain.Requests[^1].History[^1]);
    }

    [Fact] public async Task ACheckboxSeenOnTheTourCanBeClickedLater()
    {
        static ScreenElement[] Page(string debt) => [new(1, "checkbox", "Urgente", "unchecked"), Text(2, debt), Button(4, "Voltar")];
        var site = new Site(new() { ["Lista"] = [Button(1, "Ana"), Button(2, "Bruno")], ["Ana"] = Page("Deve 320"), ["Bruno"] = Page("Deve 1180") });
        var brain = Brain([Tour("Ana", "Bruno")], [Click("Voltar"), Click("Ana"), Click("Urgente"), Done("Marquei.")], [Done("Marquei.")]);
        Assert.Equal(new Outcome.Done("Marquei."), await NewEngine(site, brain).Run(new("marca a Ana como urgente se ela deve menos que o Bruno")));
        Assert.Equal(["Ana", "Voltar", "Bruno", "Voltar", "Ana", "Urgente"], site.Path);
    }

    [Fact] public void WhatEveryPageRepeatsDoesNotCrowdOutTheRest()
    {
        var menu = Enumerable.Range(1, 150).Select(number => Text(number, $"Um item comprido do rodapé que aparece em todas as páginas, número {number}")).ToArray();
        var pages = Enumerable.Range(1, 8).Select(page => new Snapshot("a", "Loja", $"Página {page}", [.. menu, Text(200, $"Deve {page}00")])).ToArray();
        var memory = new Snapshot("a", "Loja").Memory(pages);
        for (var page = 1; page <= 8; page++) Assert.Contains($"text \"Deve {page}00\"", memory);
        Assert.Single(memory, line => line.EndsWith("número 7\""));
        Assert.True(memory.Sum(line => line.Length) <= Snapshot.LongestMemory);
    }

    [Fact] public async Task StopsWhenNothingWorks()
    {
        var brain = Brain([.. Enumerable.Range(90, 20).Select(number => new[] { Click(number) })]);
        Assert.Equal(new Outcome.Failed($"Tentei {Engine.MaxFailures} vezes e não consegui terminar."),
            await NewEngine(new FakeHands([Shop]), brain, patience: 0).Run(new("faz algo impossível")));
        Assert.Equal(Engine.MaxFailures, brain.Requests.Length);
    }
}
