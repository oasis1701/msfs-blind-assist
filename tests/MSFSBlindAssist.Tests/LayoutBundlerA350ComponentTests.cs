// The A350's display component is closed, so no test here has the real one: each builds a small stand-in assembly with the
// component's own shape (the contract attribute, one factory) and bundles that (UPD-11).

using System.Reflection;
using System.Reflection.Emit;
using LayoutBundle;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests;

public sealed class LayoutBundlerA350ComponentTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "a350bundle-" + Guid.NewGuid().ToString("N"));
    private string Store => Path.Combine(_root, "store");
    private string Out => Path.Combine(_root, "out");

    public LayoutBundlerA350ComponentTests() => Directory.CreateDirectory(Store);

    // A component that was loaded stays loaded, so its file cannot be deleted while the tests run.
    public void Dispose() { try { Directory.Delete(_root, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }

    /// <summary>A component in <paramref name="folder"/>: <paramref name="contract"/> on its assembly (none when null), its factory's
    /// CheckLibraries throwing unless <paramref name="librariesLoad"/>, its Create answering nothing.</summary>
    internal static void PutComponent(string folder, int? contract, bool librariesLoad = true)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("Component" + Guid.NewGuid().ToString("N")), typeof(object).Assembly);
        if (contract is { } version)
            assembly.SetCustomAttribute(new CustomAttributeBuilder(typeof(A350EngineContractAttribute).GetConstructor(new[] { typeof(int) })!, new object[] { version }));
        var type = assembly.DefineDynamicModule("Component").DefineType("Factory", TypeAttributes.Public | TypeAttributes.Class, typeof(object),
            new[] { typeof(IA350DisplayEngineFactory) });
        foreach (var method in typeof(IA350DisplayEngineFactory).GetMethods())
        {
            var il = type.DefineMethod(method.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig | MethodAttributes.NewSlot,
                method.ReturnType, method.GetParameters().Select(p => p.ParameterType).ToArray()).GetILGenerator();
            if (method.Name == nameof(IA350DisplayEngineFactory.CheckLibraries) && !librariesLoad)
            {
                il.Emit(OpCodes.Newobj, typeof(DllNotFoundException).GetConstructor(Type.EmptyTypes)!);
                il.Emit(OpCodes.Throw);
                continue;
            }
            if (method.ReturnType != typeof(void)) il.Emit(OpCodes.Ldnull);
            il.Emit(OpCodes.Ret);
        }
        type.CreateType();
        Directory.CreateDirectory(folder);
        assembly.Save(Path.Combine(folder, A350EngineLoader.FileName));
    }

    private string Folder => A350ComponentBundler.FolderIn(Store);

    [Fact]
    public void The_component_and_its_libraries_are_copied()
    {
        PutComponent(Folder, A350EngineContract.Version);
        File.WriteAllText(Path.Combine(Folder, "library.dll"), "x");
        File.WriteAllText(Path.Combine(Folder, "notes.txt"), "x");

        var result = A350ComponentBundler.Bundle(Store, Out);

        Assert.True(result.Ok, string.Join("\n", result.Lines));
        Assert.Equal(new[] { A350EngineLoader.FileName, "library.dll" }, Directory.GetFiles(Out).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal));
        Assert.Equal(new[] { "a350-display/1: the A350 display component loads, 2 files" }, result.Lines);
    }

    [Fact]
    public void A_store_without_the_component_fails()
    {
        var result = A350ComponentBundler.Bundle(Store, Out);
        Assert.False(result.Ok);
        Assert.Contains("the store has no A350 display component", Assert.Single(result.Lines));
        Assert.False(Directory.Exists(Out));
    }

    // One stored for another contract is another folder: this build does not take it.
    [Fact]
    public void A_component_for_another_contract_alone_fails()
    {
        PutComponent(Path.Combine(Store, A350EngineLoader.FolderName, (A350EngineContract.Version + 1).ToString()), A350EngineContract.Version + 1);
        Assert.False(A350ComponentBundler.Bundle(Store, Out).Ok);
    }

    public static TheoryData<int?, bool, string> Unusable => new()
    {
        { null, true, A350EngineLoader.OtherVersion },
        { A350EngineContract.Version + 1, true, A350EngineLoader.OtherVersion },   // in the wrong folder
        { A350EngineContract.Version, false, A350EngineLoader.Unreadable },        // a library missing beside it
    };

    [Theory]
    [MemberData(nameof(Unusable))]
    public void A_component_that_does_not_load_fails_and_nothing_is_copied(int? contract, bool librariesLoad, string reason)
    {
        PutComponent(Folder, contract, librariesLoad);
        var result = A350ComponentBundler.Bundle(Store, Out);
        Assert.False(result.Ok);
        Assert.Contains(reason, Assert.Single(result.Lines));
        Assert.False(Directory.Exists(Out));
    }

    [Theory]
    [InlineData("release.yml")]
    [InlineData("preview.yml")]
    public void The_workflow_bundles_the_component_where_the_app_looks_before_the_zip(string workflow)
    {
        string[] lines = File.ReadAllLines(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), ".github", "workflows", workflow));
        int bundle = Array.FindIndex(lines, l => l.Contains("tools/LayoutBundle/LayoutBundle.csproj") && l.Contains("-- --a350-display layout-store "));
        int zip = Array.FindIndex(lines, l => l.Contains("Compress-Archive"));
        Assert.True(bundle >= 0, $"{workflow} no longer bundles the A350's display component: its ZIP would ship without the A350's displays (UPD-11).");
        Assert.True(bundle < zip, $"{workflow} bundles the A350's display component after its ZIP is made (UPD-11).");
        Assert.EndsWith(@"net10.0-windows\" + A350EngineLoader.FolderName, lines[bundle].TrimEnd());
    }
}
