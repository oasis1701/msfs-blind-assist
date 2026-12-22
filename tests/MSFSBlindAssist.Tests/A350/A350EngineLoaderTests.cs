using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The A350's display component is closed and lies beside the app: each way there is none to use is a reason in words,
/// never a crash or a half-loaded one.</summary>
public sealed class A350EngineLoaderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "a350loader-" + Guid.NewGuid().ToString("N"));

    public A350EngineLoaderTests() => Directory.CreateDirectory(_folder);

    public void Dispose() { try { Directory.Delete(_folder, true); } catch { } }

    private string Refused() => Assert.Throws<A350EngineException>(() => A350EngineLoader.Load(_folder)).Message;

    [Fact]
    public void No_component_is_the_public_builds_case() => Assert.Equal(A350EngineLoader.Missing, Refused());

    [Fact]
    public void A_file_that_is_no_component_could_not_be_loaded()
    {
        File.WriteAllText(Path.Combine(_folder, A350EngineLoader.FileName), "not an assembly");
        Assert.Equal(A350EngineLoader.Unreadable, Refused());
    }

    // An assembly that names no contract at all, and versions on either side of this build's.
    [Fact]
    public void A_component_of_another_contract_is_refused()
    {
        A350EngineLoader.Check(A350EngineContract.Version);
        foreach (int? version in new int?[] { null, A350EngineContract.Version - 1, A350EngineContract.Version + 1 })
            Assert.Equal(A350EngineLoader.OtherVersion, Assert.Throws<A350EngineException>(() => A350EngineLoader.Check(version)).Message);
    }

    // Stand-ins with the component's shape (LayoutBundlerA350ComponentTests): one that works, one whose own libraries are missing.
    [Fact]
    public void A_component_of_this_contract_loads()
    {
        LayoutBundlerA350ComponentTests.PutComponent(_folder, A350EngineContract.Version);
        Assert.NotNull(A350EngineLoader.Load(_folder));
    }

    [Fact]
    public void A_component_without_its_libraries_could_not_be_loaded()
    {
        LayoutBundlerA350ComponentTests.PutComponent(_folder, A350EngineContract.Version, librariesLoad: false);
        Assert.Equal(A350EngineLoader.Unreadable, Refused());
    }

    [Fact]
    public void The_component_lies_in_its_own_folder_beside_the_app() =>
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "a350-display"), A350EngineLoader.DefaultFolder);
}
