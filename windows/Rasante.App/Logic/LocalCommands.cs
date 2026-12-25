using System.Globalization;
using Rasante.Core;

namespace Rasante.App;

public sealed class LocalCommands(Preferences preferences)
{
    private const int MostRecent = 12, LongestName = 80;
    private static readonly SafetyPolicy Policy = new();

    public IReadOnlyList<string> Recent { get; private set; } = [];
    public IReadOnlyList<Routine> Routines => preferences.Routines;
    public IReadOnlyList<LabelCorrection> Corrections => preferences.Corrections;

    public void Remember(string step) => Recent = [.. Recent.Append(step).TakeLast(MostRecent)];

    public bool Add(Routine routine, ReflexParser parser)
    {
        if (!routine.IsValid(parser) || Routines.Any(saved => saved.Key == routine.Key)) return false;
        preferences.Routines = [.. Routines, routine];
        return true;
    }

    public bool Add(LabelCorrection correction)
    {
        var (app, spoken, label) = correction;
        if (app == "" || Policy.Blocks(app) || !IsName(spoken) || !IsName(label)) return false;
        if (Policy.VerdictFor(new Step.Click(label), app) != Verdict.Allow) return false;
        if (Corrections.Any(saved => saved.AppId == app && saved.Spoken.Equals(spoken, StringComparison.OrdinalIgnoreCase))) return false;
        preferences.Corrections = [.. Corrections, correction];
        return true;
    }

    public void Remove(Routine routine) => preferences.Routines = [.. Routines.Where(saved => saved != routine)];

    public void Remove(LabelCorrection correction) => preferences.Corrections = [.. Corrections.Where(saved => saved != correction)];

    private static bool IsName(string text) => !string.IsNullOrWhiteSpace(text) && new StringInfo(text).LengthInTextElements <= LongestName;
}
