namespace MSFSBlindAssist.Tests.A350;

// [A350-9] The A350's display component runs inside the app and needs none of the app's protection switched off: .NET 9+ marks x64
// apps CET-compatible by default (a hardware-checked shadow stack), and the app stays so. A component that needed CETCompat false
// would weaken every pilot's app for one aircraft.
public class A350AppProtectionTests
{
    [Fact]
    public void The_app_project_leaves_cet_on()
    {
        var csproj = System.Xml.Linq.XDocument.Load(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "MSFSBlindAssist.csproj"));
        var off = csproj.Descendants().FirstOrDefault(e => e.Name.LocalName == "CETCompat"
            && string.Equals(e.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase));
        Assert.Null(off?.ToString());
    }

    // The goal itself, on the app: the built exe carries the protection bit (the PE debug directory's ExDllCharacteristics entry,
    // type 20, bit 0x1 CET_COMPAT), whatever sets it (the SDK default, a props file, an imported target). A missing exe FAILS,
    // never skips: the app's ProjectReference copies it beside this assembly in every configuration the suite builds, so a missing
    // one means this guard is not running, and a skip would pass in silence (final review 2026-11-20, M4).
    [Fact]
    public void The_built_app_exe_carries_the_cet_bit()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "MSFSBlindAssist.exe");
        Assert.True(File.Exists(exe), $"MSFSBlindAssist.exe is not beside the test assembly ({AppContext.BaseDirectory}): "
            + "the app's ProjectReference should copy it there, and without it the protection bit cannot be checked.");
        using var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(exe),
            System.Reflection.PortableExecutable.PEStreamOptions.PrefetchEntireImage);
        var entry = pe.ReadDebugDirectory().FirstOrDefault(e => (int)e.Type == 20);
        Assert.True(entry.DataSize >= 4, $"{exe} has no ExDllCharacteristics debug entry: it is not CET-compatible.");
        var bits = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(
            pe.GetEntireImage().GetContent(entry.DataPointer, 4).AsSpan());
        Assert.True((bits & 0x1) != 0, $"{exe}: ExDllCharacteristics 0x{bits:x} lacks CET_COMPAT (0x1).");
    }
}
