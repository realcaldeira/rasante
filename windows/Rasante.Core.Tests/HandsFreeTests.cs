using Move = Rasante.Core.PauseDetector.Move;

namespace Rasante.Core.Tests;

public class HandsFreeTests
{
    private readonly ReflexParser parser = new(["Safari", "Notas"]);

    private PauseDetector Detector() => new(heard => parser.NeededPause(heard));

    /// <summary>Alguém falou até o instante zero, e o reconhecedor já entregou tudo.</summary>
    private PauseDetector AfterSaying(Heard said)
    {
        var pause = Detector();
        pause.Voice(TimeSpan.Zero);
        Assert.Equal(Move.Settle, pause.Next(PauseDetector.SettlingPause));
        pause.DidSettle(said, PauseDetector.SettlingPause);
        return pause;
    }

    [Fact] public void TheTextIsReadBeforeTheShortestCommandIsHandedOver()
    {
        var pause = Detector();
        pause.Voice(TimeSpan.Zero);
        Assert.Null(pause.Next(Milliseconds(140)));
        Assert.Equal(Move.Settle, pause.Next(Milliseconds(150)));
        pause.DidSettle(new("abre as Notas"), Milliseconds(150));
        Assert.Equal(Move.MayHaveEnded, pause.Next(Milliseconds(190)));
        Assert.Null(pause.Next(Milliseconds(199)));
        Assert.Equal(Move.Finish, pause.Next(Milliseconds(200)));
    }

    /// <summary>Meio segundo de voz com esse texto e, depois, silêncio até a frase acabar de algum jeito.</summary>
    private static List<Move> Moves(PauseDetector pause, string text, TimeSpan start)
    {
        var moves = new List<Move>();
        for (var time = 0; time <= 500; time += 20) pause.Voice(start + Milliseconds(time));
        for (var time = 520; time <= 2000; time += 20)
        {
            if (pause.Next(start + Milliseconds(time)) is not { } move) continue;
            moves.Add(move);
            if (move == Move.Settle) pause.DidSettle(new(text), start + Milliseconds(time));
            if (move is not (Move.Settle or Move.MayHaveEnded)) break;
        }
        return moves;
    }

    [Theory]
    [InlineData("abre o Safari", 200)]
    [InlineData("rola para baixo", 200)]
    [InlineData("salva", 300)]
    [InlineData("clica em Salvar", 500)]
    [InlineData("sim", 500)]
    [InlineData("abre o", 1000)]
    [InlineData("clica", 1000)]
    [InlineData("escreve um email para a", 1000)]
    [InlineData("escreve um email para a Ana", 600)]
    [InlineData("digita bom dia", 800)]
    [InlineData("abre o Safari e rola para baixo", 200)]
    [InlineData("escreve no recado que eu vou", 600)]
    [InlineData("preenche tudo e rola para baixo", 200)]
    [InlineData("abre o Safari e digita bom dia", 800)]
    public void WaitsOnlyAsLongAsTheWordsNeed(string text, int milliseconds)
    {
        var pause = AfterSaying(new(text));
        Assert.NotEqual(Move.Finish, pause.Next(Milliseconds(milliseconds - 1)));
        Assert.Equal(Move.Finish, pause.Next(Milliseconds(milliseconds)));
    }

    /// <summary>"Salvar" pode ser só o começo de "Salvar como", e com dois iguais quem decide é o modelo.</summary>
    [Theory]
    [InlineData(new[] { "Salvar", "Cancelar" }, 200)]
    [InlineData(new[] { "Salvar", "Salvar como…" }, 500)]
    [InlineData(new[] { "Salvar", "Salvar" }, 500)]
    [InlineData(new[] { "Cancelar" }, 500)]
    [InlineData(new string[0], 500)]
    public void ClickingTheOnlyMatchOnTheScreenBarelyWaits(string[] labels, int milliseconds) =>
        Assert.Equal(Milliseconds(milliseconds), parser.NeededPause(new("clica em salvar"), labels));

    /// <summary>"Abre as notas e…": um dos dois ouviu que vinha mais. "Para" sozinho continua imediato.</summary>
    public static readonly TheoryData<Heard, int> Halfway = new()
    {
        { TwoReadings("Abre as notas e", 0.97, "Abre as notas", 0.82), 600 }, { TwoReadings("Abre as notas", 0.8, "Abre as notas e.", 0.7), 600 },
        { TwoReadings("Abre as notas.", 0.97, "Abre as notas", 0.82), 200 }, { TwoReadings("Para", 0.99, "Para.", 0.6), 200 },
    };

    [Theory, MemberData(nameof(Halfway))]
    public void WaitsForTheRestWhenEitherReadingStopsHalfway(Heard said, int milliseconds) => Assert.Equal(Milliseconds(milliseconds), parser.NeededPause(said));

    /// <summary>Quem fala com pausas pede mais tempo, mas "para" continua imediato.</summary>
    [Fact] public void ACalmerPaceWaitsMoreExceptToStop()
    {
        var paces = Enum.GetValues<Pace>();
        Assert.Equal([Milliseconds(200), Milliseconds(500), Milliseconds(900)], paces.Select(pace => parser.NeededPause(new("abre o Safari"), pace)!.Value));
        Assert.All(paces, pace => Assert.Equal(Milliseconds(200), parser.NeededPause(new("para"), pace)));
        Assert.Null(parser.NeededPause(TwoReadings("you", 0.74, "", 0), Pace.Calm));
    }

    [Fact] public void EitherReadingMayBeTheOneOnTheScreen() =>
        Assert.Equal(Milliseconds(200), parser.NeededPause(TwoReadings("Clica em celular.", 0.87, "Clica em salvar", 0.71), ["Salvar"]));

    /// <summary>O pedido ao modelo sai assim que o texto fecha, antes de se saber se a frase acabou.</summary>
    [Fact] public void PointsOutOnceThatTheSentenceMayHaveEnded()
    {
        var pause = AfterSaying(new("escreve um email para a Ana"));
        Assert.Equal(Move.MayHaveEnded, pause.Next(PauseDetector.SettlingPause));
        Assert.Null(pause.Next(PauseDetector.SettlingPause + Milliseconds(20)));
        pause.Voice(Seconds(1));
        Assert.Equal(Move.Settle, pause.Next(Seconds(1) + PauseDetector.SettlingPause));
        pause.DidSettle(new("escreve um email para a Ana dizendo que eu vou"), Seconds(1) + PauseDetector.SettlingPause);
        Assert.Equal(Move.MayHaveEnded, pause.Next(Seconds(1) + PauseDetector.SettlingPause));
    }

    /// <summary>Um pedido já foi feito: a palavra solta que veio depois não é barulho, e a frase precisa de um fim.</summary>
    [Fact] public void ASentenceWithADoneOrderIsNeverNoise()
    {
        Assert.Null(parser.NeededPause(TwoReadings("clica", 0.6, "", 0)));
        Assert.Equal(Milliseconds(600), parser.NeededPause(TwoReadings("rola para baixo e clica", 0.6, "", 0)));
    }

    /// <summary>O nome do campo no fim fecha a frase. O valor no fim ainda pode continuar: "com João… Souza".</summary>
    [Theory]
    [InlineData("coloca Ana no nome", 200)]
    [InlineData("preenche o nome com Ana", 500)]
    [InlineData("coloca Ana no apelido", 600)]
    [InlineData("escolhe retirar", 500)]
    [InlineData("escolhe retirar na loja", 200)]
    public void AFormAnswerWaitsOnlyWhileItCanGoOn(string text, int milliseconds) =>
        Assert.Equal(Milliseconds(milliseconds), parser.NeededPause(new(text), ["Nome", "Retirar na loja"]));

    [Theory]
    [InlineData("Parei.", 0.67, "Parei", 0.6)]
    [InlineData("Parece", 0.7, "Paras.", 0.7)]
    [InlineData("Pra.", 0.78, "", 0)]
    [InlineData("Par", 0.3, "Parei", 0.4)]
    [InlineData("Paris.", 0.98, "", 0)]
    [InlineData("Para parei", 0.78, "", 0)]
    [InlineData("Para par", 0.3, "Parasi", 0.2)]
    public void WhileWorkingWhatSoundsLikeStopIsHeardAtOnce(string sentence, double sureness, string dictation, double certainty)
    {
        var said = TwoReadings(sentence, sureness, dictation, certainty);
        Assert.Equal(Milliseconds(200), parser.NeededPause(said, Pace.Calm, moment: Moment.Working));
        Assert.NotEqual(Milliseconds(200), parser.NeededPause(said, Pace.Quick, moment: Moment.Idle));
    }

    [Theory]
    [InlineData("Ah para")]
    [InlineData("A para")]
    [InlineData("Para ir")]
    [InlineData("Parães")]
    [InlineData("Ai, para")]
    [InlineData("Para já")]
    [InlineData("Parei, parei")]
    [InlineData("Para, para, para")]
    public void AStopWithALittleWordIsStillAStop(string said) => Assert.True(HandsFree.SoundsLikeStop(new(said)));

    [Theory]
    [InlineData("Para a")]
    [InlineData("Para o")]
    [InlineData("Pra o")]
    [InlineData("Para no")]
    [InlineData("Para ir ao mercado")]
    [InlineData("Vai para")]
    [InlineData("Ana para")]
    [InlineData("Para a Ana")]
    [InlineData("Parece que acabou")]
    [InlineData("Pra Ana")]
    [InlineData("Paraná")]
    [InlineData("Para baixo")]
    [InlineData("Paris e Londres")]
    [InlineData("Pronto")]
    [InlineData("")]
    public void OtherWordsAreNotAStop(string said) => Assert.False(HandsFree.SoundsLikeStop(new(said)));

    [Theory]
    [InlineData("Пара.", "Parange")]
    [InlineData("Парась.", "Parâne")]
    [InlineData("Параді.", "Pararí")]
    [InlineData("Паре паре.", "Paraparé")]
    [InlineData("P.", "Pari")]
    [InlineData("Parase.", "Pareze")]
    [InlineData("Пара.", "")]
    [InlineData("Пари.", "Bari")]
    [InlineData("Парай.", "")]
    [InlineData("Пару, пара.", "")]
    [InlineData("Париж.", "")]
    [InlineData("Паражь.", "")]
    [InlineData("Param.", "")]
    [InlineData("Shave", "Chegam")]
    [InlineData("Bye.", "Pana")]
    [InlineData("Pada, para.", "")]
    [InlineData("Пада.", "")]
    public void WhatTheseEarsWriteForAStop(string sentence, string dictation) => Assert.True(HandsFree.SoundsLikeStop(TwoReadings(sentence, 0.5, dictation, 0.5)));

    [Fact] public void WhileAskedEvenABlurredWordIsHeard()
    {
        var blurred = TwoReadings("Menu.", 0.45, "Melo", 0.3);
        Assert.Equal(Milliseconds(500), parser.NeededPause(blurred, Pace.Quick, moment: Moment.Asking));
        Assert.Null(parser.NeededPause(blurred, Pace.Quick, moment: Moment.Working));
        Assert.Null(parser.NeededPause(blurred, Pace.Quick, moment: Moment.Idle));
        Assert.Null(parser.NeededPause(TwoReadings("", 0, "", 0), Pace.Quick, moment: Moment.Asking));
    }

    [Fact] public void NeverEndsWhileThereIsStillVoice()
    {
        var pause = AfterSaying(new("abre as Notas"));
        pause.Voice(Milliseconds(200));
        Assert.Null(pause.Next(Milliseconds(340)));
        Assert.NotEqual(Move.Finish, pause.Next(Milliseconds(390)));
    }

    [Fact] public void VoiceDuringTheShortPauseStartsItOver()
    {
        var pause = Detector();
        pause.Voice(TimeSpan.Zero);
        Assert.Equal(Move.Settle, pause.Next(PauseDetector.SettlingPause));
        pause.Voice(Milliseconds(220));
        pause.DidSettle(new("abre as Notas"), PauseDetector.SettlingPause);
        Assert.Null(pause.Next(Milliseconds(230)));
        Assert.Equal(Move.Settle, pause.Next(Milliseconds(220) + PauseDetector.SettlingPause));
    }

    /// <summary>Com o computador ocupado, o texto da primeira pausa pode chegar depois de a segunda começar. Ele não tem o fim da frase.</summary>
    [Fact] public void ALateTextDoesNotCutTheSentence()
    {
        var pause = Detector();
        pause.Voice(TimeSpan.Zero);
        Assert.Equal(Move.Settle, pause.Next(Milliseconds(200)));
        pause.Voice(Milliseconds(300));
        Assert.Equal(Move.Settle, pause.Next(Milliseconds(500)));
        pause.DidSettle(new("abre o Safari"), Milliseconds(200));
        Assert.Null(pause.Next(Milliseconds(520)));
        pause.DidSettle(new("abre o Safari e procura voos"), Milliseconds(500));
        Assert.Equal(new Heard("abre o Safari e procura voos"), pause.Heard);
    }

    /// <summary>Quem aperta Esc no meio não quer nem o começo nem o resto da frase.</summary>
    [Fact] public void AForgottenSentenceEndsWithoutBeingDelivered()
    {
        var pause = Detector();
        var moves = new List<Move>();
        pause.Voice(TimeSpan.Zero);
        pause.Forget();
        pause.Voice(Milliseconds(100));
        for (var time = 120; time <= 1000; time += 20)
        {
            if (pause.Next(Milliseconds(time)) is not { } move) continue;
            moves.Add(move);
            if (move == Move.Settle) pause.DidSettle(new("apaga esse email"), Milliseconds(time));
            if (move is Move.Discard or Move.Finish) break;
        }
        Assert.Equal([Move.Settle, Move.Discard], moves);
    }

    /// <summary>O som voltou no meio de "não salva": o que sobra, sozinho, diz o contrário.</summary>
    [Fact] public void ASentenceAlreadyUnderWayWhenTheSoundCameIsNotDelivered()
    {
        var pause = Detector();
        pause.SoundBegan(Seconds(10));
        Assert.Equal([Move.Settle, Move.LostStart], Moves(pause, "salva", Milliseconds(10_100)));
        Assert.True(pause.IsDropped);
        pause.Reset();
        Assert.Equal(Move.Finish, Moves(pause, "salva", Seconds(12))[^1]);
    }

    [Fact] public void ASentenceAfterAMomentOfSoundIsWhole()
    {
        var pause = Detector();
        pause.SoundBegan(Seconds(10));
        Assert.Equal(Move.Finish, Moves(pause, "salva", Milliseconds(10_600))[^1]);
    }

    /// <summary>Uma batida enquanto o microfone abre não é motivo para pedir que você repita.</summary>
    [Fact] public void NoiseWhenTheSoundComesIsStillJustNoise()
    {
        var pause = new PauseDetector(_ => null);
        pause.SoundBegan(TimeSpan.Zero);
        Assert.Equal(Move.Discard, Moves(pause, "", Milliseconds(100))[^1]);
    }

    [Fact] public void ForgettingInSilenceDoesNotTouchTheNextSentence()
    {
        var pause = Detector();
        pause.Forget();
        pause.Voice(TimeSpan.Zero);
        Assert.Equal(Move.Settle, pause.Next(Milliseconds(200)));
        pause.DidSettle(new("abre o Safari"), Milliseconds(200));
        Assert.Equal(Move.Finish, pause.Next(Milliseconds(200)));
    }

    /// <summary>Batidas na mesa e chiados: um reconhecedor inventa palavras, o outro quase sempre fica calado.</summary>
    public static readonly TheoryData<Heard> Noises =
    [
        TwoReadings("", 0, "", 0), TwoReadings("you", 0.74, "", 0), TwoReadings("Thank you.", 0.40, "", 0), TwoReadings("Sim.", 0.46, "", 0),
        TwoReadings("Thank you.", 0.38, "Sim", 0.44),
    ];

    [Theory, MemberData(nameof(Noises))]
    public void ANoiseIsThrownAwayEvenWhenItLooksLikeAWord(Heard noise)
    {
        var pause = AfterSaying(noise);
        Assert.Null(pause.Next(Milliseconds(799)));
        Assert.Equal(Move.Discard, pause.Next(Milliseconds(800)));
    }

    public static readonly TheoryData<Heard, int> Quiet = new()
    {
        { TwoReadings("Bar.", 0.28, "Para", 0.25), 200 }, { TwoReadings("Relatório.", 0.5, "relatório", 0.5), 600 }, { TwoReadings("Ana Paula", 0.4, "Ana Paola", 0.7), 600 },
        { TwoReadings("Respondi esse e-mail dizendo que eu vou.", 0.4, "", 0), 600 },
    };

    [Theory, MemberData(nameof(Quiet))]
    public void QuietOrUnsureSpeechStillCounts(Heard said, int milliseconds) => Assert.Equal(Move.Finish, AfterSaying(said).Next(Milliseconds(milliseconds)));

    /// <summary>Ouve o mesmo volume por um tempo e diz se o último pedaço foi tomado por voz.</summary>
    private static bool Hears(VoiceMeter meter, double decibels, int milliseconds)
    {
        var isVoice = false;
        for (var slice = 0; slice < milliseconds / 20; slice++) isVoice = meter.IsVoice(decibels, Milliseconds(20));
        return isVoice;
    }

    [Fact] public void VoiceStandsOutFromTheRoomNoise()
    {
        VoiceMeter quiet = new(), noisy = new();
        Assert.False(Hears(quiet, -75, 5000));
        Assert.False(Hears(quiet, -60, 200));
        Assert.True(Hears(quiet, -35, 200));
        Assert.False(Hears(noisy, -45, 5000));
        Assert.False(Hears(noisy, -42, 200));
        Assert.True(Hears(noisy, -25, 200));
    }

    /// <summary>A primeira voz não pode passar por ruído da sala: era assim que o primeiro comando se perdia.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void HearsTheFirstWordEvenIfNothingCameBefore(int silenceBefore)
    {
        var meter = new VoiceMeter();
        Hears(meter, -160, silenceBefore);
        Assert.True(Hears(meter, -30, 200));
    }

    /// <summary>Falando baixo, as sílabas fracas do meio pareciam silêncio e cortavam a frase.</summary>
    [Fact] public void AWeakSyllableContinuesTheSentenceButDoesNotStartOne()
    {
        var meter = new VoiceMeter();
        Hears(meter, -75, 2000);
        Assert.False(Hears(meter, -57, 200));
        Assert.True(Hears(meter, -40, 200));
        Assert.True(Hears(meter, -57, 200));
        Hears(meter, -75, 600);
        Assert.False(Hears(meter, -57, 200));
    }

    [Fact] public void AKeyClickIsNotVoice()
    {
        var meter = new VoiceMeter();
        Hears(meter, -70, 1000);
        for (var click = 0; click < 20; click++)
        {
            Assert.False(Hears(meter, -30, 60));
            Assert.False(Hears(meter, -70, 100));
        }
    }

    /// <summary>Um minuto de fala: sílabas fortes com quedas curtas entre elas.</summary>
    [Fact] public void ALongSentenceDoesNotBecomeTheRoomNoise()
    {
        var meter = new VoiceMeter();
        Hears(meter, -70, 2000);
        for (var syllable = 0; syllable < 120; syllable++)
        {
            Assert.True(Hears(meter, -30, 440));
            Hears(meter, -50, 60);
        }
    }

    public static readonly TheoryData<Heard, bool> Answers = new()
    {
        { TwoReadings("Sim.", 0.53, "Sim", 0.98), true }, { TwoReadings("", 0, "Sim", 0.89), true }, { new("sim, pode fazer"), true }, { new("pode sim"), true },
        { TwoReadings("Não.", 0.49, "Te amo", 0.69), false }, { TwoReadings("Castela", 0.35, "Cancela", 0.85), false }, { new("não faz"), false }, { new("para"), false },
    };

    [Theory, MemberData(nameof(Answers))]
    public void UnderstandsASpokenAnswer(Heard said, bool expected) => Assert.Equal(expected, HandsFree.SpokenAnswer(said));

    /// <summary>
    /// Nem conversa na sala nem barulho podem valer como confirmação. E "pode fazer" é o que sobra de "não pode fazer" quando o
    /// reconhecedor perde o "não".
    /// </summary>
    public static readonly TheoryData<Heard> NotAnswers =
    [
        new Heard("pode"), new Heard("pode fazer"), TwoReadings("Eu podia fazer.", 0.49, "Pode fazer", 0.51), TwoReadings("confirma.", 0.75, "Confirma", 0.03),
        new Heard("sim, mas amanhã a gente vê"), new Heard("pode ser que chova"), new Heard("abre o Safari"), new Heard(""),
        TwoReadings("Thank you.", 0.38, "Sim", 0.44), TwoReadings("Sim.", 0.46, "", 0), TwoReadings("Assim.", 0.8, "Sim", 0.9),
        TwoReadings("Sim, mas amanhã a gente vê.", 0.9, "Sim", 0.9),
    ];

    [Theory, MemberData(nameof(NotAnswers))]
    public void AnythingElseIsNotAnAnswer(Heard said) => Assert.Null(HandsFree.SpokenAnswer(said));

    private const string MaySend = "Posso clicar em “Enviar”?";

    public static readonly TheoryData<Heard> Agreements =
    [
        new Heard("Sim, pode enviar"), new Heard("Sim. Pode enviar."), new Heard("sim, envia"), new Heard("sim, pode clicar em enviar"), new Heard("claro que sim"), new Heard("sim, pode clicar"),
        TwoReadings("Sim pode enviar", 0.98, "Sim, pode envia.", 0.6),
    ];

    [Theory, MemberData(nameof(Agreements))]
    public void TheAnswerMayRepeatTheQuestion(Heard said) => Assert.True(HandsFree.SpokenAnswer(said, MaySend));

    public static readonly TheoryData<Heard> Repetitions =
    [
        new Heard("pode enviar"), new Heard("envia"), new Heard("sim, apaga"), new Heard("acho que sim"), new Heard("que sim"), new Heard("assim pode enviar"), new Heard("sim, mas envia amanhã"), new Heard("sim, não envia"),
        TwoReadings("Sim, pode enviar", 0.5, "", 0), TwoReadings("Sim, pode enviar", 0.9, "Pode enviar", 0.9),
    ];

    [Theory, MemberData(nameof(Repetitions))]
    public void TheRestOfTheQuestionAloneIsNotAnAnswer(Heard said) => Assert.Null(HandsFree.SpokenAnswer(said, MaySend));

    [Fact] public void TheMarkOnTheScreenIsNotPartOfTheAnswer()
    {
        const string question = "Posso clicar em “Excluir”? É o que marquei na tela.";
        Assert.All(["sim", "sim, pode", "sim, exclui", "sim, pode clicar em excluir"], yes => Assert.True(HandsFree.SpokenAnswer(new(yes), question)));
        Assert.All(["marquei", "é o que marquei", "na tela", "sim, na tela", "sim, marquei"], other => Assert.Null(HandsFree.SpokenAnswer(new(other), question)));
    }

    [Theory]
    [InlineData("Sim. Para!", "Posso clicar em “Transferir para Ana Lima”?")]
    [InlineData("sim, parar", "Posso clicar em “Enviar para todos”?")]
    [InlineData("sim, para para", "Posso clicar em “Enviar para todos”?")]
    [InlineData("sim, para tudo", "Posso clicar em “Transferir tudo para Ana”?")]
    [InlineData("sim, espera", "Posso digitar “Espera a Ana chegar”?")]
    [InlineData("sim, cancela", "Posso clicar em “Cancelar assinatura”?")]
    [InlineData("sim, espera a Ana", "Posso digitar “Espera a Ana chegar”?")]
    [InlineData("sim, chega", "Posso digitar “Chega amanhã”?")]
    [InlineData("sim, deixa", "Posso clicar em “Deixar para depois”?")]
    [InlineData("sim, depois", "Posso clicar em “Deixar para depois”?")]
    [InlineData("sim, amanhã", "Posso digitar “Amanhã eu chego”?")]
    [InlineData("sim, mais tarde", "Posso clicar em “Lembrar mais tarde”?")]
    public void AChangeOfMindIsNeverPartOfTheYes(string said, string question)
    {
        Assert.Null(HandsFree.SpokenAnswer(new(said), question));
        Assert.True(HandsFree.SpokenAnswer(new("sim, pode"), question));
    }

    [Theory]
    [InlineData("sim, salva", "Posso clicar em “Não salvar”?")]
    [InlineData("sim, salvar", "Posso clicar em “Não salvar”?")]
    [InlineData("sim, pode salvar", "Posso clicar em “Não salvar”?")]
    [InlineData("sim, salva", "Posso clicar em “Sair sem salvar”?")]
    [InlineData("sim, pode salvar", "Posso clicar em “Continuar sem salvar”?")]
    [InlineData("sim, salva as mudanças", "Posso clicar em “Fechar sem salvar as mudanças”?")]
    public void TheOppositeOfWhatWasAskedIsNotAYes(string said, string question)
    {
        Assert.Null(HandsFree.SpokenAnswer(new(said), question));
        Assert.True(HandsFree.SpokenAnswer(new("sim, pode"), question));
    }

    [Theory]
    [InlineData("posso clicar em sim excluir tudo", "Posso clicar em “Sim, excluir tudo”?")]
    [InlineData("clicar em sim", "Posso clicar em “Sim, excluir tudo”?")]
    [InlineData("posso clicar em sim", "Posso clicar em “Sim”? A tela diz: “Tem certeza que quer excluir a conta?”")]
    [InlineData("a conta sim", "Posso clicar em “Sim”? A tela diz: “Tem certeza que quer excluir a conta?”")]
    public void ReadingTheQuestionAloudIsNotAYes(string said, string question) => Assert.Null(HandsFree.SpokenAnswer(new(said), question));

    [Theory]
    [InlineData("sim, Paulo", "Posso clicar em “Enviar para Paula Lima”?")]
    [InlineData("sim, transferir Carlos", "Posso clicar em “Transferir Carla”?")]
    [InlineData("sim, 1500", "Posso clicar em “Transferir 15000”?")]
    [InlineData("sim, transferir 1500", "Posso clicar em “Transferir 15000”?")]
    [InlineData("sim, pagar conta 12349", "Posso clicar em “Pagar conta 12345”?")]
    [InlineData("sim, enviar Bruno", "Posso clicar em “Enviar para Ana e Bruno”?")]
    public void AnotherNameOrNumberIsNotAYes(string said, string question) => Assert.Null(HandsFree.SpokenAnswer(new(said), question));

    [Theory]
    [InlineData("sim, enviei", "Posso clicar em “Enviar”?")]
    [InlineData("sim, apagou", "Posso clicar em “Apagar”?")]
    [InlineData("sim, conversei com Ana", "Posso clicar em “Excluir conversa com Ana”?")]
    [InlineData("sim, a entrega", "Posso clicar em “Finalizar pedido”? A tela diz: “Entrega em 2 dias na rua das Flores”")]
    [InlineData("sim, exclui os itens", "Posso clicar em “Continuar”? A tela diz: “Excluir os itens selecionados”")]
    [InlineData("sim, já está lá", "Posso preencher “Observação” com “Cliente”, no lugar do texto que já está lá?")]
    [InlineData("isso sim", "Para isso eu preciso ver a tela. Posso? Uma foto dela vai para a IA só em pedidos assim.")]
    [InlineData("eu sim", "Para isso eu preciso ver a tela. Posso? Uma foto dela vai para a IA só em pedidos assim.")]
    public void TalkWithWordsOfTheQuestionIsNotAYes(string said, string question) => Assert.Null(HandsFree.SpokenAnswer(new(said), question));

    [Theory]
    [InlineData("sim, pode enviar", "Posso clicar em “Enviar”?")]
    [InlineData("sim, envia", "Posso clicar em “Enviar para todos”?")]
    [InlineData("sim, pode clicar em enviar", "Posso clicar em “Enviar para todos”?")]
    [InlineData("sim, pode clicar", "Posso clicar em “Não salvar”?")]
    [InlineData("sim, sair", "Posso clicar em “Sair sem salvar”?")]
    [InlineData("sim, sai sem salvar", "Posso clicar em “Sair sem salvar”?")]
    [InlineData("sim, excluir tudo", "Posso clicar em “Sim, excluir tudo”?")]
    [InlineData("sim, transfere", "Posso clicar em “Transferir para Ana”?")]
    [InlineData("sim, exclui a conta", "Posso clicar em “Excluir a conta”?")]
    [InlineData("sim, preenche", "Posso preencher “Valor” com “100”, no lugar do texto que já está lá?")]
    [InlineData("sim, continua", "Já foram 12 cliques seguidos. Posso continuar?")]
    [InlineData("sim, clica", "Você quis dizer clicar em “Bruno Reis” no Loja?")]
    [InlineData("sim, executa", "Executar “Fechar o dia”? 1. abrir Mail")]
    [InlineData("sim, pode fechar o dia", "Executar “Fechar o dia”? 1. abrir Mail")]
    [InlineData("envia sim", "Posso clicar em “Enviar”?")]
    [InlineData("pode enviar, sim", "Posso clicar em “Enviar”?")]
    public void TheActionMayBeRepeated(string said, string question) => Assert.True(HandsFree.SpokenAnswer(new(said), question));

    [Fact] public void ANameWithANoNeverCountsAsAYes()
    {
        Assert.Null(HandsFree.SpokenAnswer(new("sim, não enviar"), "Posso clicar em “Não enviar”?"));
        Assert.Null(HandsFree.SpokenAnswer(new("sim, pode enviar")));
    }

    [Fact] public void TheModelCanIgnoreWhatWasNotForTheComputer() => Assert.Equal([Ignore], new PlanParser().Feed("{\"do\":\"ignore\"}\n"));
}
