namespace Rasante.Core;

internal enum OwnData { Name, Other }

internal static class OwnDataRequests
{
    private const int Reach = 3;
    private const string ClauseEnds = ",.;:!?";
    private static readonly HashSet<string> Owned = ["meu", "minha", "meus", "minhas"];
    private static readonly HashSet<string> Names = ["nome", "sobrenome"];
    private static readonly HashSet<string> Others =
        ["email", "mail", "telefone", "celular", "whatsapp", "endereco", "cpf", "cnpj", "rg", "cep", "nascimento", "aniversario", "idade"];
    private static readonly HashSet<string> Writing =
    [
        "assina", "assine", "bota", "bote", "coloca", "coloque", "completa", "complete", "digita", "digite", "escreve", "escreva", "informa", "informe", "insere", "insira", "poe", "ponha", "preenche", "preencha", "usa", "use",
    ];

    public static OwnData? AskedOwnData(this BrainRequest request)
    {
        string[] spoken = [request.Utterance, .. request.Later];
        string[][] clauses = [.. spoken.SelectMany(text => text.Split([.. ClauseEnds])).Select(Words)];
        if (request.Pending is null && !clauses.Any(said => said.Any(Writing.Contains))) return null;
        string[] asked =
        [
            .. clauses.SelectMany(said => Enumerable.Range(0, said.Length).Where(place => Owned.Contains(said[place]))
                .Select(place => said.Skip(place + 1).Take(Reach).FirstOrDefault(word => Names.Contains(word) || Others.Contains(word)))).OfType<string>(),
        ];
        return asked.Length == 0 ? null : asked.Any(Names.Contains) ? OwnData.Name : OwnData.Other;
    }
}
