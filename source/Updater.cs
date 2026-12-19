using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DDOLauncher;

/// <summary>
/// Update from the launcher: looks at the latest release on GitHub, downloads its Hireling.exe and swaps it in.
/// The running exe is renamed to Hireling.exe.old (Windows allows that), the new one takes its name, and Hireling restarts.
/// </summary>
static class Updater
{
    /// <summary>
    /// FILL THIS IN once Hireling is on GitHub: "owner/repository", e.g. "YourName/Hireling".
    /// (Settings > Updates can also override it without rebuilding.)
    /// </summary>
    public const string DefaultRepo = "Auraes-Proximus/Hireling";

    public sealed record Release(Version Version, string Tag, string Notes, string DownloadUrl, string PageUrl);

    public static string Repo(AppConfig cfg) => string.IsNullOrWhiteSpace(cfg.UpdateRepo) ? DefaultRepo : cfg.UpdateRepo.Trim().Trim('/');

    public static Version Current =>
        Version.TryParse(Application.ProductVersion.Split('+')[0], out var v) ? v : new Version(0, 0);

    static readonly HttpClient Http = CreateClient();
    static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hireling", Current.ToString()));
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>The newest release if it's newer than this copy; null if up to date. Throws if GitHub can't be reached.</summary>
    public static async Task<Release?> CheckAsync(AppConfig cfg, CancellationToken ct)
    {
        var repo = Repo(cfg);
        if (repo == "" || !System.Text.RegularExpressions.Regex.IsMatch(repo, @"^[\w.\-]+/[\w.\-]+$"))
            throw new InvalidOperationException("The GitHub address for updates isn't set yet (Settings > Updates).");
        using var resp = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases/latest", ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;   // no releases yet
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v) || v <= Current) return null;
        string? url = null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (name.Equals("Hireling.exe", StringComparison.OrdinalIgnoreCase)) { url = a.GetProperty("browser_download_url").GetString(); break; }
        }
        if (url == null) return null;   // release without the exe attached
        var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
        return new Release(v, tag, notes, url, page);
    }

    /// <summary>Downloads and swaps in the new exe, then starts it. Returns when the new copy has been started.</summary>
    public static async Task InstallAsync(Release r, IProgress<string> progress, CancellationToken ct)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Can't tell where Hireling is.");
        var dir = Path.GetDirectoryName(exe)!;
        var tmp = Path.Combine(dir, "Hireling.exe.new");
        var old = exe + ".old";
        progress.Report($"Downloading Hireling {r.Version}...");
        using (var resp = await Http.GetAsync(r.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(tmp);
            await resp.Content.CopyToAsync(fs, ct);
        }
        // Sanity check: a real Windows program starts with "MZ" and isn't tiny.
        var head = new byte[2];
        await using (var f = File.OpenRead(tmp)) { _ = await f.ReadAsync(head, ct); if (f.Length < 100_000 || head[0] != 'M' || head[1] != 'Z') { f.Close(); File.Delete(tmp); throw new InvalidDataException("The download doesn't look like Hireling.exe."); } }
        progress.Report("Installing...");
        if (File.Exists(old)) File.Delete(old);
        File.Move(exe, old);
        try { File.Move(tmp, exe); }
        catch { File.Move(old, exe); throw; }
        Process.Start(new ProcessStartInfo(exe, "--after-update") { UseShellExecute = false, WorkingDirectory = dir });
    }

    /// <summary>Called at startup: removes the previous version left behind by an update.</summary>
    public static void CleanUp()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe != null && File.Exists(exe + ".old")) File.Delete(exe + ".old");
        }
        catch { }
    }
}
