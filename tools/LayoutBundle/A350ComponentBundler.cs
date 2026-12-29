using MSFSBlindAssist.Aircraft.A350.Display;

namespace LayoutBundle;

/// <summary>Copies the A350's display component (closed, docs/inibuilds-a350.md) from the layouts store into a build's output after
/// loading it as the app does (<see cref="A350EngineLoader"/>): the one for this build's contract, with every library it needs.
/// Nothing is copied when it does not load (UPD-11).</summary>
public static class A350ComponentBundler
{
    /// <summary>Where the store keeps the component this build takes: a folder for each contract version, so a component for a new
    /// contract can be stored before the change that needs it is merged.</summary>
    public static string FolderIn(string storeFolder) =>
        Path.Combine(storeFolder, A350EngineLoader.FolderName, A350EngineContract.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public static BundleResult Bundle(string storeFolder, string outputFolder)
    {
        string source = FolderIn(storeFolder), name = $"{A350EngineLoader.FolderName}/{A350EngineContract.Version}";
        if (!File.Exists(Path.Combine(source, A350EngineLoader.FileName)))
            return new BundleResult(false, new[] { $"{name}: the store has no A350 display component for this build's contract" });
        try { A350EngineLoader.Load(source); }
        catch (A350EngineException ex)
        {
            return new BundleResult(false, new[] { $"{name}: {ex.Message}{(ex.InnerException is { } inner ? $" ({inner.GetType().Name}: {inner.Message})" : "")}" });
        }

        var files = Directory.GetFiles(source, "*.dll").OrderBy(f => f, StringComparer.Ordinal).ToList();
        Directory.CreateDirectory(outputFolder);
        foreach (string file in files) File.Copy(file, Path.Combine(outputFolder, Path.GetFileName(file)), true);
        return new BundleResult(true, new[] { $"{name}: the A350 display component loads, {files.Count} files" });
    }
}
