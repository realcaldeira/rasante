using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Rasante.Core;
using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>
/// O que a pessoa faz no teclado e no mouse, em qualquer app, sem contar os eventos que o próprio Rasante cria. Os avisos
/// chegam na thread de quem chamou Start, se ela tiver um laço de mensagens, como a da interface; senão, em outra.
/// </summary>
public sealed unsafe class UserInput : IDisposable
{
    /// <summary>De quanto em quanto tempo confere se os ganchos continuam vivos.</summary>
    private const uint CheckInterval = 5000;
    private const uint Missed = 3000;
    private const int KeyUpBit = 1;

    // O Windows chama uma função solta, sem objeto: só um por vez.
    private static UserInput? current;

    private readonly InputJudge judge = new();
    private readonly object gate = new();
    private SynchronizationContext? context;
    private Thread? thread;
    private uint threadId;
    private nint keyboard, mouse;
    private uint lastSeen;

    /// <summary>Um toque no Ctrl direito sozinho.</summary>
    public event Action? OnTap;
    /// <summary>Esc, sempre. Um clique ou o mouse andando, só com IsWatchingMouse.</summary>
    public event Action? OnInterrupt;
    public event Action? OnTyping;
    /// <summary>Onde a pessoa clicou, com qualquer botão, em pixels de verdade.</summary>
    public event Action<Point>? OnClick;

    /// <summary>Só enquanto o Rasante mexe no computador a mão da pessoa no mouse o interrompe.</summary>
    public bool IsWatchingMouse
    {
        get => judge.IsWatchingMouse;
        set => judge.IsWatchingMouse = value;
    }

    public void Start()
    {
        lock (gate)
        {
            if (thread is not null) return;
            context = SynchronizationContext.Current;
            current = this;
            thread = new(Watch) { IsBackground = true, Name = "Rasante: teclado e mouse", Priority = ThreadPriority.Highest };
            ManualResetEventSlim isReady = new();
            thread.Start(isReady);
            isReady.Wait();
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (thread is null) return;
            Native.PostThreadMessageW(threadId, Native.QuitMessage, 0, 0);
            thread.Join(TimeSpan.FromSeconds(1));
            thread = null;
            Interlocked.CompareExchange(ref current, null, this);
        }
    }

    private void Watch(object? isReady)
    {
        using PhysicalPixels pixels = new();
        threadId = Native.GetCurrentThreadId();
        // GetMessage só volta quando chega mensagem. O relógio traz uma a cada CheckInterval, e os ganchos rodam dentro dele.
        Native.SetTimer(0, 0, CheckInterval, 0);
        Hook();
        ((ManualResetEventSlim)isReady!).Set();
        while (Native.GetMessageW(out var message, 0, 0, 0) > 0)
            if (message.Message == Native.TimerMessage && IsDeaf()) Hook();
        Unhook();
    }

    private void Hook()
    {
        Unhook();
        var module = Native.GetModuleHandleW(0);
        keyboard = Native.SetWindowsHookExW(Native.KeyboardHook, &OnKey, module, 0);
        mouse = Native.SetWindowsHookExW(Native.MouseHook, &OnMouse, module, 0);
        lastSeen = (uint)Environment.TickCount;
        if (keyboard == 0 || mouse == 0) Log.Sink?.Invoke("teclado", "o Windows não aceitou o gancho");
    }

    private void Unhook()
    {
        if (keyboard != 0) Native.UnhookWindowsHookEx(keyboard);
        if (mouse != 0) Native.UnhookWindowsHookEx(mouse);
        keyboard = mouse = 0;
    }

    /// <summary>O Windows desliga sem avisar um gancho que demorou a responder, como quando o computador volta de uma suspensão.</summary>
    private bool IsDeaf()
    {
        LASTINPUTINFO info = new() { Size = (uint)sizeof(LASTINPUTINFO) };
        // A conta dá a volta em 49 dias, e por isso compara a diferença com sinal.
        return Native.GetLastInputInfo(ref info) != 0 && (int)(info.Time - lastSeen) > Missed;
    }

    [UnmanagedCallersOnly]
    private static nint OnKey(int code, nuint message, nint data)
    {
        if (code >= 0 && current is { } input)
        {
            var key = (KBDLLHOOKSTRUCT*)data;
            input.lastSeen = key->Time;
            // As mensagens de soltar são as ímpares: 0x101 e 0x105.
            if (key->ExtraInfo != InputPlan.Mark) input.Tell(input.judge.Key(key->Key, ((uint)message & KeyUpBit) == 0, IsAnotherHeld));
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    [UnmanagedCallersOnly]
    private static nint OnMouse(int code, nuint message, nint data)
    {
        if (code >= 0 && current is { } input)
        {
            var mouse = (MSLLHOOKSTRUCT*)data;
            input.lastSeen = mouse->Time;
            var isOurs = mouse->ExtraInfo == InputPlan.Mark;
            if (message == 0x200) input.Tell(input.judge.Move(mouse->Point.X, mouse->Point.Y, isOurs));
            else if (message is 0x201 or 0x204 && !isOurs)
            {
                Point point = new(mouse->Point.X, mouse->Point.Y);
                input.Post(() => input.OnClick?.Invoke(point));
                input.Tell(input.judge.Click());
            }
        }
        return Native.CallNextHookEx(0, code, message, data);
    }

    private static readonly Func<bool> IsAnotherHeld = () =>
        InputPlan.AllModifiers.Any(key => key != 0xA3 && Native.GetAsyncKeyState(key) < 0);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Tell(Gesture gesture)
    {
        if (gesture != Gesture.None) Post(() => (gesture switch { Gesture.Tap => OnTap, Gesture.Interrupt => OnInterrupt, _ => OnTyping })?.Invoke());
    }

    /// <summary>Quem ouve pode demorar. Aqui dentro o teclado inteiro está esperando.</summary>
    private void Post(Action tell)
    {
        // Um erro que saísse daqui para o Windows derrubaria o app.
        try
        {
            if (context is null) ThreadPool.UnsafeQueueUserWorkItem(_ => Raise(tell), null);
            else context.Post(_ => Raise(tell), null);
        }
        catch (Exception) { }
    }

    private static void Raise(Action tell)
    {
        try { tell(); }
        catch (Exception error) { Log.Sink?.Invoke("teclado", $"quem ouvia falhou: {error.GetType().Name}"); }
    }
}
