namespace Rasante.Core;

internal enum OwnData { Name, Other }

internal static class OwnDataRequests
{
    private const int Reach = 3;
    private const string ClauseEnds = ",.;:!?";
    private static readonly Worded Owned = new(["meu", "minha", "meus", "minhas"], ["my"]);
    private static readonly Worded Names = new(["nome", "sobrenome"], ["name", "surname"]);
    private static readonly Worded Others = new(
        ["email", "mail", "telefone", "celular", "whatsapp", "endereco", "cpf", "cnpj", "rg", "cep", "nascimento", "aniversario", "idade"],
        ["email", "mail", "phone", "telephone", "cell", "cellphone", "mobile", "whatsapp", "address", "zip", "passport", "birthday", "birthdate", "birth", "age", "ssn"]);
    private static readonly Worded Writing = new(
    [
        "assina", "assine", "bota", "bote", "coloca", "coloque", "completa", "complete", "digita", "digite", "escreve", "escreva", "informa", "informe", "insere", "insira", "poe", "ponha", "preenche", "preencha", "usa", "use",
    ],
    [
        "put", "enter", "write", "type", "fill", "complete", "sign", "insert", "add", "use", "set",
    ]);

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
