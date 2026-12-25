using Rasante.Core;

namespace Rasante.App;

/// <summary>Só os pedaços de texto que dá para ver, para a legenda não fugir do que está escondido atrás de outra janela.</summary>
public static class VisibleTexts
{
    /// <param name="layers">Da janela da frente para a de trás.</param>
    public static IReadOnlyList<Area> In(IReadOnlyList<TextLayer> layers)
    {
        List<Area> seen = [];
        for (var at = 0; at < layers.Count; at++)
        {
            List<Area> parts = [.. layers[at].Texts.Select(text => text.Intersection(layers[at].Frame)).Where(text => !text.IsEmpty)];
            for (var above = 0; above < at && parts.Count > 0; above++)
            {
                var cover = layers[above].Frame;
                parts = [.. parts.SelectMany(part => Without(part, cover))];
            }
            seen.AddRange(parts);
        }
        return seen;
    }

    /// <summary>O que sobra de uma área com outra por cima: até quatro faixas.</summary>
    private static IEnumerable<Area> Without(Area part, Area cover)
    {
        var hidden = part.Intersection(cover);
        if (hidden.IsEmpty) return [part];
        Area[] left =
        [
            new(part.X, part.Y, part.Width, hidden.Y - part.Y), new(part.X, hidden.MaxY, part.Width, part.MaxY - hidden.MaxY),
            new(part.X, hidden.Y, hidden.X - part.X, hidden.Height), new(hidden.MaxX, hidden.Y, part.MaxX - hidden.MaxX, hidden.Height),
        ];
        return left.Where(area => !area.IsEmpty);
    }
}
