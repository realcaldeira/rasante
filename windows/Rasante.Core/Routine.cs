using System.Globalization;

namespace Rasante.Core;

public enum WindowPlacement { Left, Right, Full }

public sealed record Routine
{
    private const int LongestName = 48, LongestCommand = 100, MostCommands = 12;
    private static readonly Dictionary<string, WindowPlacement> Placements = new()
    {
        ["janela a esquerda"] = WindowPlacement.Left, ["janela a direita"] = WindowPlacement.Right, ["maximiza a janela"] = WindowPlacement.Full,
        ["window left"] = WindowPlacement.Left, ["window to the left"] = WindowPlacement.Left, ["window on the left"] = WindowPlacement.Left,
        ["window right"] = WindowPlacement.Right, ["window to the right"] = WindowPlacement.Right, ["window on the right"] = WindowPlacement.Right,
        ["maximize window"] = WindowPlacement.Full, ["maximize the window"] = WindowPlacement.Full,
    };

    public string Name { get; }
    public IReadOnlyList<string> Commands { get; }

    public Routine(string name, IEnumerable<string> commands)
    {
        Name = name.Trim();
        Commands = [.. commands.Select(command => command.Trim()).Where(command => command != "")];
    }

    public string Key => string.Join(' ', Words(Name));

    public bool Equals(Routine? other) => other is not null && Name == other.Name && Commands.SequenceEqual(other.Commands);

    public override int GetHashCode() => Commands.Aggregate(Name.GetHashCode(), HashCode.Combine);

    public bool IsValid(ReflexParser parser) =>
        Key != "" && FitsIn(LongestName, Name) && Commands.Count is > 0 and <= MostCommands && Commands.All(command => IsLocal(command, parser));

    private static bool IsLocal(string command, ReflexParser parser)
    {
        if (!FitsIn(LongestCommand, command) || new Reading(command).HasNo) return false;
        return PlacementOf(command) is not null
            || parser.Sequence(command).Count == 0 && parser.Parse(command) is Step.OpenApp or Step.Scroll or Step.Click or Step.Choose;
    }

    private static bool FitsIn(int most, string text) => new StringInfo(text).LengthInTextElements <= most && !HasLineBreak(text);

    internal static WindowPlacement? PlacementOf(string command) => Placements.TryGetValue(Fold(command), out var placement) ? placement : null;

    internal static string? Trigger(Heard heard)
    {
        string?[] names = [.. heard.Readings.Select(reading => NameIn(Words(reading.Text)))];
        if (names.All(name => name is null)) return null;
        return names.Distinct().ToArray() is [{ } name] ? name : "";
    }

    private static string? NameIn(string[] said) => (IsEnglish, said) switch
    {
        (false, ["rotina", .. var name]) => string.Join(' ', name),
        (false, ["executar", "rotina", .. var name]) => string.Join(' ', name),
        (true, ["routine", .. var name]) => string.Join(' ', name),
        (true, ["run", "routine", .. var name]) => string.Join(' ', name),
        (true, ["run", "the", "routine", .. var name]) => string.Join(' ', name),
        _ => null,
    };
}

public sealed partial class Engine
{
    internal async Task<Outcome> RunRoutine(Routine routine, CancellationToken cancel)
    {
        if (!routine.IsValid(parser)) return new Outcome.Failed(Tr("Revise os passos da rotina nos ajustes.", "Review the routine's steps in the settings."));
        var preview = string.Join(" → ", routine.Commands);
        if (!await companion.Confirm(Tr($"Executar “{routine.Name}”? {preview}", $"Run “{routine.Name}”? {preview}"), cancel)) return cancel.IsCancellationRequested ? new Outcome.Cancelled() : new Outcome.Declined();
        var app = await hands.FrontmostAppId();
        foreach (var (index, command) in routine.Commands.Index())
        {
            if (cancel.IsCancellationRequested || await hands.FrontmostAppId() != app) return new Outcome.Cancelled();
            Outcome failure = new Outcome.Failed(Tr($"Parei no passo {index + 1}. Confira a tela antes de repetir.", $"I stopped at step {index + 1}. Check the screen before trying again."));
            try
            {
                if (Routine.PlacementOf(command) is { } placement)
                {
                    if (policy.Blocks(app)) return new Outcome.Blocked();
                    await hands.PlaceWindow(placement, cancel);
                    continue;
                }
                if (parser.Parse(command) is not { } step) return failure;
                var screen = step.NeedsScreen ? await hands.Snapshot(cancel) : null;
                if (step is Step.Click(var label) && screen?.Elements.Count(element => element.IsEnabled && Words(element.Label).SequenceEqual(Words(label))) != 1) return failure;
                switch (await Attempt(step, screen, new(app, ""), cancel))
                {
                    case Attempted.Performed when step.OpensApp: app = await hands.FrontmostAppId(); break;
                    case Attempted.Performed: break;
                    case Attempted.Ended(var outcome): return outcome;
                    default: return failure;
                }
            }
            catch { return cancel.IsCancellationRequested ? new Outcome.Cancelled() : failure; }
        }
        return new Outcome.Done(Tr("Rotina concluída.", "Routine finished."));
    }
}
