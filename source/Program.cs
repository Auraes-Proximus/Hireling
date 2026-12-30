namespace DDOLauncher;

public sealed class StartupOptions
{
    public string? Group { get; set; }
    public List<string> Characters { get; } = new();
    public bool ExitAfter { get; set; }
    public bool Update { get; set; }
    public bool HasWork => Group != null || Characters.Count > 0;

    public static StartupOptions Parse(string[] args)
    {
        var o = new StartupOptions();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--group" or "--party" or "-g" or "-p" when i + 1 < args.Length: o.Group = args[++i]; break;
                case "--char" or "-c" when i + 1 < args.Length: o.Characters.Add(args[++i]); break;
                case "--exit" or "-x": o.ExitAfter = true; break;
                case "--update" or "-u": o.Update = true; break;
            }
        }
        return o;
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Theme.EnableDarkMode();
        using var single = new Mutex(true, @"Local\Hireling.SingleInstance", out bool first);
        // Straight after an update the old copy may still be closing: wait for it.
        if (!first && args.Contains("--after-update"))
        {
            try { first = single.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { first = true; }   // the old copy closed without letting go
        }
        if (!first)
        {
            MessageBox.Show("Hireling is already running. Look for it on the taskbar.", "Hireling", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Updater.CleanUp();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Crash.Report(e.Exception, canContinue: true);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash.Report(e.ExceptionObject as Exception, canContinue: false);
        TaskScheduler.UnobservedTaskException += (_, e) => { Crash.Write(e.Exception); e.SetObserved(); };
        AppConfig cfg;
        try { cfg = ConfigStore.Load(); }
        catch (Exception ex)
        {
            if (Recover(ex) is not { } saved) return;
            cfg = saved;
        }
        Theme.Use(cfg.Theme);
        ConfigBackup.Before(ConfigStore.ConfigPath, TimeSpan.FromMinutes(30));
        Application.Run(new MainForm(cfg, StartupOptions.Parse(args)));
    }

    /// <summary>The settings file can't be read: offer the newest backup. The damaged file is kept.</summary>
    static AppConfig? Recover(Exception ex)
    {
        var path = ConfigStore.ConfigPath;
        // Only damage is worth replacing; a locked file or a permission problem is not.
        var good = ex is System.Text.Json.JsonException ? ConfigBackup.NewestGood() : null;
        if (good is not { } g)
        {
            MessageBox.Show($"Couldn't read {path}:\n{ex.Message}", "Hireling", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
        if (MessageBox.Show($"Hireling's settings file is damaged and can't be read.\n\nUse the backup from {File.GetLastWriteTime(g.Path):dddd, MMMM d, h:mm tt} ({g.Config.Accounts.Count} accounts, {g.Config.Characters.Count} characters)? " +
                "The damaged file is kept next to it.", "Hireling", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return null;
        try
        {
            // Copied, not moved: with no config.json next to the exe, portable mode would switch to the AppData settings.
            File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, $"config-damaged-{DateTime.Now:yyyyMMdd-HHmmss}.json"));
            ConfigStore.Save(g.Config);
            return g.Config;
        }
        catch (Exception e)
        {
            MessageBox.Show($"Couldn't put the backup in place:\n{e.Message}\n\nThe backup is {g.Path}", "Hireling", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
    }
}

/// <summary>Turns unexpected errors into a friendly message plus an error.log you can send for fixing.</summary>
static class Crash
{
    public static string LogPath => Path.Combine(Path.GetDirectoryName(ConfigStore.ConfigPath)!, "error.log");

    public static void Write(Exception? ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"==== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  Hireling {Application.ProductVersion.Split('+')[0]}  {Environment.OSVersion}\r\n{ex}\r\n\r\n");
        }
        catch { }
    }

    public static void Report(Exception? ex, bool canContinue)
    {
        Write(ex);
        try
        {
            MessageBox.Show($"Something went wrong in Hireling:\n{ex?.Message}\n\nThe details were saved to\n{LogPath}\nPlease send that file so it can be fixed." +
                            (canContinue ? "\n\nHireling will keep running." : ""), "Hireling", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }
}
