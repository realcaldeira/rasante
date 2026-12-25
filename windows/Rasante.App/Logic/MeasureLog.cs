using System.Globalization;
using System.IO;
using Rasante.Core;

namespace Rasante.App;

public sealed class MeasureLog(string folder)
{
    public string FileOf(DateTime day) => Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"uso-{day:yyyy-MM}.jsonl"));

    public void Add(Measure measure)
    {
        if (measure.Outcome == "ignored") return;
        try
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(FileOf(DateTime.Now), measure.Line + "\n");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
