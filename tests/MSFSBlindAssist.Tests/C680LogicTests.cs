using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class C680LogicTests
{
    [Fact]
    public void BreakerLabelsAreUnique()
        => Assert.Equal(C680BreakerTable.Rows.Count, C680BreakerTable.Rows.Select(r => r.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void SilentCachedReadoutsAreExcludedFromTheMonitorManager()
    {
        var vars = new SkywardC680Definition().GetVariables();
        foreach (var key in SkywardC680Definition.SilentCachedReadoutKeys)
            Assert.True(vars[key].ExcludeFromMonitorManager, key + " is cached-silent but would earn a Ctrl+M row");
    }
}
