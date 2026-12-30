using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace DDOLauncher;

/// <summary>
/// Updates the game the same way the official launcher does: by running the game's own
/// patchclient.dll (files pass twice, so the patcher can update itself, then the data pass).
/// patchclient.dll is 32-bit, so it runs inside a tiny 32-bit helper (ptchrun.exe) whose
/// console output we read for progress.
/// </summary>
public sealed class GamePatcher(AppConfig cfg, GameLauncher launcher, Action<string> log, Action<string> status)
{
    static readonly string[] Phases = { "--filesonly", "--filesonly", "--dataonly" };

    public async Task<bool> PatchAsync(string gameDir, CancellationToken ct)
    {
        if (WindowTools.CountClients() > 0)
            throw new LauncherException("Close all DDO game windows before updating.");

        var dll = Path.Combine(gameDir, "patchclient.dll");
        if (!File.Exists(dll)) throw new LauncherException($"patchclient.dll not found in '{gameDir}'.");

        log($"Updating game in {gameDir}...");
        var svc = await launcher.GetServicesAsync(gameDir, ct, refresh: true);
        if (svc.Remote.TryGetValue("DisablePatch", out var dis) && dis.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            log("The server says patching is turned off right now. Try again later.");
            return false;
        }
        var server = svc.Datacenter.PatchServer;
        if (string.IsNullOrWhiteSpace(server)) throw new LauncherException("The server didn't give a patch server address.");
        var product = svc.Remote.TryGetValue("Patching.ProductCode", out var pc) && pc != "" ? pc : svc.Local.GameName;
        var highRes = cfg.PatchHighRes;
        var lang = string.IsNullOrWhiteSpace(cfg.Language) ? "English" : cfg.Language;
        // These three come from DDO's servers and Settings and end up in the patcher's own command line.
        foreach (var (what, value) in new[] { ("patch server", server), ("language", lang), ("product code", product) })
            if (value.StartsWith('-') || value.Any(c => c == '"' || char.IsWhiteSpace(c) || char.IsControl(c)))
                throw new LauncherException($"Not updating: the {what} '{value}' doesn't look right.");
        var helper = ExtractHelper();
        DeleteOldLogs();
        var elevated = !CanWrite(gameDir);
        if (elevated) log("The game folder needs administrator rights to change. Windows will ask for permission.");

        for (int i = 0; i < Phases.Length; i++)
        {
            var args = $"{server} --language {lang}{(highRes ? " --highres" : "")} --productcode {product} {Phases[i]}";
            var name = Phases[i] == "--dataonly" ? "game data" : "game files";
            status($"Updating {name} (step {i + 1} of {Phases.Length})...");
            var monitor = new ProgressMonitor(log, s => status($"Updating {name} (step {i + 1} of {Phases.Length}): {s}"));
            int code = elevated
                ? await RunElevatedAsync(helper, dll, args, gameDir, monitor, ct)
                : await RunDirectAsync(helper, dll, args, gameDir, monitor, ct);
            monitor.Finish();
            if (code != 0) throw new LauncherException($"The patcher stopped with error code {code}.");
            if (monitor.SawError) log("  The patcher printed an error above. If the game won't start, update again or use the official launcher.");
        }
        status("");
        log("Game is up to date.");
        return true;
    }

    static async Task<int> RunDirectAsync(string helper, string dll, string args, string gameDir, ProgressMonitor monitor, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(helper)
        {
            WorkingDirectory = gameDir, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        psi.ArgumentList.Add(dll);
        psi.ArgumentList.Add(args);
        using var p = Process.Start(psi) ?? throw new LauncherException("Couldn't start the patcher.");
        p.OutputDataReceived += (_, e) => { if (e.Data != null) monitor.Feed(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data != null) monitor.Feed(e.Data); };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { TryKill(p); throw; }
        p.WaitForExit(); // flush async readers
        return p.ExitCode;
    }

    static async Task<int> RunElevatedAsync(string helper, string dll, string args, string gameDir, ProgressMonitor monitor, CancellationToken ct)
    {
        var logFile = Path.Combine(Path.GetTempPath(), $"hireling-patch-{Guid.NewGuid():N}.log");
        // The helper writes what the patcher prints to the log file we tail. No cmd.exe in between, so nothing
        // in a folder name or server reply can be read as a command.
        var psi = new ProcessStartInfo(helper)
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = gameDir,
        };
        foreach (var a in new[] { "--log", logFile, dll, args }) psi.ArgumentList.Add(a);
        Process p;
        try { p = Process.Start(psi) ?? throw new LauncherException("Couldn't start the patcher."); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            throw new LauncherException("Update cancelled: administrator permission was declined.");
        }
        using (p)
        {
            long pos = 0;
            var partial = "";
            async Task Drain()
            {
                if (!File.Exists(logFile)) return;
                using var fs = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (fs.Length <= pos) return;
                fs.Seek(pos, SeekOrigin.Begin);
                using var sr = new StreamReader(fs);
                var text = partial + await sr.ReadToEndAsync(ct);
                pos = fs.Length;
                var lines = text.Split('\n');
                partial = lines[^1];
                foreach (var l in lines[..^1]) monitor.Feed(l.TrimEnd('\r'));
            }
            try
            {
                while (!p.HasExited)
                {
                    await Task.Delay(500, ct);
                    await Drain();
                }
                await Drain();
                if (partial != "") monitor.Feed(partial);
            }
            catch (OperationCanceledException) { TryKill(p); throw; }
            finally { try { File.Delete(logFile); } catch { } }
            return p.ExitCode;
        }
    }

    /// <summary>Each administrator-level update deletes its own log; this clears any left behind when Hireling was closed half way.</summary>
    internal static void DeleteOldLogs()
    {
        try
        {
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), "hireling-patch-*.log"))
                try { if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-7)) File.Delete(f); } catch { }
        }
        catch { }
    }

    static void TryKill(Process p) { try { p.Kill(entireProcessTree: true); } catch { } }

    static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".hireling-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch { return false; }
    }

    static string ExtractHelper()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hireling");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "ptchrun.exe");
        using var res = typeof(GamePatcher).Assembly.GetManifestResourceStream("ptchrun.exe")
                        ?? throw new LauncherException("Patcher helper missing from the launcher build.");
        var mine = new byte[res.Length];
        res.ReadExactly(mine);
        // Compare the contents, not just the size: this file may be run as administrator.
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(mine)) return path;
        File.WriteAllBytes(path, mine);
        return path;
    }

    /// <summary>Turns the patcher's chatty output into a short status line plus a few log lines.</summary>
    sealed class ProgressMonitor(Action<string> log, Action<string> status)
    {
        int _total, _done, _downloads;
        bool _forward;
        public bool SawError { get; private set; }

        public void Feed(string raw)
        {
            var line = raw.Trim();
            if (line.Length == 0) return;
            var lower = line.ToLowerInvariant();

            if (lower.StartsWith("files to patch:") || lower.StartsWith("data patches:"))
            {
                _total = FirstInt(lower) ?? 0; _done = 0; _forward = false;
                log("  " + line);
            }
            else if (lower.StartsWith("applying") && lower.Contains("forward iterations"))
            {
                _total += FirstInt(lower) ?? 0; _forward = true;
                log("  " + line.TrimEnd('.'));
            }
            else if (lower.StartsWith("downloading"))
            {
                _forward = false; _done++; _downloads++;
            }
            else if (_forward && line.Trim('.').Length == 0)
            {
                _done += line.Length;
            }
            else
            {
                if (lower.Contains("error") || lower.Contains("failed")) SawError = true;
                if (!lower.StartsWith("checking")) log("  " + line);
            }
            status(_total > 0 ? $"{Math.Min(_done, _total)} of {_total}" : "checking...");
        }

        public void Finish()
        {
            if (_downloads > 0) log($"  Downloaded {_downloads} update file(s).");
        }

        static int? FirstInt(string s)
        {
            var m = Regex.Match(s, @"\d+");
            return m.Success ? int.Parse(m.Value) : null;
        }
    }
}
