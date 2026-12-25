namespace Rasante.App;

public enum MicrophoneStatus
{
    Opening, Hearing,
    /// <summary>Nenhum conectado. A escuta começa sozinha quando um aparecer.</summary>
    Missing,
    /// <summary>Aberto mais de uma vez, sem mandar som.</summary>
    Silent,
}

/// <summary>Como está a escuta, em palavras. É o que dizem os Ajustes, a etiqueta do topo e a dica da bandeja.</summary>
/// <param name="Download">Quanto já baixou do reconhecimento de voz, de 0 a 1. null quando não está baixando.</param>
/// <param name="DownloadProblem">Por que não baixou.</param>
public readonly record struct ListeningState(bool IsOn, MicrophoneStatus? Microphone = null, bool IsMicrophoneDenied = false,
    double? Download = null, string? DownloadProblem = null)
{
    private bool IsVoiceReady => Download is null && DownloadProblem is null;

    /// <summary>Ligado, com som e com permissão: dá para falar.</summary>
    public bool IsHearing => IsOn && IsVoiceReady && !IsMicrophoneDenied && Microphone == MicrophoneStatus.Hearing;

    public string Headline => this switch
    {
        { IsOn: false } => Tr("Desligado", "Off"),
        { IsMicrophoneDenied: true } => Tr("Falta uma permissão", "Permission needed"),
        { DownloadProblem: not null } => Tr("Falta baixar a voz", "Speech download needed"),
        { Download: not null } => Tr("Preparando", "Getting ready"),
        { Microphone: MicrophoneStatus.Hearing } => Tr("Ouvindo", "Listening"),
        { Microphone: MicrophoneStatus.Missing } => Tr("Sem microfone", "No microphone"),
        { Microphone: MicrophoneStatus.Silent } => Tr("Microfone sem som", "Microphone is silent"),
        _ => Tr("Abrindo o microfone", "Opening the microphone"),
    };

    public string Advice => this switch
    {
        { IsOn: false } => Tr("Ligue para controlar o PC falando.", "Turn it on to control your PC by voice."),
        { IsMicrophoneDenied: true } => Tr("Libere o microfone aqui embaixo.", "Allow the microphone below."),
        { DownloadProblem: not null } => Tr("Confira a internet e tente de novo aqui embaixo.", "Check your internet and try again below."),
        { Download: not null } => Tr("Só na primeira vez: são cerca de 800 MB.", "Only this first time: it's about 670 MB."),
        { Microphone: MicrophoneStatus.Hearing } => Tr("Vá falando. A água se mexe com a sua voz.", "Just talk. The water moves with your voice."),
        { Microphone: MicrophoneStatus.Missing } => Tr("Ligue o fone e eu começo sozinho.", "Turn on your headset and I'll start on my own."),
        { Microphone: MicrophoneStatus.Silent } => Tr("Desligue e ligue o fone.", "Turn your headset off and on."),
        _ => Tr("Leva um instante com fone Bluetooth.", "This takes a moment with Bluetooth headsets."),
    };

    /// <summary>A dica do ícone na bandeja.</summary>
    /// <param name="goals">O que está sendo vigiado na tela. Se for comprido, é ele que é cortado, e não o resto.</param>
    public string Tip(IReadOnlyList<string> goals)
    {
        string start = $"Rasante: {Headline}.", end = Tr($" Clique para {(IsOn ? "desligar" : "ligar")} a escuta.", $" Click to turn listening {(IsOn ? "off" : "on")}."), watching = Tr(" De olho: ", " Watching: ");
        if (goals.Count == 0) return start + end;
        var eye = string.Join("; ", goals);
        var room = LongestTip - start.Length - end.Length - watching.Length - 1;
        if (eye.Length > room)
        {
            // Um emoji são duas letras para o Windows, e a metade dele vira um quadradinho.
            var most = room - 1 - (char.IsHighSurrogate(eye[room - 2]) ? 1 : 0);
            eye = eye[..most].TrimEnd() + "…";
        }
        return $"{start}{watching}{eye}.{end}";
    }

    /// <summary>O que cabe numa dica da bandeja.</summary>
    public const int LongestTip = 127;

    /// <summary>Arredonda para baixo: 100% só quando acabou.</summary>
    public static string DownloadLine(double share) => Tr("Baixando o reconhecimento de voz", "Downloading speech recognition") + $"… {(int)(Math.Clamp(share, 0, 1) * 100)}%";
}
