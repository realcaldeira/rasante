namespace Rasante.Core;

public sealed record LabelCorrection(string AppId, string Spoken, string Label);

public sealed partial class ReflexParser
{
    private const int ShortestSound = 6, LongestSound = 36;
    private static readonly HashSet<string> NamedControls = ["button", "radio", "link", "item", "menu", "toggle", "checkbox"];
    private static readonly HashSet<string> CircleSounds = ["circo", "ciclo", "circulo"];
    private static readonly HashSet<string> SpokenColors = ["azul", "verde", "vermelho", "amarelo", "roxo", "preto", "branco", "laranja"];

    internal string? RecoveredLabel(Heard heard, IEnumerable<string> labels)
    {
        var readings = heard.Readings;
        if (IsEnglish || readings.Count != 2 || readings.Any(reading => reading.HasNo)) return null;
        if (readings.FirstOrDefault(reading => reading.Length == 1) is not { } brief || readings.FirstOrDefault(reading => reading.Length >= 3) is not { } full) return null;
        var name = Words(brief.Text);
        if (Words(full.Text) is not ["e", "em", var said, ..] || said != name[0]) return null;
        return labels.Where(label => Words(label).SequenceEqual(name)).ToArray() is [var only] ? only : null;
    }

    internal string? CorrectedLabel(Heard heard, Snapshot screen, IReadOnlyList<LabelCorrection> corrections)
    {
        var readings = heard.Readings;
        if (readings.Count == 0 || heard.Pending is not null || readings.Any(reading => reading.HasNo)) return null;
        string[] labels = [.. screen.Elements.Where(element => element.IsEnabled && !element.IsSecure && NamedControls.Contains(element.Role)).Select(element => element.Label)];
        bool IsPlain(string label) => new SafetyPolicy().VerdictFor(new Step.Click(label), screen.AppId) == Verdict.Allow;
        if (RecoveredLabel(heard, labels) is { } recovered && IsPlain(recovered)) return recovered;
        string?[] found = [.. readings.Select(reading => Parse(reading.Text) is Step.Click(var name) && !IsAmong(labels, name) ? Closest(name) : null)];
        return found.Distinct().ToArray() is [{ } only] ? only : null;

        string? Closest(string name)
        {
            LabelCorrection[] saved = [.. corrections.Where(correction => correction.AppId == screen.AppId && Words(correction.Spoken).SequenceEqual(Words(name)))];
            var options = saved switch
            {
                [var known] => labels.Where(label => Words(label).SequenceEqual(Words(known.Label))),
                [] => labels.Where(label => SoundsLike(label, name)),
                _ => [],
            };
            return options.ToArray() is [var option] && IsPlain(option) ? option : null;
        }
    }

    private static bool SoundsLike(string label, string name)
    {
        string sound = Letters(name), other = Letters(label);
        return sound.Length is >= ShortestSound and <= LongestSound && Math.Abs(other.Length - sound.Length) <= 1
            && Words(label).Length == Words(name).Length && EditDistance(sound, other) == 1;
    }

    internal Heard VisualReading(Heard heard, IReadOnlyList<string> labels)
    {
        if (IsEnglish || heard.Pending is not null || heard.Readings.Any(reading => reading.HasNo)) return heard;
        string?[] colors = [.. heard.Readings.Select(reading => Parse(reading.Text) is Step.Click(var name) && !IsAmong(labels, name)
            && Words(name) is [var shape, var color] && CircleSounds.Contains(shape) && SpokenColors.Contains(color) ? color : null)];
        return colors.Distinct().ToArray() is [{ } only] ? new($"Clica no círculo {only}") : heard;
    }

    internal bool IsUnseenClick(Reading reading, IReadOnlyList<string> labels) => Parse(reading.Text) is Step.Click(var name) && !IsAmong(labels, name);

    private static bool IsAmong(IEnumerable<string> labels, string name) => labels.Any(label => Words(label).SequenceEqual(Words(name)));
}

public sealed partial class Engine
{
    internal async Task<Outcome?> CorrectedClick(Heard heard, EarlyRequest? early, IReadOnlyList<LabelCorrection> corrections, CancellationToken cancel)
    {
        if ((await ScreenOf(early) ?? await TryRead(cancel)) is not { } screen || parser.CorrectedLabel(heard, screen, corrections) is not { } name) return null;
        if (!await companion.Confirm(Tr($"Você quis dizer clicar em “{Core.Snapshot.ShortName(name)}” no {screen.AppName}?", $"Did you mean click “{Core.Snapshot.ShortName(name)}” in {screen.AppName}?"), cancel)) return cancel.IsCancellationRequested ? new Outcome.Cancelled() : new Outcome.Declined();
        if (cancel.IsCancellationRequested || await TryRead(cancel) is not { } now || (now.AppId, now.WindowTitle) != (screen.AppId, screen.WindowTitle)
            || parser.CorrectedLabel(heard, now, corrections) != name || TargetMatcher.MatchTarget(name, now.Elements) is not TargetMatch.Found(var item)) return new Outcome.Cancelled();
        try
        {
            return await Attempt(new Step.ClickRef(item.Ref), now, new(now.AppId, now.AppName), cancel) switch
            {
                Attempted.Performed => new Outcome.Done(""),
                Attempted.Different => new Outcome.Done(Tr("Cliquei, mas não vi nada mudar na tela.", "I clicked, but I didn't see anything change on the screen.")),
                Attempted.Ended(var outcome) => outcome,
                _ => new Outcome.Failed(Tr("O alvo mudou. Confira a tela.", "The target changed. Check the screen.")),
            };
        }
        catch { return cancel.IsCancellationRequested ? new Outcome.Cancelled() : new Outcome.Failed(Tr("Confira o resultado antes de repetir.", "Check the result before trying again.")); }
    }

    private static async Task<Snapshot?> ScreenOf(EarlyRequest? early)
    {
        try { return early is null ? null : (await early.Plan)?.Snapshot; }
        catch { return null; }
    }

    private async Task<Snapshot?> TryRead(CancellationToken cancel)
    {
        try { return await hands.Snapshot(cancel); }
        catch { return null; }
    }
}
