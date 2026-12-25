using Rasante.Core;

namespace Rasante.App;

public enum Corner { TopRight, TopLeft, BottomRight, BottomLeft }

/// <summary>O lugar da legenda e o canto em que ela se apoia, para crescer sem se mexer.</summary>
public readonly record struct Spot(Area Card, Corner Corner)
{
    private bool IsRight => Corner is Corner.TopRight or Corner.BottomRight;
    private bool IsTop => Corner is Corner.TopRight or Corner.TopLeft;

    public static Spot In(Area area, Corner corner, double width, double height)
    {
        Spot whole = new(area, corner);
        return whole with { Card = new(whole.IsRight ? area.MaxX - width : area.X, whole.IsTop ? area.MaxY - height : area.Y, width, height) };
    }

    /// <summary>A janela transparente em volta do cartão. Ela não muda de tamanho: quem se anima é só o cartão, sem trancos.</summary>
    public Area Stage(double width, double height, double margin) =>
        new(IsRight ? Card.MaxX + margin - width : Card.X - margin, IsTop ? Card.MaxY + margin - height : Card.Y - margin, width, height);

    /// <summary>A folga em volta dos textos, para nem a sombra encostar neles.</summary>
    private const double Gap = 8;
    /// <summary>Espaço para a frase crescer sem a legenda ter de mudar de lugar.</summary>
    private const double RoomWidth = 480, RoomHeight = 140;

    /// <param name="busy">Onde o Rasante vai clicar, e o que ele está mostrando ou desenhou.</param>
    public static TextMap Map(Area room, IEnumerable<Area> texts, IEnumerable<Area> busy)
    {
        TextLayer seen = new(room, [.. texts.Select(text => text.Inset(-Gap))]);
        return new(room, [.. busy.Select(area => new TextLayer(area, [area])), seen]);
    }

    /// <summary>null quando cobriria algum texto.</summary>
    /// <param name="now">Onde a legenda já está, se estiver à vista.</param>
    /// <param name="mustAppear">Sem a sua resposta nada anda, então uma pergunta aparece de qualquer jeito.</param>
    public static Spot? Find(TextMap texts, Area room, double width, double height, Spot? now, bool wasInTag, bool mustAppear)
    {
        if (now is { } old && In(old.Card, old.Corner, width, height) is var same && texts.IsFree(same.Card)) return same;
        var found = texts.Place(Math.Max(width, RoomWidth), Math.Max(height, RoomHeight))
            ?? (wasInTag ? null : texts.Place(width, height))
            ?? (mustAppear ? texts.LeastCovered(width, height) : null);
        if (found is not { } area) return null;
        bool isRight = area.X + area.Width / 2 > room.X + room.Width / 2, isTop = area.Y + area.Height / 2 > room.Y + room.Height / 2;
        return In(area, isTop ? isRight ? Corner.TopRight : Corner.TopLeft : isRight ? Corner.BottomRight : Corner.BottomLeft, width, height);
    }
}
