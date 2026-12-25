using System.Diagnostics;
using System.Drawing;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Lê a janela em uso, clica, digita, rola e abre apps.</summary>
public sealed class WindowsHands : IHands
{
    private static string Covered => Tr("O elemento está coberto por outra janela.", "That item is covered by another window.");
    private static string NothingDrawn => Tr("Não há nada desenhado na tela.", "Nothing is drawn on the screen.");
    private static string Disabled => Tr("Esse item está desativado.", "That item is disabled.");
    private static string NotPlaced => Tr("Não consegui mudar a janela de lugar.", "I couldn't move the window.");
    private static string FrontChanged => Tr("A janela da frente mudou, e eu parei de clicar.", "The front window changed, so I stopped clicking.");

    /// <summary>Quanto o Chrome pode levar para montar a página.</summary>
    private static readonly TimeSpan PageLimit = TimeSpan.FromSeconds(1.5);
    /// <summary>Para uma janela que já ficou sem página uma vez: esperar tudo de novo a cada frase seria pior.</summary>
    private static readonly TimeSpan ShortPageLimit = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan WindowLimit = TimeSpan.FromSeconds(3);
    /// <summary>O tempo de uma leitura inteira e o de uma pergunta curta, já com a folga de um app lento.</summary>
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(3), AskLimit = TimeSpan.FromSeconds(1), PressLimit = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan FocusLimit = TimeSpan.FromMilliseconds(400), ValueLimit = TimeSpan.FromMilliseconds(120);
    private const int HitAttempts = 4;

    private readonly InstalledApps apps;
    private readonly Func<Task> willTouch;
    private readonly Func<Point, bool, Task> willPoint;
    private readonly ICanvas? canvas;
    private readonly Sight sight;
    private readonly AutomationThread automation = new();
    /// <summary>Só para as leituras feitas antes da hora: elas nunca seguram um clique.</summary>
    private readonly AutomationThread scout = new();
    private readonly SafetyPolicy policy = new();
    private readonly HashSet<nint> pageless = [];

    private Dictionary<int, Handle> handles = [];
    private (nint Window, Rectangle Frame, IReadOnlyList<ScrollPane> All) panes = (0, Rectangle.Empty, []);
    private int nextRef = 1;
    /// <summary>O último clicado sem o mouse.</summary>
    private Handle? lastPressed;
    /// <summary>O app que acabou de ser aberto e ainda pode estar com a janela vazia.</summary>
    private long? openedAt;

    /// <param name="willTouch">Avisa que as mãos vão mexer na janela, no teclado ou no mouse.</param>
    /// <param name="willPoint">Mostra na tela onde vai ser, e as mãos esperam ele terminar. Com true, some logo depois: a tela vai ser conferida por foto.</param>
    /// <param name="canvas">Quem desenha por cima da tela.</param>
    /// <param name="sight">Sem isto, as mãos não olham a tela.</param>
    /// <remarks>
    /// As medidas são pixels de verdade, contados do canto de cima à esquerda da tela principal. Os avisos e os desenhos chegam
    /// fora da thread da interface.
    /// </remarks>
    public WindowsHands(InstalledApps apps, Func<Task>? willTouch = null, Func<Point, bool, Task>? willPoint = null, ICanvas? canvas = null, Sight? sight = null)
    {
        this.apps = apps;
        this.willTouch = willTouch ?? (() => Task.CompletedTask);
        this.willPoint = willPoint ?? ((_, _) => Task.CompletedTask);
        this.canvas = canvas;
        this.sight = sight ?? new(() => false, () => Task.CompletedTask, _ => Task.FromResult(Array.Empty<byte>()), () => Task.FromResult<IReadOnlyList<Rectangle>>([]));
    }

    private bool OpenedRecently => openedAt is { } at && Stopwatch.GetElapsedTime(at) < WindowLimit;

    public async Task<string> FrontmostAppId()
    {
        await AppInUse.BringForward().ConfigureAwait(false);
        return AppInUse.Current?.Id ?? "";
    }

    public Task<string> WindowTitle() => Task.FromResult(AppInUse.Current is { } app ? Desktop.TitleOf(app.Handle) : "");

    public Task<IReadOnlyList<(string Id, string Name)>> OpenApps() => Task.Run<IReadOnlyList<(string, string)>>(() =>
        [.. Desktop.Windows().Where(window => Desktop.ProcessOf(window) != Environment.ProcessId && Desktop.IsOrdinary(window)).Select(AppInUse.Identify)
            .Where(app => app.Id != "" && !policy.Blocks(app.Id)).DistinctBy(app => app.Id).Select(app => (app.Id, Name: NameOf(app))).OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)]);

    /// <summary>
    /// Avisa o app da frente que ele vai ser lido e diz o nome do que dá para clicar nele. Chamado quando a pessoa começa a
    /// falar, para a página já estar pronta no fim. Os números da última leitura continuam valendo. Nunca falha.
    /// </summary>
    public async Task<IReadOnlyList<string>> GetReady() => await Glance<List<string>>((automation, app) =>
    {
        WindowReader reader = new(automation);
        reader.Read(app.Handle);
        return [.. reader.Elements.Where(element => element.IsEnabled && element.Role != "text" && element.Label != "").Select(element => element.Label)];
    }).ConfigureAwait(false) ?? [];

    public Task<Snapshot?> Peek(CancellationToken cancel = default) => Glance<Snapshot>((automation, app) =>
    {
        WindowReader reader = new(automation, nextRef, keepsLinks: true);
        reader.Read(app.Handle);
        reader.Release();
        return new(app.Id, NameOf(app), Desktop.TitleOf(app.Handle), reader.Elements, reader.IsCut, reader.GoesOn);
    }, cancel);

    private async Task<T?> Glance<T>(Func<Automation, AppWindow, T> read, CancellationToken cancel = default) where T : class
    {
        try
        {
            if (await Task.Run(() => AppInUse.Current, cancel).ConfigureAwait(false) is not { } app || policy.Blocks(app.Id) || AppInUse.IsAboveUs(app)) return null;
            return await scout.Run(automation => read(automation, app), ReadLimit, cancel).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("mãos", $"não li antes da hora: {error.GetType().Name}");
            return null;
        }
    }

    public Task<Snapshot> Snapshot(CancellationToken cancel = default) => Guard(async () =>
    {
        await AppInUse.BringForward(cancel).ConfigureAwait(false);
        while (AppInUse.Current is null && OpenedRecently) await Task.Delay(30, cancel).ConfigureAwait(false);
        var app = AppInUse.Current ?? throw NoWindow();
        // O conteúdo de um app bloqueado nem chega a ser lido.
        if (policy.Blocks(app.Id)) return new(app.Id, NameOf(app));
        RequireAccess(app);
        var reader = await Read(app, cancel).ConfigureAwait(false);
        handles = reader.Handles;
        panes = (app.Handle, Desktop.Frame(app.Handle), reader.Panes);
        nextRef += reader.Elements.Count;
        return new Snapshot(app.Id, NameOf(app), Desktop.TitleOf(app.Handle), reader.Elements, reader.IsCut, reader.GoesOn);
    }, cancel);

    /// <summary>Numa aba nova, ou que ficou minutos escondida, o Chrome mostra a janela antes da página. Um app recém-aberto, antes de tudo.</summary>
    private async Task<WindowReader> Read(AppWindow app, CancellationToken cancel)
    {
        var start = Stopwatch.GetTimestamp();
        var window = app.Handle;
        var expectsPage = Desktop.OwnerOf(window) == 0 && Desktop.HoldsPage(window);
        var limit = pageless.Contains(window) ? ShortPageLimit : PageLimit;
        while (true)
        {
            var reader = await automation.Run(automation =>
            {
                WindowReader reader = new(automation, nextRef, keepsLinks: true);
                reader.Read(window);
                return reader;
            }, ReadLimit, cancel).ConfigureAwait(false);
            if (reader.HasPage) pageless.Remove(window);
            var waitsForPage = expectsPage && !reader.HasPage && Stopwatch.GetElapsedTime(start) < limit;
            if (!waitsForPage && (reader.Elements.Count > 0 || !OpenedRecently))
            {
                if (expectsPage && !reader.HasPage) pageless.Add(window);
                return reader;
            }
            await Task.Delay(30, cancel).ConfigureAwait(false);
        }
    }

    public Task<bool> CanSee() => Task.FromResult(sight.IsOn());
    public Task AllowSight() => sight.TurnOn();

    public Task<IReadOnlyList<ScreenPhoto>> Look(CancellationToken cancel = default) =>
        Guard(() => ScreenEyes.Look(AppInUse.Current?.Handle ?? 0, sight, cancel), cancel);

    public Task<ScreenPhoto> LookAt(Area area, CancellationToken cancel = default) => Guard(() => ScreenEyes.LookAt(area, sight, cancel), cancel);

    public Task<ScreenPhoto> LookAround(Place mouse, CancellationToken cancel = default) => Guard(() => ScreenEyes.LookAround(mouse, sight, cancel), cancel);

    public Task<(Spot Spot, ScreenPhoto? Region)> Inspect(Spot spot, CancellationToken cancel = default) => Guard<(Spot, ScreenPhoto?)>(async () =>
    {
        if (!sight.IsOn()) throw new SightRefusedException(SightRefusal.Failed);
        var center = spot.Area.Center();
        RefuseBlockedAppAt(center);
        var (region, picture, scale) = await ScreenEyes.Inspect(center, sight, cancel).ConfigureAwait(false);
        if (ColorTarget.Of(spot.Name) is not { } shape) return (spot, region);
        return shape.Locate(picture, region.Frame, new(center.X, center.Y), scale) is { } area ? (spot with { Area = area }, region) : throw new ElementGoneException();
    }, cancel);

    public Task<IReadOnlyList<PaintedItem>> Painted(IReadOnlyList<int> refs, CancellationToken cancel = default) => Guard(async () =>
    {
        if (await Outline().ConfigureAwait(false) is not { } photo) return [];
        (int Ref, Handle Handle)[] items = [.. refs.Where(handles.ContainsKey).Select(reference => (reference, handles[reference]))];
        var areas = await automation.Run(_ => items.Select(item => Automation.AreaOf(item.Handle.Element)).ToArray(), AskLimit, cancel).ConfigureAwait(false);
        return photo.Painted(items.Zip(areas).Where(item => TreeRules.PressPoint(item.Second, item.First.Handle.Visible) is { } point && CanClick(item.First.Handle, point))
            .Select(item => (item.First.Ref, item.Second, item.First.Handle.Visible)));
    }, cancel);

    public Task<IReadOnlyList<Area>> Shapes(ShapeName name, CancellationToken cancel = default) => Guard(async () => await Outline().ConfigureAwait(false) is { } photo ? photo.Shapes(name) : [], cancel);

    private async Task<PhotoPixels?> Outline() =>
        sight.IsOn() && AppInUse.Current is { } app && !policy.Blocks(app.Id) ? await ScreenEyes.Outline(app.Handle, sight).ConfigureAwait(false) : null;

    public Task<int?> Chase(Chase chase, Func<ChaseSignal> signal, Func<string, bool> mayClick, CancellationToken cancel = default) => Guard<int?>(async () =>
    {
        if (Pursuit.Of(chase) is not { } pursuit || !sight.IsOn()) return null;
        await AppInUse.BringForward(cancel).ConfigureAwait(false);
        if (AppInUse.Current is not { } app) return null;
        if (policy.Blocks(app.Id)) throw new SecureFieldRefusedException();
        RequireAccess(app);
        using var feed = ScreenEyes.Follow(app.Handle);
        await willTouch().ConfigureAwait(false);
        return await pursuit.Run(feed, signal, point => Strike(point, app, mayClick, cancel), cancel).ConfigureAwait(false);
    }, cancel);

    private async Task<bool> Strike(Point point, AppWindow app, Func<string, bool> mayClick, CancellationToken cancel)
    {
        if (!Reaches(app, point) || (await sight.Drawn().ConfigureAwait(false)).Any(drawn => drawn.Contains(point))) return false;
        if (await Under(point, cancel).ConfigureAwait(false) is not { } name) return false;
        if (!mayClick(name)) throw new ChaseStoppedException(name);
        cancel.ThrowIfCancellationRequested();
        if (!Reaches(app, point)) return false;
        InputEvents.Click(point);
        Core.Trace.Current?.Acted();
        return true;
    }

    private bool Reaches(AppWindow app, Point point)
    {
        if (AppInUse.Current?.Handle != app.Handle) throw new HandsException(FrontChanged);
        CheckAppAt(point);
        return IsOver(app.Handle, point);
    }

    public Task PlaceWindow(WindowPlacement placement, CancellationToken cancel = default) => Guard(async () =>
    {
        await AppInUse.BringForward(cancel).ConfigureAwait(false);
        var app = AppInUse.Current ?? throw NoWindow();
        if (policy.Blocks(app.Id)) throw new SecureFieldRefusedException();
        RequireAccess(app);
        await willTouch().ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        if (AppInUse.Current?.Handle != app.Handle || !await WindowSpot.Place(app.Handle, placement, cancel).ConfigureAwait(false)) throw new HandsException(NotPlaced);
        return true;
    }, cancel);

    public Task<IReadOnlyList<Sketch>> Drawings() => canvas?.Drawings() ?? Task.FromResult<IReadOnlyList<Sketch>>([]);

    /// <summary>Nunca falha.</summary>
    public async Task<Pointer?> Pointer()
    {
        try
        {
            var (point, window) = await Task.Run(() => Desktop.Mouse is { } mouse ? (mouse, Desktop.TopAt(mouse)) : default).ConfigureAwait(false);
            if (window == 0 || await Task.Run(() => policy.Blocks(AppInUse.Identify(window).Id)).ConfigureAwait(false)) return null;
            Place place = new(point.X, point.Y);
            if (await RefAt(point).ConfigureAwait(false) is { } reference) return new(place, reference);
            // A primeira resposta do Chrome sobre um ponto é um palpite; a certa chega um instante depois.
            if (!Desktop.HoldsPage(window)) return new(place);
            await Task.Delay(40).ConfigureAwait(false);
            return new(place, await RefAt(point).ConfigureAwait(false));
        }
        catch (Exception error)
        {
            Log.Sink?.Invoke("mãos", $"não sei onde está o mouse: {error.GetType().Name}");
            return null;
        }
    }

    /// <summary>O número do item lido que está neste ponto: do texto para o botão que o contém, até achar um deles.</summary>
    private Task<int?> RefAt(Point point)
    {
        var near = handles.Where(handle => handle.Value.Visible.Contains(point)).ToArray();
        return automation.Run(automation =>
        {
            var next = near.Length == 0 ? null : automation.ElementAt(point);
            for (var step = 0; step < Automation.NearParents && next is not null; step++)
            {
                foreach (var (reference, handle) in near) if (automation.AreSame(handle.Element, next)) return reference;
                next = automation.ParentOf(next);
            }
            return (int?)null;
        }, AskLimit);
    }

    /// <summary>Nunca falha.</summary>
    public async Task<string> NameAt(Place place)
    {
        try { return await Under(PixelAt(place), default).ConfigureAwait(false) ?? ""; }
        catch (Exception error)
        {
            Log.Sink?.Invoke("mãos", $"não sei o que há no ponto: {error.GetType().Name}");
            return "";
        }
    }

    private async Task<string?> Under(Point point, CancellationToken cancel)
    {
        // A primeira resposta do Chrome sobre um ponto é um palpite; a certa chega um instante depois.
        if (await Task.Run(() => Desktop.TopAt(point) is not 0 and var window && Desktop.HoldsPage(window), cancel).ConfigureAwait(false))
        {
            await automation.Run(automation => automation.ElementAt(point), AskLimit, cancel).ConfigureAwait(false);
            await Task.Delay(40, cancel).ConfigureAwait(false);
        }
        return await automation.Run(automation => automation.NameAt(point), AskLimit, cancel).ConfigureAwait(false);
    }

    private static Point PixelAt(Place place) => new((int)Math.Floor(place.X), (int)Math.Floor(place.Y));

    public Task Perform(HandAction action, CancellationToken cancel = default) => Guard(async () =>
    {
        if (action is HandAction.OpenApp(var name))
        {
            await Open(name, cancel).ConfigureAwait(false);
            return true;
        }
        if (await Show(action, cancel).ConfigureAwait(false)) return true;
        await AppInUse.BringForward(cancel).ConfigureAwait(false);
        var app = AppInUse.Current ?? throw NoWindow();
        RequireAccess(app);
        await willTouch().ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        switch (action)
        {
            case HandAction.Press(var reference, MouseClick.Single): await Press(HandleOf(reference), cancel).ConfigureAwait(false); break;
            case HandAction.Press(var reference, var click): await Click(HandleOf(reference), click, cancel).ConfigureAwait(false); break;
            case HandAction.ClickAt(var place, var click): await Click(PixelAt(place), click, cancel).ConfigureAwait(false); break;
            case HandAction.Drag(var from, var to): await Drag(PixelAt(from), PixelAt(to), cancel).ConfigureAwait(false); break;
            case HandAction.Fill(var reference, var text): await Fill(app, HandleOf(reference), text, cancel).ConfigureAwait(false); break;
            case HandAction.Type(var text):
                await RefuseSecureField(cancel).ConfigureAwait(false);
                await InputEvents.Type(text, cancel).ConfigureAwait(false);
                break;
            case HandAction.Key(var keys): InputEvents.Press(KeyCombo.Parse(keys) ?? throw new HandsException(Tr($"Não conheço a tecla {keys}.", $"I don't know the key {keys}."))); break;
            case HandAction.Scroll(var direction):
                await Show(SpotFor(direction, app.Handle).Place ?? Desktop.Frame(app.Handle).Center(), cancel).ConfigureAwait(false);
                InputEvents.Scroll(direction, SpotFor(direction, app.Handle));
                break;
        }
        return true;
    }, cancel);

    private ScrollSpot SpotFor(ScrollDirection direction, nint window)
    {
        var frame = Desktop.Frame(window);
        Point? pointer = Desktop.Mouse is { } mouse && IsOver(window, mouse) ? mouse : null;
        return ScrollSpot.Of(direction, frame.IsEmpty ? null : frame, (window, frame) == (panes.Window, panes.Frame) ? panes.All : [], pointer, Desktop.ScaleAt(window));
    }

    /// <summary>Mostrar e desenhar não mexem em nada: a mão da pessoa pode estar no mouse, e a janela dela fica como está. false se é outra coisa.</summary>
    private async Task<bool> Show(HandAction action, CancellationToken cancel)
    {
        switch (action)
        {
            case HandAction.Clear:
                if (canvas is null || !await canvas.Clear().ConfigureAwait(false)) throw new HandsException(NothingDrawn);
                return true;
            case HandAction.Unflag:
                if (canvas is not null) await canvas.Unmark().ConfigureAwait(false);
                return true;
            case HandAction.Point(var reference, var style):
                await Outline(reference, style, cancel).ConfigureAwait(false);
                return true;
            case HandAction.Flag(var reference):
                await Outline(reference, default, cancel).ConfigureAwait(false);
                return true;
            case HandAction.Mark(var place, var style):
                if (canvas is not null) await canvas.Mark(place, style, await AnchorAt(place).ConfigureAwait(false)).ConfigureAwait(false);
                return true;
            case HandAction.Draw(var sketch):
                if (canvas is not null) await canvas.Draw(sketch, await AnchorAt(sketch.Area).ConfigureAwait(false)).ConfigureAwait(false);
                return true;
            default: return false;
        }
    }

    private async Task Outline(int reference, Mark style, CancellationToken cancel)
    {
        var handle = HandleOf(reference);
        var area = await automation.Run(_ => Automation.AreaOf(handle.Element), AskLimit, cancel).ConfigureAwait(false);
        if (area is not { Width: > 0, Height: > 0 }) throw new ElementGoneException();
        if (canvas is not null) await canvas.Mark(new(area.X, area.Y, area.Width, area.Height), style, new Follower(handle.Element, handle.Window).Anchor).ConfigureAwait(false);
    }

    /// <summary>O que está embaixo de um lugar da foto, para o desenho ir junto com ele. null no que não pode ser lido.</summary>
    private async Task<Anchor?> AnchorAt(Area area)
    {
        var center = PixelAt(new(area.X + area.Width / 2, area.Y + area.Height / 2));
        if (Desktop.TopAt(center) is not (not 0 and var window) || policy.Blocks(AppInUse.Identify(window).Id)) return null;
        return (await Follower.At(center, window).ConfigureAwait(false))?.Anchor;
    }

    /// <summary>Nenhum erro inesperado sai daqui: quem chama mostra a mensagem para a pessoa.</summary>
    private static async Task<T> Guard<T>(Func<Task<T>> work, CancellationToken cancel)
    {
        // Fora da thread da interface, que não pode esperar por outro app.
        try { return await Task.Run(work, cancel).ConfigureAwait(false); }
        catch (Exception error) when (error is OperationCanceledException or HandsException or ElementGoneException or SecureFieldRefusedException or SightRefusedException or ChaseStoppedException) { throw; }
        catch (TimeoutException) { throw new HandsException(Tr("O app da frente não está respondendo.", "The front app isn't responding.")); }
        catch (Exception error) when (error.HResult == Automation.NotAvailable) { throw new ElementGoneException(); }
        catch (Exception error)
        {
            Log.Sink?.Invoke("mãos", $"erro inesperado: {error.GetType().Name} 0x{error.HResult:X8}");
            throw new HandsException(Tr("O Windows não deixou fazer isso agora.", "Windows didn't let me do that just now."));
        }
    }

    private static HandsException NoWindow() => new(Tr("Não há janela em uso.", "There's no window in use."));

    private void RequireAccess(AppWindow app)
    {
        if (AppInUse.IsAboveUs(app))
            throw new HandsException(Tr($"O {NameOf(app)} está aberto como administrador, e o Windows não me deixa mexer nele. Feche e abra do jeito normal.", $"{NameOf(app)} is running as administrator, and Windows won't let me control it. Close it and open it the usual way."));
    }

    /// <summary>O nome do menu Iniciar para quem veio num pacote; senão, o que o fabricante pôs no programa.</summary>
    private string NameOf(AppWindow app) => (AppInUse.PackagedId(app.Process) is { } id ? apps.NameOf(id) : null) ?? AppInUse.DescriptionOf(app);

    private Handle HandleOf(int reference) => handles.TryGetValue(reference, out var handle) ? handle : throw new ElementGoneException();

    private async Task Open(string name, CancellationToken cancel)
    {
        // A lista é de quando o Rasante abriu. Um app instalado depois só aparece numa nova.
        var app = apps.Find(name) ?? new InstalledApps().Find(name) ?? throw new HandsException(Tr($"Não achei o app {name}.", $"I couldn't find the app {name}."));
        await AppLauncher.Open(app, cancel).ConfigureAwait(false);
        openedAt = Stopwatch.GetTimestamp();
        // Sem esperar: é só para o app começar a montar a árvore dele.
        _ = GetReady();
    }

    /// <summary>Quem vê o cursor indo ao lugar errado aperta Esc nesta hora: depois dele, nada mais acontece.</summary>
    private async Task Show(Point point, CancellationToken cancel, bool isBrief = false)
    {
        await willPoint(point, isBrief).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
    }

    private Task<Point?> CenterOf(Handle handle, CancellationToken cancel) =>
        automation.Run(_ => TreeRules.PressPoint(Automation.AreaOf(handle.Element), handle.Visible), AskLimit, cancel);

    /// <summary>Só o mouse sabe clicar duas vezes, ou com o botão direito.</summary>
    private async Task Click(Handle handle, MouseClick click, CancellationToken cancel)
    {
        var center = await CenterOf(handle, cancel).ConfigureAwait(false);
        if (center is { } point) await Show(point, cancel).ConfigureAwait(false);
        ClickCenter(handle, center, click);
    }

    private async Task Click(Point point, MouseClick click, CancellationToken cancel)
    {
        await Show(point, cancel, isBrief: true).ConfigureAwait(false);
        CheckAppAt(point);
        Log.Sink?.Invoke("mãos", "clique pela foto");
        InputEvents.Click(point, click);
    }

    private async Task Drag(Point start, Point end, CancellationToken cancel)
    {
        await Show(start, cancel, isBrief: true).ConfigureAwait(false);
        CheckAppAt(start);
        CheckAppAt(end);
        await InputEvents.Drag(start, end, cancel).ConfigureAwait(false);
    }

    /// <summary>A foto mostra todas as janelas, e a de um app de senhas, ou de um aberto como administrador, pode ter aparecido depois dela.</summary>
    private void CheckAppAt(Point point)
    {
        if (RefuseBlockedAppAt(point) is { } app) RequireAccess(app);
    }

    private AppWindow? RefuseBlockedAppAt(Point point)
    {
        if (Desktop.TopAt(point) is not (not 0 and var window)) return null;
        var app = AppInUse.Identify(window);
        return policy.Blocks(app.Id) ? throw new SecureFieldRefusedException() : app;
    }

    private async Task Press(Handle handle, CancellationToken cancel)
    {
        var center = await CenterOf(handle, cancel).ConfigureAwait(false);
        // A primeira resposta do Chrome sobre um ponto é um palpite; a certa chega enquanto o cursor voa até lá.
        if (handle.IsInPage && center is { } guess) await automation.Run(automation => automation.ElementAt(guess), AskLimit, cancel).ConfigureAwait(false);
        if (center is { } shown) await Show(shown, cancel).ConfigureAwait(false);
        // Numa página, o clique pela Automação pode se perder dizendo que deu certo. O do mouse é o mesmo que o da pessoa.
        if ((handle.IsInPage || PressRules.PrefersMouse(handle.Kind)) && center is { } point && await IsOnTop(handle, point, cancel).ConfigureAwait(false))
        {
            Log.Sink?.Invoke("mãos", "clique com o mouse");
            InputEvents.Click(point);
            return;
        }
        // O mesmo de novo: o clique de antes pode não ter pegado, e o do mouse é o que resta. Coberto por outra janela, segue como antes.
        var isRepeated = lastPressed is { } last && await automation.Run(automation => automation.AreSame(last.Element, handle.Element), AskLimit, cancel).ConfigureAwait(false);
        lastPressed = isRepeated ? null : handle;
        if (isRepeated && center is { } again && CanClick(handle, again))
        {
            Log.Sink?.Invoke("mãos", "clique repetido, com o mouse");
            InputEvents.Click(again);
            return;
        }
        var result = await Act(handle, cancel).ConfigureAwait(false);
        Log.Sink?.Invoke("mãos", $"clique pela Automação: {(result is { } code ? $"0x{code:X8}" : "não sabe")}, página: {handle.IsInPage}");
        switch (result)
        {
            // Sem resposta a tempo, o clique quase sempre valeu, como num botão que abre um aviso. Outro faria tudo duas vezes.
            case Ole.Ok or Automation.TimedOut: return;
            case Automation.NotEnabled: throw new HandsException(Disabled);
            case Automation.NotAvailable: throw new ElementGoneException();
            default: ClickCenter(handle, center); return;
        }
    }

    /// <summary>O resultado do primeiro jeito de clicar que o elemento aceita. null se ele não aceitar nenhum.</summary>
    private async Task<int?> Act(Handle handle, CancellationToken cancel)
    {
        try { return await automation.Run(_ => PressRules.WaysFor(handle.Kind).Select(way => Act(handle.Element, way)).FirstOrDefault(result => result is not null), PressLimit, cancel).ConfigureAwait(false); }
        catch (TimeoutException) { return Automation.TimedOut; }
    }

    private static int? Act(IUIAutomationElement element, int pattern)
    {
        switch (pattern)
        {
            case Pattern.Invoke: return Automation.PatternOf<IUIAutomationInvokePattern>(element, pattern)?.Invoke();
            case Pattern.Toggle: return Automation.PatternOf<IUIAutomationTogglePattern>(element, pattern)?.Toggle();
            case Pattern.SelectionItem: return Automation.PatternOf<IUIAutomationSelectionItemPattern>(element, pattern)?.Select();
            default:
                if (Automation.PatternOf<IUIAutomationExpandCollapsePattern>(element, Pattern.ExpandCollapse) is not { } opener) return null;
                if (opener.CurrentExpandCollapseState(out var state) != Ole.Ok || state == PressRules.NothingToOpen) return null;
                return state == PressRules.IsOpen ? opener.Collapse() : opener.Expand();
        }
    }

    /// <summary>Se é nele mesmo que o mouse vai bater, e não num cabeçalho ou aviso por cima.</summary>
    private async Task<bool> IsOnTop(Handle handle, Point point, CancellationToken cancel)
    {
        for (var attempt = 1; attempt <= HitAttempts; attempt++)
        {
            if (!CanClick(handle, point)) return false;
            // Bater em algo que contém o elemento também serve: nada de outro galho está na frente dele. O que é do próprio
            // Rasante não conta, porque o mouse passa através.
            var isHit = await automation.Run(automation => automation.ElementAt(point) is { } hit
                && (Automation.IsOurs(hit)
                    || automation.IsInside(hit, handle.Element) || automation.IsInside(handle.Element, hit)), AskLimit, cancel).ConfigureAwait(false);
            if (isHit) return true;
            if (attempt < HitAttempts) await Task.Delay(40, cancel).ConfigureAwait(false);
        }
        Log.Sink?.Invoke("mãos", "há algo por cima do elemento");
        return false;
    }

    /// <summary>Se a janela que receberia o clique é a do elemento.</summary>
    private static bool CanClick(Handle handle, Point point) => IsOver(handle.Window, point);

    private static bool IsOver(nint window, Point point) => Desktop.TopAt(point) is not 0 and var top && (top == window || Desktop.ProcessOf(top) == Desktop.ProcessOf(window));

    private static void ClickCenter(Handle handle, Point? center, MouseClick click = MouseClick.Single)
    {
        if (center is not { } point) throw new ElementGoneException();
        if (!CanClick(handle, point)) throw new HandsException(Covered);
        InputEvents.Click(point, click);
    }

    private async Task Fill(AppWindow app, Handle handle, string text, CancellationToken cancel)
    {
        var center = await CenterOf(handle, cancel).ConfigureAwait(false);
        if (center is { } point) await Show(point, cancel).ConfigureAwait(false);
        switch (await automation.Run(_ => handle.Element.SetFocus(), AskLimit, cancel).ConfigureAwait(false))
        {
            case Ole.Ok: break;
            case Automation.NotAvailable: throw new ElementGoneException();
            default: ClickCenter(handle, center); break;
        }
        await RefuseSecureField(cancel, handle).ConfigureAwait(false);
        if (await SetValue(handle, text, cancel).ConfigureAwait(false)) return;
        // Campo que não aceita o valor direto: seleciona tudo e digita por cima, só depois de o foco chegar nele.
        await WaitForFocus(handle, cancel).ConfigureAwait(false);
        foreach (var combo in PressRules.SelectAll(app.Id)) InputEvents.Press(combo);
        if (text == "") InputEvents.Press(new(InputPlan.Backspace));
        else await InputEvents.Type(text, cancel).ConfigureAwait(false);
    }

    private async Task<bool> SetValue(Handle handle, string text, CancellationToken cancel)
    {
        if (await automation.Run(_ => Automation.PatternOf<IUIAutomationValuePattern>(handle.Element, Pattern.Value)?.SetValue(text), AskLimit, cancel).ConfigureAwait(false) != Ole.Ok) return false;
        // O Chrome aceita na hora e só troca o texto um instante depois.
        for (var start = Stopwatch.GetTimestamp(); ; await Task.Delay(15, cancel).ConfigureAwait(false))
        {
            var written = await automation.Run(_ => Automation.PatternOf<IUIAutomationValuePattern>(handle.Element, Pattern.Value) is { } field
                && field.CurrentValue(out var value) == Ole.Ok ? value ?? "" : null, AskLimit, cancel).ConfigureAwait(false);
            if (written is not null && PressRules.IsSameText(written, text)) return true;
            if (Stopwatch.GetElapsedTime(start) > ValueLimit) return false;
        }
    }

    private async Task WaitForFocus(Handle handle, CancellationToken cancel)
    {
        for (var start = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(start) < FocusLimit; await Task.Delay(10, cancel).ConfigureAwait(false))
        {
            var hasFocus = await automation.Run(automation => handle.Element.CurrentHasKeyboardFocus(out var yes) == Ole.Ok && yes != 0
                || automation.Focused is { } focused && automation.IsInside(focused, handle.Element), AskLimit, cancel).ConfigureAwait(false);
            if (hasFocus) return;
        }
        throw new ElementGoneException();
    }

    private async Task RefuseSecureField(CancellationToken cancel, Handle? target = null)
    {
        var isSecure = await automation.Run(automation => automation.IsPasswordFocused || target is not null && Automation.IsPassword(target.Element), AskLimit, cancel).ConfigureAwait(false);
        if (isSecure || Desktop.IsPasswordFocused) throw new SecureFieldRefusedException();
    }
}
