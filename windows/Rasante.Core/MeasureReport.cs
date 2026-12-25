namespace Rasante.Core;

public enum Quantile { Median, P90, P95, P99 }

public static class Quantiles
{
    public static double? Of(this Quantile quantile, IReadOnlyList<double> values)
    {
        var (share, fewestSamples) = quantile switch
        {
            Quantile.Median => (0.5, 1),
            Quantile.P90 => (0.9, 10),
            Quantile.P95 => (0.95, 20),
            _ => (0.99, 100),
        };
        if (values.Count < fewestSamples) return null;
        double[] sorted = [.. values.Order()];
        if (quantile == Quantile.Median && sorted.Length % 2 == 0) return (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2;
        return sorted[Math.Max(0, (int)Math.Ceiling(sorted.Length * share) - 1)];
    }
}

public sealed class MeasureReport(IReadOnlyList<Measure> measures)
{
    public string Markdown => measures.Count == 0 ? "Nenhuma medida ainda." : string.Join("\n\n", measures
        .GroupBy(measure => (measure.Build, measure.Platform, measure.Mode)).OrderByDescending(group => group.Max(measure => measure.Date))
        .Select(group => string.Join('\n', (string[])
        [
            $"## Versão de {group.Key.Build} · {group.Key.Platform} · {(group.Key.Mode == MeasureMode.Voice ? "por voz" : "por texto")}", "",
            .. Table([.. group]), "", .. Stages([.. group]), .. Answers([.. group]), "", .. Resources([.. group]),
        ]))) + "\n\n“poucas” quer dizer que faltam amostras: P90 pede 10, P95 pede 20 e P99 pede 100.";

    private static IEnumerable<string> Table(Measure[] measures)
    {
        yield return "| Tipo | Pedidos | Feitos | Na 1ª tentativa | Depois de tropeçar | 1º passo da IA | 1ª ação | Entre ações | Total: mediana | P90 | P95 | P99 | Chamadas | Imagens | US$ por feito |";
        yield return "|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|";
        foreach (var kind in Enum.GetValues<MeasureKind>())
        {
            Measure[] mine = [.. measures.Where(measure => measure.Kind == kind && measure.Outcome != "ignored")];
            if (mine.Length == 0) continue;
            Measure[] done = [.. mine.Where(measure => measure.IsDone)];
            double[] totals = [.. done.Select(measure => measure.Total)];
            string[] cells =
            [
                NameOf(kind), $"{mine.Length}", $"{done.Length}", $"{done.Count(measure => !measure.IsRecovered)}", $"{done.Count(measure => measure.IsRecovered)}",
                Time(Quantile.Median, mine.Select(measure => measure.FirstStep)), Time(Quantile.Median, done.Select(measure => measure.FirstAction)),
                Time(Quantile.Median, [.. done.SelectMany(measure => measure.Gaps)]),
                Time(Quantile.Median, totals), Time(Quantile.P90, totals), Time(Quantile.P95, totals), Time(Quantile.P99, totals),
                $"{mine.Sum(measure => measure.Rounds)}", $"{mine.Sum(measure => measure.Images)}",
                done.Length == 0 ? "—" : $"{mine.Sum(measure => measure.Cost) / done.Length:N5}",
            ];
            yield return $"| {string.Join(" | ", cells)} |";
        }
    }

    private static IEnumerable<string> Stages(Measure[] measures)
    {
        yield return "| Etapa | Vezes | Média (ms) | Soma por pedido, mediana (ms) |";
        yield return "|---|---|---|---|";
        foreach (var stage in Enum.GetValues<MeasureStage>())
        {
            Spent[] spent = [.. measures.Select(measure => measure.SpentOn(stage)).OfType<Spent>()];
            var times = spent.Sum(one => one.Times);
            if (times > 0) yield return $"| {NameOf(stage)} | {times} | {Number(spent.Sum(one => one.Total) / times)} | {Time(Quantile.Median, [.. spent.Select(one => one.Total)])} |";
        }
    }

    private static string[] Answers(Measure[] measures)
    {
        var starts = measures.SelectMany(measure => measure.Calls).GroupBy(call => (Model: call.Model.Replace("claude-", ""), IsWarm: call.Usage.CacheRead > 0))
            .OrderBy(start => start.Key.Model, StringComparer.Ordinal).ThenBy(start => start.Key.IsWarm).ToArray();
        return starts.Length == 0 ? [] :
        [
            "", "| Modelo | Partida | Respostas | Até começar: mediana (ms) | P90 | P95 |", "|---|---|---|---|---|---|",
            .. starts.Select(start =>
            {
                double[] times = [.. start.Select(call => call.FirstToken).OfType<double>()];
                return $"| {start.Key.Model} | {(start.Key.IsWarm ? "quente" : "fria")} | {start.Count()} | {Time(Quantile.Median, times)} | {Time(Quantile.P90, times)} | {Time(Quantile.P95, times)} |";
            }),
            "", "Na partida quente, as instruções já estavam guardadas do lado da IA; na fria, foram inteiras.",
        ];
    }

    private static string[] Resources(Measure[] measures) =>
    [
        $"Processador por pedido: {Time(Quantile.Median, [.. measures.Select(measure => measure.Cpu)])} ms. Memória: {Time(Quantile.Median, [.. measures.Select(measure => measure.Memory)])} MB. Energia por pedido: {Time(Quantile.Median, measures.Select(measure => measure.Energy))} mJ.",
        $"Tokens: {measures.Sum(measure => measure.Tokens.Input)} de entrada e {measures.Sum(measure => measure.Tokens.Output)} de saída, em {measures.Sum(measure => measure.Calls.Count)} respostas.",
    ];

    private static string NameOf(MeasureKind kind) => kind switch
    {
        MeasureKind.Local => "local",
        MeasureKind.Model => "com IA",
        MeasureKind.Visual => "visual",
        _ => "complexa",
    };

    private static string NameOf(MeasureStage stage) => stage switch
    {
        MeasureStage.Screen => "ler a tela",
        MeasureStage.Photo => "fotografar",
        MeasureStage.Plan => "esperar a IA começar",
        MeasureStage.Aim => "mirar",
        MeasureStage.Act => "agir",
        MeasureStage.Confirm => "conferir o resultado",
        _ => "esperar a tela assentar",
    };

    private static string Time(Quantile quantile, IEnumerable<double?> values) => Time(quantile, [.. values.OfType<double>()]);

    private static string Time(Quantile quantile, double[] values) => values.Length == 0 ? "—" : quantile.Of(values) is { } time ? Number(time) : "poucas";

    private static string Number(double value) => $"{value:N0}";
}
