namespace Rasante.Core;

public sealed class Route
{
    internal static readonly IReadOnlyList<string> Openings = [.. Enumerable.Range(0, 8).Select(count => new string('\n', count))];
    private const int Tries = 3;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
    private const double Slowdown = 1.25;

    private sealed record State(string Opening = "", TimeSpan? Time = null, TimeSpan? LookedAt = null)
    {
        public bool IsOld(TimeSpan now) => LookedAt is not { } last || now - last >= Lifetime;
    }

    private readonly Lock guard = new();
    private readonly Dictionary<string, State> states = [];

    internal string Opening(string model) { lock (guard) return StateOf(model).Opening; }

    internal bool IsDue(string model, TimeSpan? at = null) { lock (guard) return StateOf(model).IsOld(at ?? Clock.Now); }

    internal async Task Look(string model, int count, TimeSpan now, Func<string, Task<TimeSpan?>> timing)
    {
        State current;
        lock (guard)
        {
            current = StateOf(model);
            if (!current.IsOld(now)) return;
            states[model] = current with { LookedAt = now };
        }
        if (current.Time is { } before && await Best(() => timing(current.Opening)) is { } time && time / before <= Slowdown) return;
        var times = await Task.WhenAll(Openings.Take(count).Select(async opening => (Opening: opening, Time: await Best(() => timing(opening)))));
        var quickest = times.Where(found => found.Time is not null).OrderBy(found => found.Time).FirstOrDefault();
        lock (guard) states[model] = quickest.Time is null ? StateOf(model) with { LookedAt = null } : StateOf(model) with { Opening = quickest.Opening, Time = quickest.Time };
    }

    private State StateOf(string model) => states.GetValueOrDefault(model) ?? new();

    private static async Task<TimeSpan?> Best(Func<Task<TimeSpan?>> timing)
    {
        List<TimeSpan> times = [];
        for (var count = 0; count < Tries; count++)
        {
            if (await timing() is not { } time) return null;
            times.Add(time);
        }
        return times.Skip(1).Min();
    }
}
