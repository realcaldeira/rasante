namespace Rasante.Core;

public enum ScrollDirection { Up, Down, Left, Right }

/// <summary>O botão do mouse, ou quantas vezes ele é apertado.</summary>
public enum MouseClick { Single, Double, Right }

/// <summary>Um passo, como foi dito ou como o modelo pediu.</summary>
public abstract record Step
{
    public sealed record OpenApp(string Name) : Step;
    public sealed record Click(string Label) : Step;
    /// <summary>Marca uma opção pelo nome. Uma caixa que já está marcada fica como está.</summary>
    public sealed record Choose(string Name) : Step;
    public sealed record ClickRef(int Ref, MouseClick Button = MouseClick.Single) : Step;
    /// <summary>Só mostra onde fica.</summary>
    public sealed record PointRef(int Ref, Mark Style = default) : Step;
    /// <summary>Os mesmos dois, achados na foto da tela.</summary>
    public sealed record ClickAt(Spot Spot) : Step;
    public sealed record PointAt(Spot Spot, Mark Style = default) : Step;
    /// <summary>Arrasta de um lugar da foto e solta em outro.</summary>
    public sealed record Drag(Spot Thing, Spot Goal) : Step;
    public sealed record Fill(int Ref, string Text) : Step;
    /// <summary>Preenche um campo pelo nome. Replaces diz se é para trocar o que já estiver nele.</summary>
    public sealed record FillField(string Name, string Text, bool Replaces) : Step;
    public sealed record Type(string Text) : Step;
    public sealed record Key(string Keys) : Step;
    public sealed record Scroll(ScrollDirection Direction) : Step;
    /// <summary>Desenha por cima da tela, sem tocar em nada.</summary>
    public sealed record Draw(Sketch Sketch) : Step;
    /// <summary>Tira da tela tudo que o Rasante desenhou.</summary>
    public sealed record Clear : Step;
    /// <summary>Para de vigiar o que tinha sido pedido.</summary>
    public sealed record StopWatching : Step;
    public sealed record Stop : Step;

    internal bool OpensApp => this is OpenApp;
    internal bool OnlyShows => this is PointRef or PointAt or Draw or Clear;
    /// <summary>Só dá para fazer achando um nome na tela.</summary>
    internal bool NeedsScreen => this is Click or Choose or FillField;
    /// <summary>Escolher uma opção é clicar nela.</summary>
    internal Step AsClick => this is Choose(var name) ? new Click(name) : this;

    internal bool IsClick => this is Click or Choose or ClickRef or ClickAt;
    internal bool PressesReturn => this is Key(var keys) && KeyCombo.Parse(keys) == KeyCombo.Parse("return") || this is Type(var text) && HasLineBreak(text);
    /// <summary>Se o item é achado pelo nome na tela que estiver aberta.</summary>
    internal bool IsByName => this is Click or FillField;

    internal bool Names(IEnumerable<string> texts) => (this switch { Click(var label) => label, FillField(var field, _, _) => field, _ => null }) is { } name && texts.Any(text => name.Mentions(text) || text.Mentions(name));

    /// <summary>O número do item, que só vale na tela em que o plano foi feito.</summary>
    internal int? Number => this switch
    {
        ClickRef(var number, _) => number,
        PointRef(var number, _) => number,
        Fill(var number, _) => number,
        _ => null,
    };

    internal Step Pointed(int number) => this switch
    {
        ClickRef click => click with { Ref = number },
        PointRef point => point with { Ref = number },
        Fill fill => fill with { Ref = number },
        _ => this,
    };

    /// <summary>Se depois dele a página pode ser outra. Marcar uma opção ou preencher um campo não troca de página.</summary>
    internal bool MayMove(Snapshot? screen) => this switch
    {
        Key or OpenApp or Click or ClickAt or Drag => true,
        ClickRef(var number, _) => screen?.Elements.FirstOrDefault(element => element.Ref == number)?.Role is not ("radio" or "checkbox" or "toggle" or "field" or "slider"),
        _ => false,
    };

    /// <summary>O ponto da tela em que algo acontece. Só dá para conferir pela foto se deu certo.</summary>
    internal Place? TouchedPlace => this switch
    {
        ClickAt(var spot) => spot.Center,
        Drag(_, var goal) => goal.Center,
        _ => null,
    };
}
