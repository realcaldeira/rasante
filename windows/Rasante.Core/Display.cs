namespace Rasante.Core;

/// <summary>Heard: o que está sendo ouvido. Working: o que foi ouvido e, na última linha, o que está sendo feito. Done: acabou.</summary>
public enum CaptionKind { Heard, Working, Done }

/// <summary>Onde a conversa aparece. No app, é a janelinha. Tudo é chamado na thread da interface.</summary>
public interface IDisplay
{
    bool IsAsking { get; }
    bool IsTyping { get; }
    void Show(string text, TimeSpan? hidingAfter);
    /// <summary>O que vai sendo ouvido e feito. Dá para desligar, ao contrário dos avisos.</summary>
    void Caption(string text, CaptionKind kind, TimeSpan? hidingAfter);
    Task<bool> Ask(string question);
    void AnswerQuestion(bool isAccepted);
    void RepeatQuestion(string question) { }
    /// <summary>O sinal de que uma foto da tela foi para o modelo. Aparece sempre.</summary>
    void Flash() { }
    /// <summary>O que se estava esperando aconteceu, e a pessoa pode estar longe da tela.</summary>
    void Alert(string text) => Show(text, TimeSpan.FromSeconds(20));
    /// <summary>O que está sendo vigiado agora. Vazio quando não há nada.</summary>
    void Watching(IReadOnlyList<string> goals) { }
    /// <summary>Começou outro pedido, ou outro passo: o que for marcado agora toma o lugar do que estava.</summary>
    void TurnPage() { }
}
