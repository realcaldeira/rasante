namespace Rasante.Core;

/// <summary>O que as mãos fazem de fato no computador.</summary>
public abstract record HandAction
{
    public sealed record OpenApp(string Name) : HandAction;
    public sealed record Press(int Ref, MouseClick Button = MouseClick.Single) : HandAction;
    /// <summary>Marca o item na tela, sem tocar nele.</summary>
    public sealed record Point(int Ref, Core.Mark Style = default) : HandAction;
    public sealed record Flag(int Ref) : HandAction;
    public sealed record Unflag : HandAction;
    public sealed record Fill(int Ref, string Text) : HandAction;
    public sealed record Type(string Text) : HandAction;
    public sealed record Key(string Keys) : HandAction;
    public sealed record Scroll(ScrollDirection Direction) : HandAction;
    /// <summary>Clica num ponto da tela, com o mouse.</summary>
    public sealed record ClickAt(Place Place, MouseClick Button) : HandAction;
    public sealed record Drag(Place From, Place To) : HandAction;
    /// <summary>Contorna uma área da tela, sem tocar nela.</summary>
    public sealed record Mark(Area Area, Core.Mark Style = default) : HandAction;
    public sealed record Draw(Sketch Sketch) : HandAction;
    /// <summary>Tira da tela o que foi desenhado. Lança se não havia nada.</summary>
    public sealed record Clear : HandAction;
}

/// <summary>O foco está num campo de senha, e as mãos se recusam a digitar nele.</summary>
public sealed class SecureFieldRefusedException : Exception;

/// <summary>Um erro das mãos, com a mensagem que aparece para a pessoa.</summary>
public sealed class HandsException(string message) : Exception(message);

public sealed class UnexpectedValueException(string found) : Exception
{
    public string Found { get; } = found;
}

public sealed class ElementGoneException() : Exception(Tr("O elemento saiu da tela.", "That item left the screen."));

internal sealed class PausedTooLongException() : Exception(Tr("A pausa ficou longa demais, e eu parei o pedido.", "The pause was too long, so I stopped the request."));

public interface IHands
{
    /// <summary>O identificador do app da frente. No Windows, o nome do executável em minúsculas, sem ".exe".</summary>
    Task<string> FrontmostAppId();
    /// <summary>O título da janela em uso agora. Vazio se não der para saber.</summary>
    Task<string> WindowTitle();
    Task<Snapshot> Snapshot(CancellationToken cancel = default);
    Task<Snapshot?> Peek(CancellationToken cancel = default) => Task.FromResult<Snapshot?>(null);
    Task Perform(HandAction action, CancellationToken cancel = default);
    /// <summary>Se você deixou ver a tela, nos ajustes.</summary>
    Task<bool> CanSee() => Task.FromResult(false);
    /// <summary>Você acabou de deixar ver a tela, de agora em diante.</summary>
    Task AllowSight() => Task.CompletedTask;
    /// <summary>Uma foto de cada tela, a da janela em uso primeiro. Lança SightRefusedException quando não dá.</summary>
    Task<IReadOnlyList<ScreenPhoto>> Look(CancellationToken cancel = default) => throw new SightRefusedException(SightRefusal.Failed);
    /// <summary>Uma foto bem nítida de um pedaço da tela.</summary>
    Task<ScreenPhoto> LookAt(Area area, CancellationToken cancel = default) => throw new SightRefusedException(SightRefusal.Failed);
    /// <summary>O que está em volta do mouse, com um anel onde ele está: só pelo número do ponto, o modelo erra o lugar.</summary>
    Task<ScreenPhoto> LookAround(Place mouse, CancellationToken cancel = default) => throw new SightRefusedException(SightRefusal.Failed);
    Task<(Spot Spot, ScreenPhoto? Region)> Inspect(Spot spot, CancellationToken cancel = default) => Task.FromResult<(Spot, ScreenPhoto?)>((spot, null));
    Task<IReadOnlyList<PaintedItem>> Painted(IReadOnlyList<int> refs, CancellationToken cancel = default) => Task.FromResult<IReadOnlyList<PaintedItem>>([]);
    Task<IReadOnlyList<Area>> Shapes(ShapeName name, CancellationToken cancel = default) => Task.FromResult<IReadOnlyList<Area>>([]);
    /// <summary>Onde o mouse está. null se não der para saber.</summary>
    Task<Pointer?> Pointer() => Task.FromResult<Pointer?>(null);
    /// <summary>O que o Rasante desenhou e ainda está na tela.</summary>
    Task<IReadOnlyList<Sketch>> Drawings() => Task.FromResult<IReadOnlyList<Sketch>>([]);
    /// <summary>O nome do botão que está neste ponto. Vazio se não der para saber.</summary>
    Task<string> NameAt(Place place) => Task.FromResult("");
    Task PlaceWindow(WindowPlacement placement, CancellationToken cancel = default) => throw new HandsException(Tr("Não consegui mudar a janela de lugar.", "I couldn't move the window."));
    Task<int?> Chase(Chase chase, Func<ChaseSignal> signal, Func<string, bool> mayClick, CancellationToken cancel = default) => Task.FromResult<int?>(null);
}
