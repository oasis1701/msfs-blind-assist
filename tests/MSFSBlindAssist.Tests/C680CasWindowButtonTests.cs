using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The Alt+E window's acknowledge buttons (C680-BUGS "Acknowledge a caution or warning from the Alt+E window",
/// 2026-12-11): each presses a glareshield acknowledge button through the panel's own path, so its write is that
/// control's write in <see cref="C680Commands"/> ([C680-1]), and each has its own access key.
/// </summary>
public class C680CasWindowButtonTests
{
    private static char AccessKey(string label) => char.ToUpperInvariant(label[label.IndexOf('&') + 1]);

    private static readonly SkywardC680Definition Def = new();

    [Fact]
    public void EachButtonPressesAGlareshieldMomentaryButtonWithItsOwnWrite()
    {
        var vars = Def.GetVariables();
        foreach (var (_, key) in Def.CasWindowButtons)
        {
            Assert.True(vars.TryGetValue(key, out var def), key);
            Assert.True(def!.IsMomentary && def.RenderAsButton, key);
            foreach (var sim in new[] { C680Sim.Fs2020, C680Sim.Fs2024 })
                Assert.NotEmpty(C680Commands.For(key, 1, sim));
        }
        Assert.Equal(new[] { "C680_MASTER_CAUT_ACK", "C680_MASTER_WARN_ACK" }, Def.CasWindowButtons.Select(b => b.controlKey));
    }

    // Each button is its control's own name, the access key on the word that tells them apart.
    [Fact]
    public void EachButtonIsLabelledWithItsControlsName()
    {
        var vars = Def.GetVariables();
        foreach (var (label, key) in Def.CasWindowButtons)
            Assert.Equal(vars[key].DisplayName, label.Replace("&", ""));
    }

    [Fact]
    public void EachButtonHasItsOwnAccessKey()
    {
        var keys = Def.CasWindowButtons.Select(b => b.label).ToList();
        Assert.All(keys, l => Assert.Equal(1, l.Count(c => c == '&')));
        var letters = keys.Select(AccessKey).ToList();
        Assert.Equal(letters.Count, letters.Distinct().Count());
        Assert.Equal(new[] { 'C', 'W' }, letters);
    }
}
