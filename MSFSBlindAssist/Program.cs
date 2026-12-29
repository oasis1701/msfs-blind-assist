using System.Diagnostics;
using MSFSBlindAssist.Patching;
using MSFSBlindAssist.Utils;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist;

static class Program
    {
        private static readonly LogChannel Startup = Log.Channel("startup", truncateOnLaunch: true);

        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            try
            {
                Log.Init();

                // Initialize startup logging
                Startup.Info("========================================");
                Startup.Info("MSFS Blind Assist Starting");
                Startup.Info("========================================");
                LogSystemInfo();

                // One-time, best-effort move of legacy log files (Roaming-root *.log and
                // the former %LOCALAPPDATA% logs folder) into the canonical
                // %APPDATA%\MSFSBlindAssist\logs folder, so testers have exactly ONE
                // place to find logs even after running older builds.
                AppLogs.MigrateLegacyLogs();
                Startup.Info($"Logs folder: {AppLogs.Dir}");

                // One-time, best-effort removal of the RETIRED Community-folder accessibility
                // bridges (PMDG EFB zzz-pmdg-efb-accessibility + HorizonSim 787 zzz-hs787-accessibility
                // / FS2024 in-place patch) — both are now driven over the Coherent debugger, so the
                // old HTML overrides are dead weight. Never throws; no-op once gone.
                int removedLegacyBridges = LegacyEfbBridgeCleanup.RemoveRetiredBridges();
                if (removedLegacyBridges > 0)
                    Startup.Info($"Removed retired accessibility bridge package(s) from {removedLegacyBridges} Community folder(s)");

                // One-time, best-effort removal of the FOREIGN-PLATFORM native assets that older,
                // PORTABLE builds left under runtimes/ beside the exe (~67 MB of Android/iOS/Linux/
                // wasm SQLite binaries this app can never load). The updater is a pure overlay --
                // it never deletes what the new zip omits -- so an in-place upgrade would keep the
                // whole stale tree forever. Sweeping here also covers a hand-extracted upgrade.
                // Guarded to a RID-pinned build; a no-op on a portable one. Never throws.
                int removedRuntimeDirs = StaleRuntimesCleanup.RemoveForeignRuntimeAssets();
                if (removedRuntimeDirs > 0)
                    Startup.Info($"Removed {removedRuntimeDirs} stale runtime asset folder(s) left by an older build");

                // One-time, best-effort removal of Tolk.dll and nvdaControllerClient.dll, which Prism replaced: the
                // updater overlays and deletes nothing, so an updated install keeps them. Only in a Prism build's
                // folder, only those two files. Never throws; a no-op once they are gone.
                int removedRetiredLibraries = RetiredScreenReaderLibrariesCleanup.RemoveRetiredLibraries();
                if (removedRetiredLibraries > 0)
                    Startup.Info($"Removed {removedRetiredLibraries} screen reader librar{(removedRetiredLibraries == 1 ? "y" : "ies")} Prism replaced (Tolk, NVDA controller client)");

                // Phase 1: Perform runtime requirements check
                Startup.Info("Starting runtime requirements check...");
                var runtimeCheck = RuntimeChecker.PerformRuntimeCheck();

                if (!runtimeCheck.Success)
                {
                    Startup.Info("Runtime check FAILED - showing error dialog");
                    string errorMessage = RuntimeChecker.GetUserFriendlyErrorMessage(runtimeCheck);

                    MessageBox.Show(
                        errorMessage,
                        "MSFS Blind Assist - Missing Requirements",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);

                    Startup.Info("Application terminated due to failed runtime check");
                    return;
                }

                Startup.Info("Runtime check PASSED - all requirements met");

                // Phase 2: Single-instance check
                Startup.Info("Checking for existing application instance...");
                if (!SingleInstanceManager.AcquireSingleInstanceLock())
                {
                    Startup.Info("Another instance is already running - exiting");
                    MessageBox.Show(
                        "MSFS Blind Assist is already running.\n\nOnly one instance can run at a time.",
                        "MSFS Blind Assist - Already Running",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }
                Startup.Info("Single-instance check PASSED - this is the first instance");

                // Phase 3: Select and copy the correct SimConnect.dll
                Startup.Info("Checking SimConnect.dll...");
                if (!EnsureCorrectSimConnectDll())
                {
                    Startup.Info("SimConnect.dll check FAILED");
                    MessageBox.Show(
                        "Failed to load the correct SimConnect.dll version.\n\n" +
                        "Please ensure SimConnect_msfs_2020.dll and SimConnect_msfs_2024.dll are present in the application directory.\n\n" +
                        $"Log file: {AppLogs.PathFor("startup.log")}",
                        "SimConnect DLL Error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                Startup.Info("SimConnect.dll check PASSED");

                // Phase 4: Initialize Windows Forms
                Startup.Info("Initializing Windows Forms application...");
                Application.SetHighDpiMode(HighDpiMode.SystemAware);
                Startup.Info("High DPI mode set to SystemAware");

                ApplicationConfiguration.Initialize();
                Startup.Info("ApplicationConfiguration initialized");

                // Install global exception handlers BEFORE the message loop so a stray
                // exception from a background poll loop, timer tick, or async callback is
                // LOGGED and (when it is a recoverable UI-thread fault) does NOT take the
                // whole app down. This is the primary defence against "crashes while idle".
                InstallGlobalExceptionHandlers();
                Startup.Info("Global exception handlers installed");

                // Every drop-down box and list of the app takes a typed word ("34L"), not one letter at a time.
                Application.AddMessageFilter(new Controls.ListTypeAhead());

                Startup.Info("Creating main form...");
                var mainForm = new MainForm();
                Startup.Info("Main form created successfully");

                Startup.Info("Starting application message loop...");
                Application.Run(mainForm);

                Startup.Info("Application closed normally");

                // Release the single-instance lock
                SingleInstanceManager.ReleaseSingleInstanceLock();
                Startup.Info("Single-instance lock released");
            }
            catch (Exception ex)
            {
                // Catch any unhandled exceptions during startup
                Startup.Error("FATAL ERROR during application startup", ex);

                string errorMessage = $"MSFS Blind Assist failed to start due to an unexpected error:\n\n" +
                                    $"Error: {ex.GetType().Name}\n" +
                                    $"Message: {ex.Message}\n\n" +
                                    $"A detailed log file has been saved to:\n" +
                                    $"{AppLogs.PathFor("startup.log")}\n\n" +
                                    $"Please send this log file when reporting the issue.";

                MessageBox.Show(
                    errorMessage,
                    "MSFS Blind Assist - Startup Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);

                // Release the single-instance lock even on error
                SingleInstanceManager.ReleaseSingleInstanceLock();
            }
            finally
            {
                Log.Shutdown();
            }
        }

        /// <summary>
        /// Logs system information useful for diagnostics (re-homed from the retired
        /// startup logger's LogSystemInfo — same lines, written via the startup channel).
        /// </summary>
        private static void LogSystemInfo()
        {
            Startup.Info("=== System Information ===");
            Startup.Info($"OS Version: {Environment.OSVersion}");
            Startup.Info($"OS Architecture: {(Environment.Is64BitOperatingSystem ? "64-bit" : "32-bit")}");
            Startup.Info($"Process Architecture: {(Environment.Is64BitProcess ? "64-bit" : "32-bit")}");
            Startup.Info($".NET Runtime Version: {Environment.Version}");
            Startup.Info($".NET Runtime Directory: {RuntimeEnvironment.GetRuntimeDirectory()}");
            Startup.Info($"Application Directory: {AppDomain.CurrentDomain.BaseDirectory}");
            Startup.Info($"Working Directory: {Environment.CurrentDirectory}");
            Startup.Info($"Command Line: {Environment.CommandLine}");
            Startup.Info("=========================");
        }

        /// <summary>
        /// Registers process-wide exception handlers so background/UI faults are logged
        /// (and, where recoverable, survived) instead of silently killing the app while
        /// it sits idle. The captured stack traces in the startup log let a specific
        /// culprit be fixed at the source on the next occurrence.
        /// </summary>
        private static void InstallGlobalExceptionHandlers()
        {
            // UI-thread exceptions (WinForms message loop: timer ticks, event handlers,
            // BeginInvoke callbacks). Catch + log + KEEP RUNNING — for a screen-reader
            // tool, staying alive beats dying on a non-fatal glitch.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
            {
                try { Startup.Error("Unhandled UI-thread exception (recovered, app kept running)", e.Exception); }
                catch { /* never let the handler itself throw */ }
            };

            // Background-thread exceptions (SimConnect receive pump, Task.Run poll loops).
            // The CLR tears the process down for these, but log the cause first.
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                try
                {
                    if (e.ExceptionObject is Exception ex)
                        Startup.Error($"Unhandled background exception (terminating={e.IsTerminating})", ex);
                    else
                        Startup.Info($"Unhandled non-CLR exception (terminating={e.IsTerminating}): {e.ExceptionObject}");
                }
                catch { }
            };

            // Unobserved Task exceptions — a Task.Run loop that faulted and whose
            // exception was never awaited. Observing them prevents a finalizer-time crash.
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                try { Startup.Error("Unobserved task exception (observed)", e.Exception); }
                catch { }
                e.SetObserved();
            };
        }

        /// <summary>
        /// Detects which Flight Simulator is running and copies the appropriate SimConnect.dll
        /// This must run BEFORE any code that references SimConnect types
        /// </summary>
        /// <returns>True if DLL was successfully selected and copied, false otherwise</returns>
        private static bool EnsureCorrectSimConnectDll()
        {
            try
            {
                string appDirectory = AppDomain.CurrentDomain.BaseDirectory;
                string targetDllPath = Path.Combine(appDirectory, "SimConnect.dll");

                // Detect which simulator is running using shared utility
                string detectedSimulator = SimulatorDetector.DetectRunningSimulator();
                string sourceDllName = SimulatorDetector.GetSimConnectDllName(detectedSimulator);

                Log.Debug("Program", $"Detected simulator: {detectedSimulator} - using {sourceDllName}");

                string sourceDllPath = Path.Combine(appDirectory, sourceDllName);

                // Verify source DLL exists
                if (!File.Exists(sourceDllPath))
                {
                    Log.Error("Program", $"Source DLL not found: {sourceDllPath}");
                    return false;
                }

                // Check if we need to copy (avoid unnecessary file operations)
                bool needsCopy = true;
                if (File.Exists(targetDllPath))
                {
                    // Compare file sizes and timestamps to see if they're the same
                    FileInfo sourceInfo = new FileInfo(sourceDllPath);
                    FileInfo targetInfo = new FileInfo(targetDllPath);

                    if (sourceInfo.Length == targetInfo.Length &&
                        Math.Abs((sourceInfo.LastWriteTime - targetInfo.LastWriteTime).TotalSeconds) < 2)
                    {
                        needsCopy = false;
                        Log.Debug("Program", $"SimConnect.dll already matches {sourceDllName}");
                    }
                }

                // Copy the appropriate DLL
                if (needsCopy)
                {
                    // If target exists, try to delete it first (may fail if loaded)
                    if (File.Exists(targetDllPath))
                    {
                        try
                        {
                            File.Delete(targetDllPath);
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // DLL is already loaded - can't replace it
                            // This is OK if it's already the right version
                            Log.Warn("Program", "SimConnect.dll is already loaded, cannot replace");
                        }
                    }

                    File.Copy(sourceDllPath, targetDllPath, overwrite: true);
                    Log.Debug("Program", $"Copied {sourceDllName} to SimConnect.dll");
                }

                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Program", "ERROR in EnsureCorrectSimConnectDll", ex);
                return false;
            }
        }
}
