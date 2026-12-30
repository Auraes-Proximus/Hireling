using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace DDOLauncher;

/// <summary>
/// Update from the launcher: looks at the latest release on GitHub, downloads its Hireling.exe and swaps it in.
/// The running exe is renamed to Hireling.exe.old (Windows allows that), the new one takes its name, and Hireling restarts.
/// </summary>
static class Updater
{
    /// <summary>Where new versions come from: "owner/repository" on GitHub. (Settings can point it elsewhere without rebuilding.)</summary>
    public const string DefaultRepo = "Auraes-Proximus/Hireling";

    public sealed record Release(Version Version, string Tag, string Notes, string DownloadUrl, string PageUrl, string Sha256);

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
        string? url = null, sha = null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            var name = a.GetProperty("name").GetString() ?? "";
            if (name.Equals("Hireling.exe", StringComparison.OrdinalIgnoreCase)) 
            {
                url = a.GetProperty("browser_download_url").GetString();
                // GitHub works out this fingerprint itself for every uploaded file ("sha256:...").
                if (a.TryGetProperty("digest", out var d) && d.GetString() is { } s && s.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) sha = s[7..];
                break;
            }
        }
        if (url == null) return null;   // release without the exe attached
        var notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
        return new Release(v, tag, notes, url, page, sha ?? "");
    }

    /// <summary>Downloads and swaps in the new exe, then starts it. Returns when the new copy has been started.</summary>
    public static async Task InstallAsync(Release r, IProgress<string> progress, CancellationToken ct)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Can't tell where Hireling is.");
        var dir = Path.GetDirectoryName(exe)!;
        var tmp = Path.Combine(dir, "Hireling.exe.new");
        var old = exe + ".old";
        if (!Uri.TryCreate(r.DownloadUrl, UriKind.Absolute, out var from) || from.Scheme != Uri.UriSchemeHttps || !from.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The download address isn't on GitHub, so nothing was installed.");
        if (r.Sha256.Length != 64)
            throw new InvalidDataException("GitHub didn't give a fingerprint to check the download against, so nothing was installed.");
        progress.Report($"Downloading Hireling {r.Version}...");
        using (var resp = await Http.GetAsync(r.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(tmp);
            await resp.Content.CopyToAsync(fs, ct);
        }
        progress.Report("Checking the download...");
        string got;
        await using (var f = File.OpenRead(tmp)) got = Convert.ToHexString(await SHA256.HashDataAsync(f, ct));
        if (!got.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(tmp);
            throw new InvalidDataException("The download doesn't match what's on GitHub (damaged or changed on the way), so nothing was installed. Try again.");
        }
        // Catches the wrong file having been attached to the release: a real Windows program starts with "MZ" and isn't tiny.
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
