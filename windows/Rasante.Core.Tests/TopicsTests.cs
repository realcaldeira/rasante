namespace Rasante.Core.Tests;

public class TopicsTests
{
    private static readonly Snapshot Card = new("local.loja", "Loja", elements:
    [
        new(1, "text", "Rita Moura"), new(2, "radio", "Normal", "checked"), new(3, "radio", "Urgente", "unchecked"), new(4, "field", "Observação"), new(5, "button", "Salvar"), new(6, "button", "Voltar"),
    ]);

    private static bool LeavesTheSave(string said, string? other = null, PendingQuestion? pending = null, string[]? later = null) =>
        new BrainRequest(said, Card, [], otherReading: other, later: later, pending: pending).Leaves(Card.Elements[4]);

    [Theory]
    [InlineData("Anota na observação que ela é cliente nova")]
    [InlineData("Anota na observação que ela continua doente")]
    [InlineData("Anota na observação que a loja fecha às seis")]
    [InlineData("Anota na observação que ela mandou o contrato")]
    [InlineData("Anota na observação que o pedido foi enviado")]
    [InlineData("Anota na observação que ela vai para Recife")]
    [InlineData("Anota na observação que ela chega amanhã na loja")]
    [InlineData("anota ligar para ela na observação")]
    [InlineData("escreve um recado para Ana no campo observação")]
    [InlineData("coloca ligar para ele no recado")]
    [InlineData("muda o prazo para sexta no pedido")]
    [InlineData("Anota na observação que ela faz um tratamento")]
    [InlineData("Anota na observação que ela toca piano")]
    [InlineData("Deixa ela como urgente porque ela vai para o hospital")]
    [InlineData("Deixa ela como urgente, ela mandou mensagem")]
    [InlineData("Põe urgente, o contrato fecha hoje")]
    [InlineData("a Rita passa para urgente")]
    [InlineData("abre a ficha que ela mandou e marca urgente")]
    [InlineData("anota que terminei")]
    [InlineData("Prefiro buscar no balcão")]
    [InlineData("Deixa ela como urgente")]
    [InlineData("Escreve no recado que vou fechar a conta amanhã")]
    [InlineData("Coloca na observação: ela prefere que mandem por e-mail")]
    [InlineData("Põe na observação dela que o cartão foi cancelado e que vai adicionar outro")]
    [InlineData("Muda a cidade para Recife porque ela está lá até março")]
    [InlineData("anota aí que ele segue esperando a peça")]
    [InlineData("escreve que a próxima consulta é terça")]
    [InlineData("marca como urgente, ele vai lançar o livro na sexta")]
    [InlineData("deixa normal, já mandei o boleto")]
    [InlineData("coloca o telefone novo que ela enviou ontem")]
    [InlineData("põe a Maria no lugar do Pedro, o Pedro fechou a loja")]
    [InlineData("escreve na observação que o cliente conclui a obra em maio")]
    [InlineData("marca urgente porque a entrega chega na sexta")]
    [InlineData("coloca urgente e avisa que vai para a manutenção")]
    [InlineData("escolhe a balança azul")]
    [InlineData("põe doze na comanda")]
    [InlineData("põe urgente, a loja fecha")]
    [InlineData("faz ela ficar como urgente")]
    [InlineData("muda o estoque para dez")]
    [InlineData("muda a observação para apertado")]
    public void WhatIsToldIsNotAnOrderToSave(string said) => Assert.True(LeavesTheSave(said));

    [Theory]
    [InlineData("Anota na observação que ela é cliente nova e salva")]
    [InlineData("Anota na observação que ela é cliente nova. Salva.")]
    [InlineData("Anota na observação que ela é cliente nova e deixa salvo")]
    [InlineData("Anota na observação que ela é cliente nova, salva e volta")]
    [InlineData("quero que você salve")]
    [InlineData("eu quero que você abra a ficha e salve")]
    [InlineData("pode salvar")]
    [InlineData("não esquece de salvar")]
    [InlineData("preenche o nome e não esquece de gravar")]
    [InlineData("põe urgente e já salva")]
    [InlineData("escolhe a cor que combina e vai para a próxima")]
    [InlineData("ela é urgente, pode salvar")]
    [InlineData("terminei, salva")]
    [InlineData("o recado, manda para ela")]
    [InlineData("escolhe camisa branca e já vai para o pagamento")]
    [InlineData("escolhe camisa branca e me leva até o pagamento")]
    [InlineData("a próxima")]
    [InlineData("abre a próxima etapa")]
    [InlineData("marca urgente salvando no fim")]
    [InlineData("dá para salvar?")]
    [InlineData("você pode salvar?")]
    [InlineData("salva")]
    [InlineData("vai para a próxima")]
    [InlineData("agora salva para mim")]
    [InlineData("por favor salva")]
    [InlineData("coloca Recife na cidade e confirma")]
    [InlineData("anota que ela mudou de endereço e grava")]
    [InlineData("marca como urgente, salva e fecha")]
    [InlineData("manda isso")]
    [InlineData("troca para normal e aplica")]
    [InlineData("quando terminar de preencher, salva")]
    [InlineData("deixa ela como urgente. Agora salva.")]
    [InlineData("queria que salvasse")]
    [InlineData("é só salvar")]
    [InlineData("falta só salvar")]
    [InlineData("vamos salvar")]
    [InlineData("tem como salvar?")]
    [InlineData("deixa urgente e vai no salvar")]
    [InlineData("tudo certo, pode seguir")]
    [InlineData("aperta o último botão")]
    [InlineData("anota que ela ligou, depois salva")]
    public void AnOrderToSaveIsHeardAnywhereInTheRequest(string said) => Assert.False(LeavesTheSave(said));

    [Fact] public void WhatForbidsOrAsksMayComeFromOutsideTheSentence()
    {
        Assert.True(LeavesTheSave("põe urgente e salva", later: ["não, não salva ainda"]));
        Assert.True(LeavesTheSave("põe urgente e salva", other: "põe urgente e não salva"));
        Assert.False(LeavesTheSave("a segunda", pending: new("marca a Rita e salva", "Qual das duas?")));
        Assert.True(LeavesTheSave("a segunda", pending: new("marca a Rita", "Qual das duas?")));
    }
}
