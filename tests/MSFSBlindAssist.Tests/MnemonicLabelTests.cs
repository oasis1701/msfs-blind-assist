using MSFSBlindAssist.Forms;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// <see cref="MnemonicLabel.Spoken"/>: a value-dialog button's name and read-back without its mnemonic, so the
/// screen reader says the shortcut once ("Alt+U") and never the bracketed letter as well.
/// </summary>
public class MnemonicLabelTests
{
    [Theory]
    [InlineData("AT (&U)", "AT")]
    [InlineData("AT (&U): On", "AT: On")]
    [InlineData("&Level change", "Level change")]
    [InlineData("Level c&hange", "Level change")]
    [InlineData("No mnemonic", "No mnemonic")]
    [InlineData("", "")]
    public void Drops_the_mnemonic(string text, string expected)
        => Assert.Equal(expected, MnemonicLabel.Spoken(text));
}
