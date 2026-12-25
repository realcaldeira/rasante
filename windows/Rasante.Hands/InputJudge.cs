namespace Rasante.Hands;

internal enum Gesture { None, Tap, Interrupt, Typing }

/// <summary>
/// Entende o que a pessoa fez, evento por evento. Só contas: roda dentro do gancho do Windows, que trava o teclado inteiro
/// enquanto não termina.
/// </summary>
internal sealed class InputJudge
{
    private const uint RightControl = 0xA3, Escape = 0x1B;
    /// <summary>Um esbarrão no mouse não interrompe.</summary>
    private const double DeliberateMove = 120;

    private volatile bool isWatchingMouse;
    private volatile bool hasToForget;
    private double travelled;
    private (int X, int Y)? last;
    private bool isControlDown;
    private bool isTapping;

    /// <summary>Quem muda é a thread da interface; quem lê é a do gancho.</summary>
    public bool IsWatchingMouse
    {
        get => isWatchingMouse;
        set
        {
            hasToForget = true;
            isWatchingMouse = value;
        }
    }

    /// <summary>Um toque é o Ctrl direito sozinho. Com outra tecla ou um clique no meio, é a pessoa usando a tecla para outra coisa.</summary>
    /// <param name="isAnotherHeld">Se há outro modificador apertado. Pergunta-se ao Windows na hora: contar por aqui erraria depois de
    /// uma tela de bloqueio, que engole o soltar das teclas.</param>
    public Gesture Key(uint key, bool isDown, Func<bool> isAnotherHeld)
    {
        if (key == RightControl)
        {
            var isTap = !isDown && isTapping;
            // Uma tecla segurada chega de novo a cada instante. Só a primeira vez começa um toque.
            isTapping = isDown && (isControlDown ? isTapping : !isAnotherHeld());
            isControlDown = isDown;
            return isTap ? Gesture.Tap : Gesture.None;
        }
        if (!isDown) return Gesture.None;
        isTapping = false;
        if (key == Escape) return Gesture.Interrupt;
        return IsSilent(key) ? Gesture.None : Gesture.Typing;
    }

    public Gesture Click()
    {
        isTapping = false;
        return isWatchingMouse ? Gesture.Interrupt : Gesture.None;
    }

    /// <param name="isOurs">Um movimento do próprio Rasante só muda o ponto de partida.</param>
    public Gesture Move(int x, int y, bool isOurs)
    {
        if (hasToForget)
        {
            hasToForget = false;
            travelled = 0;
        }
        var before = last;
        last = (x, y);
        if (isOurs || !isWatchingMouse || before is not var (fromX, fromY)) return Gesture.None;
        travelled += Math.Sqrt(Math.Pow(x - fromX, 2) + Math.Pow(y - fromY, 2));
        if (travelled <= DeliberateMove) return Gesture.None;
        travelled = 0;
        return Gesture.Interrupt;
    }

    /// <summary>Teclas que não escrevem: Shift, Ctrl, Alt e Windows, as travas, e as de volume, música e navegação.</summary>
    private static bool IsSilent(uint key) => key is >= 0x10 and <= 0x12 or 0x14 or 0x5B or 0x5C or 0x90 or 0x91 or >= 0xA0 and <= 0xB7 or InputPlan.NoKey;
}
