using System.Threading;
using Microsoft.Data.Sqlite;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Database;

/// <summary>
/// Updates a few airports in the pilot's navdatareader database instead of rebuilding all of it.
///
/// <para>Order of work, and why nothing can be half-done:</para>
/// <list type="number">
/// <item>navdatareader reads ONLY the requested airports (BA's own config with
/// IncludeAirportIcaoFilter filled in) into a temporary database. Same simulator rules as a full
/// build: FS2024 running, FS2020 closed.</item>
/// <item>The pilot's database is COPIED to a staging file next to it. The live file is not
/// touched until the very last step, so the app keeps using it throughout.</item>
/// <item><see cref="AirportDatabaseMerger.Merge"/> swaps the airports in the staging copy, in one
/// transaction.</item>
/// <item>The staging copy is checked: <see cref="AirportDatabaseMerger.Verify"/> (row counts,
/// links, SQLite quick_check) and every updated airport's taxi network is built with the same
/// <see cref="TaxiGraph"/> code taxi guidance uses.</item>
/// <item>Only then is it swapped in with <see cref="File.Replace(string,string,string?)"/>; the
/// previous database is kept as <see cref="GetBackupPath"/> so <see cref="RestoreBackup"/> can put
/// it back. Any failure before this step deletes the staging file and leaves the database
/// exactly as it was.</item>
/// </list>
/// </summary>
public sealed class PartialAirportUpdater
{
    public event EventHandler<BuildProgressEventArgs>? ProgressUpdated;

    /// <summary>What happened, for the summary the pilot reads. Set when the update succeeded.</summary>
    public AirportMergeResult? Result { get; private set; }

    /// <summary>True once the new file is in place: the caller must then reload its database connections.</summary>
    public bool DatabaseReplaced { get; private set; }

    private readonly NavdataReaderBuilder _builder = new();
    private string? _buildFailure;

    /// <summary>The previous database, kept after an airport update so it can be restored.</summary>
    public static string GetBackupPath(string simulatorVersion) =>
        DatabasePathResolver.GetCanonicalDatabasePath(simulatorVersion) + ".before-airport-update";

    private static string GetStagingPath(string simulatorVersion) =>
        DatabasePathResolver.GetCanonicalDatabasePath(simulatorVersion) + ".updating";

    public static bool BackupExists(string simulatorVersion) => File.Exists(GetBackupPath(simulatorVersion));

    public void Cancel() => _builder.CancelBuild();

    /// <summary>
    /// Runs the update. Returns a message for the pilot; <paramref name="success"/> says whether
    /// the database was changed.
    /// </summary>
    public async Task<(bool success, string message)> UpdateAsync(
        string simulatorVersion, IReadOnlyList<string> idents, CancellationToken cancellationToken)
    {
        string livePath = DatabasePathResolver.ResolveExistingDatabasePath(simulatorVersion);
        if (!File.Exists(livePath))
            return (false, $"There is no {simulatorVersion} database yet. Build the whole database once first.");

        string finalPath = DatabasePathResolver.GetCanonicalDatabasePath(simulatorVersion);
        string stagingPath = GetStagingPath(simulatorVersion);
        string workDir = Path.Combine(Path.GetTempPath(), "MSFSBlindAssist", "airport-update");
        string newDataPath = Path.Combine(workDir, "new-airports.sqlite");
        string configPath = Path.Combine(workDir, "navdatareader-airports.cfg");

        Log.Info("AirportUpdate", $"Updating {string.Join(",", idents)} in {livePath} ({simulatorVersion})");
        try
        {
            TryDelete(stagingPath);
            Directory.CreateDirectory(workDir);
            TryDelete(newDataPath);

            // 1. Read only these airports.
            string shippedConfig = NavdataReaderBuilder.GetNavdataReaderConfigPath();
            if (!NavdataReaderConfig.IsUsableFile(shippedConfig))
                return (false, $"The navdatareader configuration that ships with MSFS Blind Assist is missing or damaged ({shippedConfig}), " +
                               "so the airports cannot be read on their own. Your database was not changed.");
            File.WriteAllText(configPath,
                NavdataReaderConfig.WithAirportFilter(await File.ReadAllTextAsync(shippedConfig, cancellationToken), idents));

            Report(0, "Reading the airports from the simulator...", string.Join(", ", idents));
            _builder.ProgressUpdated += OnBuilderProgress;
            _builder.BuildCompleted += OnBuilderCompleted;
            bool built;
            try
            {
                built = await _builder.BuildDatabaseAsync(simulatorVersion, newDataPath, cancellationToken, configPath);
            }
            finally
            {
                _builder.ProgressUpdated -= OnBuilderProgress;
                _builder.BuildCompleted -= OnBuilderCompleted;
            }
            if (!built || cancellationToken.IsCancellationRequested)
                return (false, cancellationToken.IsCancellationRequested
                    ? "Airport update cancelled. Your database was not changed."
                    : $"{_buildFailure ?? "Reading the airports failed."}\n\nYour database was not changed.");

            // 2. Copy the live database.
            Report(72, "Copying your database...", null);
            await Task.Run(() => File.Copy(livePath, stagingPath, overwrite: true), cancellationToken);

            // 3 + 4. Merge, then check, on the copy.
            Report(78, "Updating the airports in the copy...", null);
            var (result, problems) = await Task.Run(() => MergeAndVerify(stagingPath, newDataPath, idents, simulatorVersion),
                cancellationToken);

            if (!result.ChangedAnything)
                return (false, $"None of these airports were found in the simulator's scenery: {string.Join(", ", result.NotInNewData)}. " +
                               "Check the codes. Your database was not changed.");
            if (problems.Count > 0)
            {
                foreach (var p in problems) Log.Warn("AirportUpdate", "check failed: " + p);
                return (false, "The updated copy did not pass its checks, so your database was not changed:\n\n" +
                               string.Join("\n", problems.Take(8)) +
                               (problems.Count > 8 ? $"\n...and {problems.Count - 8} more (see debug.log)." : ""));
            }
            cancellationToken.ThrowIfCancellationRequested();

            // 5. Swap it in, keeping the previous database as the backup.
            Report(96, "Putting the updated database in place...", null);
            await SwapInAsync(stagingPath, livePath, finalPath, simulatorVersion);
            DatabaseReplaced = true;
            Result = result;

            Report(100, "Airports updated.", null);
            string summary = DescribeResult(result, BackupExists(simulatorVersion));
            Log.Info("AirportUpdate", summary.Replace('\n', ' '));
            return (true, summary);
        }
        catch (OperationCanceledException)
        {
            return (false, "Airport update cancelled. Your database was not changed.");
        }
        catch (AirportUpdateException ex)
        {
            Log.Warn("AirportUpdate", ex.Message);
            return (false, ex.Message);
        }
        catch (Exception ex)
        {
            Log.Error("AirportUpdate", $"Airport update failed: {ex}");
            return (false, $"The airport update failed: {ex.Message}\n\nYour database was not changed.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (!DatabaseReplaced) TryDelete(stagingPath);
            TryDelete(newDataPath);
            TryDelete(newDataPath + "-journal");
            TryDelete(configPath);
        }
    }

    /// <summary>Merges, verifies and builds every updated airport's taxi network, all on the staging copy.</summary>
    internal static (AirportMergeResult result, List<string> problems) MergeAndVerify(
        string stagingPath, string newDataPath, IReadOnlyCollection<string> idents, string simulatorVersion)
    {
        AirportMergeResult result;
        var problems = new List<string>();
        using (var c = new SqliteConnection($"Data Source={stagingPath};Mode=ReadWrite;Pooling=false;Foreign Keys=False;"))
        {
            c.Open();
            result = AirportDatabaseMerger.Merge(c, newDataPath, idents);
            if (!result.ChangedAnything) return (result, problems);
            problems.AddRange(AirportDatabaseMerger.Verify(c, newDataPath, result));
        }
        if (problems.Count == 0)
            problems.AddRange(CheckTaxiNetworks(stagingPath, simulatorVersion, result));
        return (result, problems);
    }

    /// <summary>
    /// Builds each updated airport's taxi network from the staging copy exactly as taxi guidance
    /// would. An airport with taxiways must give a graph with nodes; anything that throws fails.
    /// </summary>
    internal static List<string> CheckTaxiNetworks(string databasePath, string simulatorVersion, AirportMergeResult result)
    {
        var problems = new List<string>();
        var provider = new LittleNavMapProvider(databasePath, simulatorVersion);
        foreach (var (ident, _, _) in result.Airports)
        {
            try
            {
                var runways = provider.GetRunways(ident);
                var paths = provider.GetTaxiPaths(ident);
                var parking = provider.GetParkingSpots(ident);
                var starts = provider.GetRunwayStarts(ident);
                if (paths.Count == 0) continue;
                var graph = TaxiGraph.Build(paths, parking, starts, runways);
                if (graph.Nodes.Count == 0)
                    problems.Add($"{ident}: its {paths.Count} taxi paths did not make a taxi network.");
                else
                    Log.Info("AirportUpdate",
                        $"{ident}: {runways.Count} runways, {paths.Count} taxi paths, {parking.Count} parking, taxi network {graph.Nodes.Count} nodes");
            }
            catch (Exception ex)
            {
                problems.Add($"{ident}: reading it back failed ({ex.Message}).");
            }
        }
        return problems;
    }

    private static async Task SwapInAsync(string stagingPath, string livePath, string finalPath, string simulatorVersion)
    {
        string backupPath = GetBackupPath(simulatorVersion);
        bool sameFile = string.Equals(Path.GetFullPath(livePath), Path.GetFullPath(finalPath), StringComparison.OrdinalIgnoreCase);

        // The app's own readers open and close a connection per query (Pooling=false), so the file
        // is normally free; a query in flight holds it for milliseconds. Clear any pooled handles
        // and retry a few times rather than fail the whole update on one unlucky moment.
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                SqliteConnection.ClearAllPools();
                if (sameFile)
                {
                    TryDelete(backupPath);
                    File.Replace(stagingPath, finalPath, backupPath, ignoreMetadataErrors: true);
                }
                else
                {
                    // The live database is still in the old FBWBA folder. Writes always go to the
                    // canonical folder; the legacy file stays where it is and is no longer read.
                    File.Move(stagingPath, finalPath, overwrite: true);
                }
                return;
            }
            catch (IOException ex) when (attempt < 10)
            {
                Log.Debug("AirportUpdate", $"swap attempt {attempt} failed: {ex.Message}");
                await Task.Delay(300);
            }
            catch (UnauthorizedAccessException ex) when (attempt < 10)
            {
                Log.Debug("AirportUpdate", $"swap attempt {attempt} failed: {ex.Message}");
                await Task.Delay(300);
            }
        }
    }

    /// <summary>Puts back the database from before the last airport update. The backup is used up.</summary>
    public static (bool success, string message) RestoreBackup(string simulatorVersion)
    {
        string backupPath = GetBackupPath(simulatorVersion);
        string finalPath = DatabasePathResolver.GetCanonicalDatabasePath(simulatorVersion);
        if (!File.Exists(backupPath))
            return (false, "There is no database from before an airport update to restore.");
        try
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(finalPath))
                File.Replace(backupPath, finalPath, null, ignoreMetadataErrors: true);
            else
                File.Move(backupPath, finalPath);
            Log.Info("AirportUpdate", $"Restored {finalPath} from {backupPath}");
            return (true, "The database from before the last airport update has been restored.");
        }
        catch (Exception ex)
        {
            Log.Warn("AirportUpdate", $"Restore failed: {ex.Message}");
            return (false, $"Could not restore the previous database: {ex.Message}");
        }
    }

    /// <summary>The summary the pilot reads after a successful update. Pure: <c>AirportUpdateRequestTests</c>.</summary>
    internal static string DescribeResult(AirportMergeResult result, bool backupKept)
    {
        var lines = new List<string>();
        if (result.Replaced.Count > 0) lines.Add($"Updated: {string.Join(", ", result.Replaced)}.");
        if (result.Added.Count > 0) lines.Add($"Added, new to your database: {string.Join(", ", result.Added)}.");
        if (result.NotInNewData.Count > 0)
            lines.Add($"Not found in the simulator's scenery, left as they were: {string.Join(", ", result.NotInNewData)}.");
        if (result.KeptOldIls.Count > 0)
            lines.Add($"The new data had no ILS for {string.Join(", ", result.KeptOldIls)}, so the ILS already in your database were kept.");
        if (backupKept) lines.Add("The previous database was kept and can be restored from this window.");
        return string.Join("\n", lines);
    }

    private void OnBuilderProgress(object? sender, BuildProgressEventArgs e) =>
        Report(e.PercentComplete < 0 ? -1 : e.PercentComplete * 70 / 100, null, e.DetailMessage ?? e.StatusMessage);

    private void OnBuilderCompleted(object? sender, BuildCompletedEventArgs e)
    {
        if (!e.Success) _buildFailure = e.Message;
    }

    private void Report(int percent, string? status, string? details) =>
        ProgressUpdated?.Invoke(this, new BuildProgressEventArgs { PercentComplete = percent, StatusMessage = status, DetailMessage = details });

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { Log.Debug("AirportUpdate", $"could not delete {path}: {ex.Message}"); }
    }
}
