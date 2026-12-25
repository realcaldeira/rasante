using static Rasante.Core.KeyCombo.Modifier;

namespace Rasante.Core.Tests;

public class KeyComboTests
{
    /// <summary>"cmd" é como o modelo às vezes escapa. Aqui ele vale como Ctrl.</summary>
    [Theory]
    [InlineData("ctrl+shift+d")]
    [InlineData("shift+ctrl+d")]
    [InlineData("Control + Shift + D")]
    [InlineData("cmd+shift+d")]
    [InlineData("Command + Shift + D")]
    [InlineData("⌘+⇧+d")]
    public void ReadsTheSameShortcutHoweverItIsWritten(string text) => Assert.Equal(new KeyCombo(0x44, Control | Shift), KeyCombo.Parse(text));

    [Fact] public void EnterAndReturnAreTheSameKey()
    {
        Assert.Equal(new KeyCombo(0x0D), KeyCombo.Parse("enter"));
        Assert.Equal(KeyCombo.Parse("return"), KeyCombo.Parse("enter"));
        Assert.Equal(new KeyCombo(0x1B), KeyCombo.Parse("esc"));
        Assert.Equal(KeyCombo.Parse("escape"), KeyCombo.Parse("esc"));
    }

    /// <summary>"+" também é o que separa as teclas.</summary>
    [Fact] public void ReadsTheZoomShortcuts()
    {
        Assert.Equal(new KeyCombo(0xBD, Control), KeyCombo.Parse("ctrl+-"));
        Assert.Equal(new KeyCombo(0xBB, Control), KeyCombo.Parse("ctrl+="));
        Assert.Equal(new KeyCombo(0xBB, Control | Shift), KeyCombo.Parse("ctrl++"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ctrl")]
    [InlineData("ctrl+")]
    [InlineData("ctrl+banana")]
    [InlineData("a+b")]
    public void RefusesWhatIsNotAShortcut(string text) => Assert.Null(KeyCombo.Parse(text));

    [Theory]
    [InlineData("alt+f4", 0x73, Alt)]
    [InlineData("option+tab", 0x09, Alt)]
    [InlineData("win+e", 0x45, KeyCombo.Modifier.Windows)]
    [InlineData("windows+d", 0x44, KeyCombo.Modifier.Windows)]
    [InlineData("ctrl+end", 0x23, Control)]
    [InlineData("ctrl+1", 0x31, Control)]
    [InlineData("ctrl+,", 0xBC, Control)]
    [InlineData("pagedown", 0x22, None)]
    [InlineData("f12", 0x7B, None)]
    public void ReadsTheKeysOfWindows(string text, int keyCode, KeyCombo.Modifier modifiers) => Assert.Equal(new KeyCombo((ushort)keyCode, modifiers), KeyCombo.Parse(text));

    /// <summary>No Mac, "delete" apaga para trás. No Windows, é a Delete, que no Explorador joga o arquivo na Lixeira.</summary>
    [Fact] public void DeleteAndBackspaceAreDifferentKeys()
    {
        Assert.Equal(new KeyCombo(0x2E), KeyCombo.Parse("delete"));
        Assert.Equal(new KeyCombo(0x08), KeyCombo.Parse("backspace"));
    }
}
