namespace Rasante.Core.Tests;

public class SoundsTests
{
    private static readonly string[] Labels = ["Salvar", "Settings", "Slack", "Workflows", "Checkout", "Retirar na loja", "Marina Castro", "Backup", "Histórico"];

    private static Snapshot Screen(string role = "button", bool isSecure = false) =>
        new("a", "A", elements: [.. Labels.Select((label, index) => new ScreenElement(index + 1, role, label, IsSecure: isSecure))]);

    [Theory]
    [InlineData("Settings", "Clica em sete Gis.", "Clica em Things")]
    [InlineData("Slack", "Abriu o Sac.", "Abre o Sac")]
    [InlineData("Workflows", "Clica em Lov of Flows.")]
    [InlineData("Checkout", "Clica em check-out")]
    [InlineData("Marina Castro", "Clica em bar da Castro")]
    [InlineData("Backup", "Clique em Bacum.")]
    public void FindsTheNameThatWasMisheard(string label, params string[] heard) => Assert.Equal(label, Screen().SoundingLike(heard).FirstOrDefault()?.Label);

    [Fact] public void TheSameNameTakesOnlyOnePlace()
    {
        string[] labels = ["Tiago Gomes", "Settings", "Tiago Gomes", "Tiago Gomez", "Settings", "Tiago Lomes", "Tiago Gomes", "Tiago Gomes"];
        Snapshot screen = new("a", "A", elements: [.. labels.Select((label, index) => new ScreenElement(index + 1, "button", label))]);
        string[] near = [.. screen.SoundingLike(["Clica em Tiago Comes"]).Select(item => item.Label)];
        Assert.Equal(near.Distinct(), near);
        Assert.Contains("Tiago Gomez", near);
    }

    [Fact] public void StaysQuietWhenTheNameIsThere() => Assert.Empty(Screen().SoundingLike(["Clica em Salvar"]));

    [Theory]
    [InlineData("Marca a Marina Castro como urgente")]
    [InlineData("Abre o Histórico do cliente")]
    [InlineData("Clica em Retirar na loja agora")]
    public void StaysQuietWhenTheWholeNameWasSaidInsideALongerOrder(string said) => Assert.Empty(Screen().SoundingLike([said]));

    [Fact] public void TheNameInPiecesStillGetsTheHint() => Assert.Equal("Retirar na loja", Screen().SoundingLike(["Clica em retirar na outra loja"]).FirstOrDefault()?.Label);

    [Fact] public void StaysQuietWhenNothingSoundsLikeIt()
    {
        Assert.Empty(Screen().SoundingLike(["Clica em pinguim amarelo"]));
        Assert.Empty(Screen().SoundingLike(["qual é a previsão do tempo"]));
    }

    [Fact] public void LeavesOutWhatCannotBePressed()
    {
        Assert.Empty(Screen(role: "text").SoundingLike(["Clica em sete Gis."]));
        Assert.Empty(Screen(isSecure: true).SoundingLike(["Clica em sete Gis."]));
    }

    [Fact] public void OnlyTheFirstLookOfARequestCarriesTheHint()
    {
        Assert.Equal("Settings", new BrainRequest("Clica em sete Gis.", Screen(), []).Soundalikes().FirstOrDefault()?.Label);
        Assert.Empty(new BrainRequest("Clica em sete Gis.", Screen(), ["abrir Mail"]).Soundalikes());
        Assert.Empty(new BrainRequest("Clica em sete Gis.", Screen(), [], screens: 1).Soundalikes());
    }

    [Fact] public void TheHintAndItsRuleGoTogether()
    {
        static string Sent(string said)
        {
            using var message = ClaudeBrain.UrlRequest(new(said, Screen(), []), new Credential.ApiKey("chave"));
            return new StreamReader(message.Content!.ReadAsStream()).ReadToEnd();
        }
        Assert.Equal(5, Sent("Clica em sete Gis.").Split("sounds_like").Length);
        Assert.DoesNotContain("sounds_like", Sent("Clica em Salvar"));
    }
}
