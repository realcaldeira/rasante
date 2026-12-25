namespace Rasante.Core;

/// <summary>
/// Decide quando abrir, fechar ou reabrir o microfone. Só a troca de aparelho conta: um fone Bluetooth muda de formato ao
/// ser aberto, e reabrir a cada mudança dessas nunca termina.
/// </summary>
public sealed class MicrophoneWatch
{
    public enum Move
    {
        Open,
        /// <summary>Abrir mais uma vez o que ficou mudo, sem alarde: isso já foi avisado.</summary>
        Retry,
        /// <summary>Não há microfone.</summary>
        Close,
        /// <summary>Está aberto, mas não manda som nem depois de reabrir.</summary>
        GiveUp,
    }

    private const int MaxTries = 3;
    /// <summary>Um fone Bluetooth leva até uns segundos para mandar o primeiro som.</summary>
    private static readonly TimeSpan OpeningLimit = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan SilenceLimit = TimeSpan.FromSeconds(2);
    /// <summary>Uma ligação no celular emudece o fone por minutos. Quando ela acaba, a escuta volta sozinha.</summary>
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

    /// <summary>Falso até a primeira consulta: ainda não saber é diferente de não haver microfone.</summary>
    private bool isKnown;
    private string? device;
    private bool isOpen;
    private bool isHearing;
    private int tries;
    private TimeSpan lastSign;

    /// <summary>O microfone padrão do computador agora, ou null quando não há nenhum.</summary>
    public Move? Connected(string? current, TimeSpan time)
    {
        if (isKnown && current == device) return null;
        isKnown = true;
        device = current;
        tries = 0;
        isOpen = false;
        if (device is null) return Move.Close;
        Open(time);
        return Move.Open;
    }

    public void Sound(TimeSpan time)
    {
        isHearing = true;
        tries = 1;
        lastSign = time;
    }

    public Move? Next(TimeSpan time)
    {
        if (device is null) return null;
        var quiet = time - lastSign;
        if (!isOpen)
        {
            if (quiet < RetryInterval) return null;
            Open(time);
            return Move.Retry;
        }
        if (quiet <= (isHearing ? SilenceLimit : OpeningLimit)) return null;
        if (tries < MaxTries)
        {
            Open(time);
            return Move.Open;
        }
        isOpen = false;
        lastSign = time;
        return Move.GiveUp;
    }

    private void Open(TimeSpan time)
    {
        tries++;
        isOpen = true;
        isHearing = false;
        lastSign = time;
    }
}
