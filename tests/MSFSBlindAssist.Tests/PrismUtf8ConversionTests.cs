using MSFSBlindAssist.Accessibility;
using Prismatoid;
using PrismError = Prismatoid.NativeInterop.PrismError;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// Prism v0.17.3 (Prismatoid 0.4.0) bundles simdutf 9.0.0, whose AVX-512 kernel fails valid text when it converts
/// UTF-8 to UTF-16, which every Windows reader backend does before speaking or brailling. Measured 2026-11-29 on a
/// Ryzen 9 9950X3D: GSX's menu ("Additional Services ▶ 9.") came back "Invalid UTF-8", NVDA refused it and Windows
/// speech spoke it. <see cref="PrismScreenReaderBackends"/> has simdutf use its AVX2 kernel instead.
/// </summary>
public class PrismUtf8ConversionTests
{
    [Fact]
    public void Text_the_AVX512_kernel_refused_reaches_the_reader()
    {
        // Sets simdutf's kernel before Prism's first conversion in this process, as the app does.
        _ = new PrismScreenReaderBackends();

        // SAPI's speak-to-memory makes the same conversion as the NVDA backend, then renders into memory: nothing is
        // heard. Only "Invalid UTF-8" fails the test; a PC with no Windows voice has nothing to convert through.
        using var context = new PrismContext();
        IPrismBackend sapi;
        try { sapi = context.CreateBackend(PrismBackendId.Sapi); }
        catch (PrismException) { return; }
        using (sapi)
        {
            // Measured failing before the fix: a three-byte character at an odd UTF-16 position.
            foreach (string text in new[]
            {
                "a▶", "Additional Services ▶ 9. Customize this Parking position",
                "Fuel Truck is on its way — Requested", "a↑", "▶▶",
            })
            {
                PrismError? error = null;
                try { foreach (var _ in sapi.SpeakToMemory(text)) { } }
                catch (PrismException ex) { error = ex.Error; }
                Assert.True(error != PrismError.PRISM_ERROR_INVALID_UTF8, $"\"{text}\" was refused as invalid UTF-8");
            }
        }
    }

    [Theory]
    [InlineData(true, null, "haswell")]
    [InlineData(true, "", "haswell")]
    [InlineData(false, null, null)]       // no AVX2: forcing that kernel would crash on an illegal instruction
    [InlineData(true, "fallback", null)]  // the PC's own choice is kept
    public void The_AVX2_kernel_is_forced_only_where_it_runs_and_nothing_else_is_set(bool avx2, string? alreadySet,
        string? expected)
    {
        Assert.Equal(expected, PrismScreenReaderBackends.SimdutfKernelToForce(avx2, alreadySet));
    }
}
