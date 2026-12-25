namespace Rasante.Core.Tests;

public class TraceTests
{
    private static readonly Snapshot Store = new("loja", "Loja", elements: [new(1, "button", "Salvar"), new(2, "button", "Filtrar")]);

    private static Engine NewEngine(IHands hands, IBrain brain) => new(new([]), hands, brain, new PausableAnswers(), Milliseconds(5));

    private static async Task<Measure> Measured(IHands hands, IBrain brain, Heard said)
    {
        var trace = new Trace(MeasureMode.Text);
        var outcome = await Trace.With(trace, () =>
        {
            trace.Begin();
            return NewEngine(hands, brain).Run(said);
        });
        return trace.Finish(outcome);
    }

    [Fact] public void QuantilesNeedEnoughSamples()
    {
        double[] values = [.. Enumerable.Range(1, 100).Select(number => (double)number)];
        Assert.Equal(50.5, Quantile.Median.Of(values));
        Assert.Equal(90, Quantile.P90.Of(values));
        Assert.Equal(95, Quantile.P95.Of(values));
        Assert.Equal(99, Quantile.P99.Of(values));
        Assert.Null(Quantile.P99.Of(values[..99]));
        Assert.Null(Quantile.P95.Of(values[..19]));
        Assert.Null(Quantile.P90.Of(values[..9]));
        Assert.Equal(3, Quantile.Median.Of([3]));
        Assert.Null(Quantile.Median.Of([]));
    }

    [Fact] public void TheBillFollowsTheModelAndTheCache()
    {
        var usage = new TokenUsage(1_000_000, 1_000_000, 1_000_000, 1_000_000);
        Assert.Equal(14.6, Assert.NotNull(ModelCall.CostOf(usage, "claude-sonnet-5-6")), 0.0001);
        Assert.Equal(ModelCall.CostOf(usage, "claude-sonnet-5-6"), ModelCall.CostOf(usage, "claude-sonnet-5-5"));
        Assert.Null(ModelCall.CostOf(usage, "outro"));
    }

    [Fact] public async Task ADirectCommandIsLocal()
    {
        var measure = await Measured(new FakeHands([Store]), new FakeBrain([[Done()]]), new("clica em Filtrar"));
        Assert.Equal(MeasureKind.Local, measure.Kind);
        Assert.Empty(measure.Calls);
        Assert.Equal(1, measure.Actions);
        Assert.Equal("done", measure.Outcome);
        Assert.Equal(1, measure.ScreenReads);
        Assert.True(Assert.NotNull(measure.FirstAction) <= measure.Total);
    }

    [Theory]
    [InlineData("Filtrar")]
    [InlineData("Primeiro pedido")]
    public async Task TheAnswerToASaveIsWaitedForOnce(string next)
    {
        Snapshot store = new("loja", "Loja", elements: [new(1, "button", "Salvar"), new(2, "button", next)]);
        var measure = await Measured(new FakeHands([store]), new FakeBrain([[Done()]]), new($"clica em Salvar e clica em {next}"));
        Assert.Equal(2, measure.Actions);
        Assert.Empty(measure.Calls);
        Assert.Equal(1, measure.Stages["settle"].Times);
    }

    [Fact] public async Task ThePlanBeginsWithItsFirstCommand()
    {
        FakeBrain brain = new([[new PlanLine.Sight("A barra mais baixa é março."), Done("Março.")]], stop => Task.Delay(120, stop));
        var measure = await Measured(new FakeHands([Store]), brain, new("qual foi o pior mês do gráfico"));
        Assert.True(measure.Stages["plan"].Total >= 100);
    }

    [Fact] public async Task ATaskWithTheModelCountsCallsActionsAndGaps()
    {
        var brain = new FakeBrain([[Shop.Click(1), Do(ScrollDown), Look], [Shop.Click(2), Look], [Done("Pronto.")]]);
        var measure = await Measured(new FakeHands([Store]), brain, new("arruma a lista de ontem para mim"));
        Assert.Equal(MeasureKind.Complex, measure.Kind);
        Assert.Equal(3, measure.Rounds);
        Assert.Equal(3, measure.Actions);
        Assert.Equal(2, measure.Gaps.Count);
        Assert.Equal(0, measure.Failures);
        Assert.True(Assert.NotNull(measure.FirstStep) <= Assert.NotNull(measure.FirstAction));
    }

    [Fact] public async Task AStumbleIsCounted()
    {
        var brain = new FakeBrain([[Shop.Click(1)], [Shop.Click(1), Done("ok")]]);
        var measure = await Measured(new FakeHands([Store], new StaleElement()), brain, new("arruma a lista de ontem para mim"));
        Assert.Equal(1, measure.Failures);
        Assert.Equal(1, measure.Actions);
        Assert.True(measure.IsRecovered);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheMarkOfAQuestionIsNotAnAction(bool isThere)
    {
        Snapshot orders = new("loja", "Loja", elements: [new(1, "button", "Excluir"), new(2, "button", "Excluir")]);
        FakeHands hands = new([orders], isThere ? [] : [new ElementGoneException()]);
        var measure = await Measured(hands, new FakeBrain([[Shop.Click(2), Done("Pronto.")], [Done("Pronto.")]]), new("tira esse pedido daqui"));
        Assert.Equal([.. isThere ? [new HandAction.Flag(2), new HandAction.Unflag()] : Array.Empty<HandAction>(), new HandAction.Press(2)], hands.Performed);
        Assert.Equal(1, measure.Actions);
        Assert.Equal(0, measure.Failures);
    }

    [Fact] public async Task WhatIsDoneWithThePhraseStillGoingIsCountedOnce()
    {
        var trace = new Trace(MeasureMode.Voice);
        trace.Begin();
        var engine = NewEngine(new FakeHands([Store], new StaleElement()), new FakeBrain([[Done()]]));
        var start = Trace.With(trace, () => engine.HeadStartOn(new("clica em Salvar e clica em Filtrar e")));
        await Assert.IsType<Engine.HeadStart>(start).Finished();
        var measure = trace.Finish(new Outcome.Done(""));
        Assert.Equal(1, measure.Failures);
        Assert.Equal(1, measure.ScreenReads);
    }

    [Fact] public async Task NothingThatWasSaidOrSeenIsWritten()
    {
        var brain = new FakeBrain([[Shop.Click(1), Done("Segredo da resposta")]]);
        var line = (await Measured(new FakeHands([Store]), brain, new("arruma o segredo de ontem"))).Line;
        foreach (var secret in new[] { "segredo", "Segredo", "Salvar", "loja" }) Assert.DoesNotContain(secret, line);
        Assert.DoesNotContain('\n', line);
        Assert.True(Measure.Read(line).Id.Length > 6);
    }

    [Fact] public async Task ALineKeepsEveryNumber()
    {
        var measure = await Measured(new FakeHands([Store]), new FakeBrain([[Shop.Click(1), Look], [Done()]]), new("arruma a lista de ontem para mim"));
        var again = Measure.Read(measure.Line);
        Assert.Equal(measure.Line, again.Line);
        Assert.Equal((measure.Kind, measure.Total, measure.Date, measure.Rounds, measure.Cpu, measure.Memory), (again.Kind, again.Total, again.Date, again.Rounds, again.Cpu, again.Memory));
        Assert.Equal(measure.Stages["screen"], again.Stages["screen"]);
        Assert.Contains("\"mode\":\"text\"", measure.Line);
    }

    [Fact] public async Task EnergyIsLeftOutInsteadOfMadeUp()
    {
        var measure = await Measured(new FakeHands([Store]), new FakeBrain([[Done()]]), new("clica em Salvar"));
        Assert.Null(measure.Energy);
        Assert.DoesNotContain("energy", measure.Line);
        Assert.Contains("Energia por pedido: — mJ.", new MeasureReport([measure]).Markdown);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(",\"energy\":null", null)]
    [InlineData(",\"energy\":12.5", 12.5)]
    public void ALineFromTheMacIsReadWithOrWithoutEnergy(string written, double? energy)
    {
        var line = "{\"actions\":1,\"build\":\"2026-12-23T22:00:00Z\",\"calls\":[{\"firstToken\":350.5,\"model\":\"claude-haiku-5-5\",\"total\":900,\"usage\":{\"cacheRead\":2600,\"cacheWrite\":0,\"input\":1200,\"output\":42}}],\"cpu\":12,\"date\":\"2026-12-23T22:01:00Z\",\"failures\":0,\"gaps\":[],\"id\":\"A1\",\"images\":0,\"memory\":80,\"mode\":\"voice\",\"outcome\":\"done\",\"platform\":\"macOS 26.0\",\"rounds\":1,\"stages\":{\"screen\":{\"times\":2,\"total\":31}},\"total\":1400,\"unseen\":0" + written + "}";
        var measure = Measure.Read(line);
        Assert.Equal(energy, measure.Energy);
        Assert.Equal((MeasureKind.Model, MeasureMode.Voice, 2, 42), (measure.Kind, measure.Mode, measure.ScreenReads, measure.Tokens.Output));
    }

    [Fact] public async Task TheReportSeparatesKindsAndSaysWhenThereIsTooLittle()
    {
        var report = new MeasureReport([await Measured(new FakeHands([Store]), new FakeBrain([[Done()]]), new("clica em Salvar"))]).Markdown;
        Assert.Contains("| local |", report);
        Assert.DoesNotContain("| complexa |", report);
        Assert.Contains("poucas", report);
    }

    [Fact] public void TheReportSeparatesColdAndWarmAnswers()
    {
        static Measure Answered(int cacheRead, double time)
        {
            Trace trace = new(MeasureMode.Text);
            trace.Begin();
            trace.Open(new("claude-haiku-5-5", time, Usage: new(900, 20, cacheRead)));
            return trace.Finish(new Outcome.Done(""));
        }
        var report = new MeasureReport([Answered(0, 900), Answered(2600, 500), Answered(2600, 700)]).Markdown;
        Assert.Contains("| haiku-5-5 | fria | 1 | 900 | poucas | poucas |\n| haiku-5-5 | quente | 2 | 600 | poucas | poucas |\n", report);
    }

    [Fact] public async Task AReportWithoutTheModelHasNoTableOfAnswers() =>
        Assert.DoesNotContain("Partida", new MeasureReport([await Measured(new FakeHands([Store]), new FakeBrain([[Done()]]), new("clica em Salvar"))]).Markdown);

    [Fact] public async Task TheModelCallIsMeasuredFromTheStream()
    {
        string[] events =
        [
            """data: {"type":"message_start","message":{"usage":{"input_tokens":1200,"cache_read_input_tokens":2600,"output_tokens":1}}}""",
            """data: {"type":"content_block_delta","delta":{"type":"text_delta","text":"{\"do\":\"done\",\"text\":\"\"}\n"}}""",
            """data: {"type":"message_delta","delta":{"stop_reason":"end_turn"},"usage":{"output_tokens":42}}""",
        ];
        var brain = new ClaudeBrain(() => Task.FromResult<Credential?>(new Credential.ApiKey("chave")), (_, _) => Task.FromResult((200, events.ToAsyncEnumerable())));
        var trace = new Trace(MeasureMode.Text);
        await foreach (var _ in Trace.With(trace, () => brain.Plan(new("oi", Store, [])))) { }
        var call = Assert.Single(trace.Finish(new Outcome.Done("")).Calls);
        Assert.Equal("claude-haiku-5-5", call.Model);
        Assert.Equal(new TokenUsage(1200, 42, 2600), call.Usage);
        Assert.NotNull(call.FirstToken);
    }

    [Fact] public async Task OneRequestDoesNotWriteOnTheMeasureOfAnother()
    {
        var outside = Trace.Current;
        var measures = await Task.WhenAll(Enumerable.Range(1, 4).Select(count =>
            Measured(new FakeHands([Store]), new FakeBrain([[.. Enumerable.Repeat(Do(ScrollDown), count), Done()]]), new("arruma a lista de ontem para mim"))));
        Assert.Equal([1, 2, 3, 4], measures.Select(measure => measure.Actions));
        Assert.Equal(outside, Trace.Current);
    }
}
