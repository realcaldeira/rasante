using Rasante.Core;

namespace Rasante.App;

/// <summary>Uma marca ou um desenho por cima da tela, em pixels contados de cima para baixo.</summary>
public sealed class BoardItem
{
    private readonly int page;

    /// <summary>null num desenho.</summary>
    public Core.Mark? Mark { get; }
    /// <summary>null numa marca.</summary>
    public Sketch? Sketch { get; }
    public Area Area { get; private set; }
    /// <summary>Onde a nota está escrita. null enquanto não se achou o lugar.</summary>
    public Area? Note { get; internal set; }
    public bool IsHidden { get; internal set; }
    /// <summary>O zoom da tela em que ele está.</summary>
    public double Scale { get; private set; }
    /// <summary>O traço no lugar de agora. Vazio num texto, que é só a nota.</summary>
    public IReadOnlyList<Place[]> Lines { get; private set; } = [];
    public Area? Outline { get; private set; }
    public TimeSpan Since { get; }
    /// <summary>Quando a nota foi escrita neste lugar.</summary>
    public TimeSpan WrittenAt { get; internal set; }

    internal Anchor? Anchor { get; set; }
    /// <summary>Onde estava o item em que ele está preso.</summary>
    internal Area? Start { get; set; }
    internal Area Home { get; }
    internal int Misses { get; set; }

    internal BoardItem(Core.Mark? mark, Sketch? sketch, Area area, double scale, Anchor? anchor, int page, TimeSpan since)
    {
        (Mark, Sketch, Home, Anchor, this.page, Since) = (mark, sketch, area, anchor, page, since);
        Move(area, scale);
    }

    internal bool IsFrom(int other) => page == other;

    internal void Move(Area area, double scale)
    {
        (Area, Scale) = (area, scale);
        Lines = Mark is { } mark ? Figures.Around(area, mark.Shape, scale) : Figures.Of(Current!, scale);
        Outline = Figures.Bounds(Lines);
    }

    public Core.Ink Ink => Mark?.Ink ?? Sketch!.Ink;
    public string Text => Mark?.Note ?? Sketch!.Note;
    internal bool IsText => Sketch?.Shape == SketchShape.Text;

    /// <summary>O desenho no lugar de agora.</summary>
    public Sketch? Current => Sketch is null ? null
        : Sketch.Of(Sketch.Shape, [.. Sketch.Path.Select(place => new Place(place.X + Area.X - Home.X, place.Y + Area.Y - Home.Y))], Sketch.Ink, Sketch.Note);

    /// <summary>O traço com a grossura dele: uma linha reta sozinha não teria altura.</summary>
    internal Area? Body => Outline?.Inset(-Figures.Stroke / 2 * Scale);

    /// <summary>Tudo que ele ocupa, com a nota.</summary>
    public Area Frame
    {
        get
        {
            var shape = Outline?.Inset(-4 * Scale);
            return shape is { } one && Note is { } other ? one.Union(other) : shape ?? Note ?? Area;
        }
    }
}

/// <summary>
/// As regras do que é desenhado por cima da tela. O que marca um item vai junto quando a página rola, e sai quando você clica nele,
/// com Esc ou quando vem outra marca. Os desenhos ficam até limpar. Tudo na thread da interface; quem pinta é BoardWindows.
/// </summary>
/// <param name="screens">As telas de agora.</param>
/// <param name="measure">O tamanho, em pixels, de uma nota com este texto numa tela com este zoom.</param>
/// <param name="now">Um relógio que só anda para a frente.</param>
/// <param name="button">O tamanho do botão de limpar, sem o zoom.</param>
public sealed class Board(Func<IReadOnlyList<ScreenInfo>> screens, Func<string, double, (double Width, double Height)> measure, Func<TimeSpan> now, (double Width, double Height) button)
{
    private static readonly TimeSpan MarkTime = TimeSpan.FromSeconds(120), Dwell = TimeSpan.FromMilliseconds(350), Freshness = TimeSpan.FromSeconds(1);
    /// <summary>Quantas leituras seguidas sem achar o item até desistir dele. Uma página que se redesenha some por um instante.</summary>
    private const int MostMisses = 10;

    private readonly List<BoardItem> items = [];

    public (double Width, double Height) Button { get; set; } = button;
    private int page;
    private (Task<IReadOnlyList<TextLayer>> Task, TimeSpan At)? reading;
    private (Place Place, TimeSpan Since) rest;

    /// <summary>Onde há texto na tela, da janela da frente para a de trás, para a nota não ficar em cima. Nunca falha.</summary>
    public Func<Task<IReadOnlyList<TextLayer>>>? ReadTexts { get; set; }

    /// <summary>Algo apareceu, saiu ou mudou de lugar.</summary>
    public event Action? Changed;

    public IReadOnlyList<BoardItem> Items => items;
    /// <summary>Onde está o botão de limpar. null quando ele não aparece.</summary>
    public Area? ClearButton { get; private set; }
    /// <summary>O que é ocupado agora, para a legenda desviar.</summary>
    public IReadOnlyList<Area> Occupied => [.. items.Where(item => !item.IsHidden).Select(item => item.Frame)];
    public IReadOnlyList<Sketch> Drawings => [.. items.Where(item => !item.IsHidden).Select(item => item.Current).OfType<Sketch>()];

    public async Task Mark(Area area, Core.Mark mark, Anchor? anchor)
    {
        var item = await Create(mark, null, area, anchor);
        // A mesma marca de novo é a mesma: não se empilha.
        items.RemoveAll(other => other.Mark is not null && (!other.IsFrom(page) || other.Area == area));
        Add(item);
    }

    public async Task Draw(Sketch sketch, Anchor? anchor) => Add(await Create(null, sketch, sketch.Area, anchor));

    /// <summary>O lugar do item é lido antes de desenhar: se a página rolar logo em seguida, já dá para saber quanto.</summary>
    private async Task<BoardItem> Create(Core.Mark? mark, Sketch? sketch, Area area, Anchor? anchor)
    {
        var current = page;
        var start = anchor is null ? null : (await anchor.Find())?.Area;
        return new(mark, sketch, area, ScaleAt(area), anchor, current, now()) { Start = start };
    }

    /// <summary>Tira tudo. false se não havia nada.</summary>
    public bool Clear() => Remove(_ => true);

    /// <summary>Daqui em diante é outro pedido, ou outro passo: a próxima marca tira as de antes.</summary>
    public void TurnPage() => page++;

    public void ClearMarks() => Remove(item => item.Mark is not null);

    /// <summary>Você clicou no que estava marcado.</summary>
    public void Clicked(Place point) => Remove(item => item.Mark is not null && item.Area.Inset(-4 * item.Scale).Holds(point));

    private bool Remove(Predicate<BoardItem> isGone)
    {
        if (items.RemoveAll(isGone) == 0) return false;
        if (items.Count == 0) ClearButton = null;
        Changed?.Invoke();
        return true;
    }

    private void Add(BoardItem item)
    {
        items.Add(item);
        if (item.Text != "") _ = Write(item);
        // Um desenho que chega depois não pode riscar o que já está escrito.
        if (item.Body is { } shape)
            foreach (var other in items.ToArray())
                if (other != item && !other.IsText && other.Note?.Intersects(shape) == true) _ = Write(other);
        Changed?.Invoke();
    }

    // Notas

    private async Task Write(BoardItem item)
    {
        if (item.IsText)
        {
            var (width, height) = measure(item.Text, item.Scale);
            item.Note = Inside(new(item.Area.X, item.Area.Y, width, height));
        }
        else
        {
            var texts = await Texts();
            if (!items.Contains(item)) return;
            item.Note = PlaceFor(item, texts);
        }
        item.WrittenAt = now();
        Changed?.Invoke();
    }

    /// <summary>Várias marcas de uma vez usam a mesma leitura.</summary>
    private Task<IReadOnlyList<TextLayer>> Texts()
    {
        if (ReadTexts is not { } read) return Task.FromResult<IReadOnlyList<TextLayer>>([]);
        if (reading is { } last && now() - last.At < Freshness) return last.Task;
        var task = read();
        reading = (task, now());
        return task;
    }

    /// <summary>A tela que tem mais desta área. null sem tela nenhuma.</summary>
    private ScreenInfo? ScreenOf(Area area)
    {
        double Share(ScreenInfo screen)
        {
            var common = Work(screen).Intersection(area);
            // Um ponto ou uma linha reta não têm área, mas estão em alguma tela.
            return common.Width < 0 || common.Height < 0 ? 0 : common.Width * common.Height + 1;
        }
        return screens().MaxBy(Share);
    }

    private static Area Work(ScreenInfo screen) => new(screen.WorkArea.X, screen.WorkArea.Y, screen.WorkArea.Width, screen.WorkArea.Height);
    private Area RoomFor(Area area) => ScreenOf(area) is { } screen ? Work(screen) : area;
    private double ScaleAt(Area area) => ScreenOf(area)?.Scale ?? 1;

    private Area Inside(Area note)
    {
        var room = RoomFor(note);
        return note with { X = Math.Max(room.X, Math.Min(note.X, room.MaxX - note.Width)), Y = Math.Max(room.Y, Math.Min(note.Y, room.MaxY - note.Height)) };
    }

    private Area PlaceFor(BoardItem item, IReadOnlyList<TextLayer> texts)
    {
        // A nota de uma seta explica de onde ela sai.
        var target = item.Current is { Shape: SketchShape.Line or SketchShape.Arrow } line
            ? new Area(line.Path[0].X, line.Path[0].Y, 0, 0).Inset(-6 * item.Scale) : item.Outline ?? item.Area;
        var room = RoomFor(target);
        var others = items.Where(other => other != item && !other.IsHidden).SelectMany(other => new[] { other.Body, other.Note });
        var own = item.Sketch is null ? null : item.Body;
        IEnumerable<TextLayer> busy = others.Append(own).OfType<Area>().Select(area => new TextLayer(area, [area]));
        TextMap map = new(room, [.. busy, .. texts]);
        var (width, height) = measure(item.Text, item.Scale);
        return NotePlace.Beside(target, width, height, room, map.Cover, item.Scale);
    }

    // Acompanhar

    /// <summary>Confere onde cada item está. true se algo saiu do lugar. null quando não resta nada.</summary>
    public async Task<bool?> Step(Place mouse)
    {
        Remove(item => item.Mark is not null && now() - item.Since > MarkTime);
        var held = items.Where(item => item.Anchor is not null).ToArray();
        var places = await Task.WhenAll(held.Select(item => item.Anchor!.Find()));
        var hasMoved = false;
        foreach (var (item, found) in held.Zip(places))
            // Durante a leitura, ele pode ter saído.
            if (items.Contains(item)) hasMoved |= Update(item, found);
        if (hasMoved) Changed?.Invoke();
        OfferToClear(mouse);
        return items.Count == 0 ? null : hasMoved;
    }

    private bool Update(BoardItem item, AnchorPlace? found)
    {
        if (found is not { } place)
        {
            if (++item.Misses < MostMisses) return false;
            // Fechada a janela, a marca não fica apontando para o nada. O desenho é seu e fica.
            item.Anchor = null;
            if (item.Mark is not null) Remove(other => other == item);
            return false;
        }
        item.Misses = 0;
        var start = item.Start ??= place.Area;
        // Uma marca é do tamanho do item, que pode crescer. Um desenho só anda junto.
        double width = item.Home.Width, height = item.Home.Height;
        if (item.Mark is not null && !start.IsEmpty)
            (width, height) = (Math.Max(1, width + place.Area.Width - start.Width), Math.Max(1, height + place.Area.Height - start.Height));
        Area area = new(item.Home.X + place.Area.X - start.X, item.Home.Y + place.Area.Y - start.Y, width, height);
        if (area == item.Area && item.IsHidden != place.IsVisible) return false;
        var hasShown = item.IsHidden && place.IsVisible;
        var before = (item.Area, item.Scale);
        if (item.Note is { } note) item.Note = note with { X = note.X + area.X - before.Area.X, Y = note.Y + area.Y - before.Area.Y };
        // Escondido, ele pode estar fora de todas as telas, e o zoom fica o de antes.
        item.Move(area, place.IsVisible ? ScaleAt(area) : before.Scale);
        item.IsHidden = !place.IsVisible;
        // De volta à vista, ou empurrada para fora da tela, a nota procura outro lado.
        if (!item.IsHidden && !item.IsText && item.Note is { } moved && (hasShown || item.Scale != before.Scale || !RoomFor(area).Contains(moved)))
            item.Note = PlaceFor(item, []);
        return true;
    }

    // Limpar

    /// <summary>Só com o mouse parado em cima do traço ou da nota: quem está de passagem para clicar no item não quer um botão na frente.</summary>
    private void OfferToClear(Place mouse)
    {
        if (items.Count == 0) return;
        Area point = new(mouse.X, mouse.Y, 0, 0);
        var scale = ScaleAt(point);
        if (double.Hypot(mouse.X - rest.Place.X, mouse.Y - rest.Place.Y) > 3 * scale) rest = (mouse, now());
        if (ClearButton is { } shown)
        {
            if (shown.Inset(-30 * scale).Holds(mouse) || items.Any(item => IsOver(item, mouse))) return;
            ClearButton = null;
        }
        else
        {
            if (now() - rest.Since <= Dwell || items.Find(item => IsOver(item, mouse)) is null) return;
            ClearButton = NotePlace.Beside(point, Button.Width * scale, Button.Height * scale, RoomFor(point), area => items.Any(item => item.Note?.Intersects(area) == true) ? 1 : 0, scale);
        }
        Changed?.Invoke();
    }

    private static bool IsOver(BoardItem item, Place point) =>
        !item.IsHidden && (item.Note?.Holds(point) == true || Figures.Touches(item.Lines, point, 9 * item.Scale));
}
