using Rasante.Hands.Interop;

namespace Rasante.Hands;

/// <summary>Onde rodam todas as leituras e cliques pela Automação de Interface.</summary>
internal sealed class AutomationThread() : TimedWorker<Automation>("Rasante: tela", () => new(),
    // Os elementos são usados por mais de uma thread, e numa thread de interface o Windows os prenderia a ela.
    thread => thread.SetApartmentState(ApartmentState.MTA),
    run =>
    {
        // Tudo que a leitura devolve vem na medida da thread que pediu.
        using PhysicalPixels pixels = new();
        run();
    });
