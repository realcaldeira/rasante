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
        { IsOn: false } => "Desligado",
        { IsMicrophoneDenied: true } => "Falta uma permissão",
        { DownloadProblem: not null } => "Falta baixar a voz",
        { Download: not null } => "Preparando",
        { Microphone: MicrophoneStatus.Hearing } => "Ouvindo",
        { Microphone: MicrophoneStatus.Missing } => "Sem microfone",
        { Microphone: MicrophoneStatus.Silent } => "Microfone sem som",
        _ => "Abrindo o microfone",
    };

    public string Advice => this switch
    {
        { IsOn: false } => "Ligue para controlar o PC falando.",
        { IsMicrophoneDenied: true } => "Libere o microfone aqui embaixo.",
        { DownloadProblem: not null } => "Confira a internet e tente de novo aqui embaixo.",
        { Download: not null } => "Só na primeira vez: são cerca de 800 MB.",
        { Microphone: MicrophoneStatus.Hearing } => "Vá falando. A água se mexe com a sua voz.",
        { Microphone: MicrophoneStatus.Missing } => "Ligue o fone e eu começo sozinho.",
        { Microphone: MicrophoneStatus.Silent } => "Desligue e ligue o fone.",
        _ => "Leva um instante com fone Bluetooth.",
    };

    /// <summary>A dica do ícone na bandeja.</summary>
    /// <param name="goals">O que está sendo vigiado na tela. Se for comprido, é ele que é cortado, e não o resto.</param>
    public string Tip(IReadOnlyList<string> goals)
    {
        string start = $"Rasante: {Headline}.", end = $" Clique para {(IsOn ? "desligar" : "ligar")} a escuta.";
        if (goals.Count == 0) return start + end;
        var eye = string.Join("; ", goals);
        var room = LongestTip - start.Length - end.Length - " De olho: .".Length;
        if (eye.Length > room)
        {
            // Um emoji são duas letras para o Windows, e a metade dele vira um quadradinho.
            var most = room - 1 - (char.IsHighSurrogate(eye[room - 2]) ? 1 : 0);
            eye = eye[..most].TrimEnd() + "…";
        }
        return $"{start} De olho: {eye}.{end}";
    }

    /// <summary>O que cabe numa dica da bandeja.</summary>
    public const int LongestTip = 127;

    /// <summary>Arredonda para baixo: 100% só quando acabou.</summary>
    public static string DownloadLine(double share) => $"Baixando o reconhecimento de voz… {(int)(Math.Clamp(share, 0, 1) * 100)}%";
}
