namespace LinguaBridge;

/// <summary>Tells a running chat when T3, Orca's panel or the console menu has changed the settings.</summary>
internal static class SettingsWatch
{
    /// <summary>Watches until the result is disposed. Without it (null), a change takes effect with the next question.</summary>
    internal static IDisposable? Start(Action<Options> changed)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            // The file is replaced as a whole, so the usual change is that another file gets its name.
            watcher = new(Install.Home, Path.GetFileName(Install.Settings)) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            watcher.Renamed += (_, _) => Report();
            watcher.Created += (_, _) => Report();
            watcher.Changed += (_, _) => Report();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception error) when (error is ArgumentException or IOException)
        {
            watcher?.Dispose();
            return null;
        }

        void Report()
        {
            try { changed(SettingsStore.Load()); }
            catch (Exception error) when (error is BridgeError or IOException or UnauthorizedAccessException) { /* Half edited. The next change reports again. */ }
        }
    }
}
