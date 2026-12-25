namespace Rasante.Core;

/// <summary>Quem desenha por cima da tela. As medidas são as do mouse: pixels de verdade, contados de cima para baixo.</summary>
public interface ICanvas
{
    Task Mark(Area area, Mark mark, Anchor? anchor);
    Task Draw(Sketch sketch, Anchor? anchor);
    /// <summary>Tira tudo. false se não havia nada.</summary>
    Task<bool> Clear();
    Task Unmark();
    Task<IReadOnlyList<Sketch>> Drawings();
}

/// <summary>Onde está o item em que uma marca está presa.</summary>
/// <param name="IsVisible">Falso quando ele rolou para fora da vista ou outra janela o cobriu.</param>
public readonly record struct AnchorPlace(Area Area, bool IsVisible = true);

/// <summary>O item em que uma marca está presa, para ela ir junto quando a página rola ou a janela muda de lugar.</summary>
/// <param name="find">Onde ele está agora. null se não existe mais. Nunca falha.</param>
public sealed class Anchor(Func<Task<AnchorPlace?>> find)
{
    public Task<AnchorPlace?> Find() => find();
}
