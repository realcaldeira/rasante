using System.Diagnostics;

namespace Rasante.Core;

/// <summary>Um relógio que só anda para a frente, mesmo que acertem a hora do computador.</summary>
internal static class Clock
{
    public static TimeSpan Now => Stopwatch.GetElapsedTime(0);
}
