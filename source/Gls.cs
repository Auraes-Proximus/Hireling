using System.Net;
using System.Net.Http.Headers;
using System.Security;
using System.Text;
using System.Xml.Linq;

namespace DDOLauncher;

/// <param name="transient">True for a passing server or network problem that may work a few seconds later. Never true for a refused login.</param>
/// <param name="retryAfter">How long the server asked us to wait, if it said.</param>
public sealed class LauncherException(string message, bool transient = false, TimeSpan? retryAfter = null) : Exception(message)
{
    public bool Transient { get; } = transient;
    public TimeSpan? RetryAfter { get; } = retryAfter;
}

/// <summary>Values from the game folder's ddo.launcherconfig (or TurbineLauncher.exe.config).</summary>
public sealed record LocalLauncherConfig(string DataCenterServiceUrl, string GameName, Dictionary<string, string> Settings)
{
    /// <summary>Name of this install's folder inside Documents (settings, UI layouts).</summary>
    public string DocumentFolder => Settings.TryGetValue("Product.DocumentFolder", out var df) && df != "" ? df : DefaultDocumentFolder;
    public const string DefaultDocumentFolder = "Dungeons and Dragons Online";

    public static LocalLauncherConfig Read(string gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
            throw new LauncherException($"Game folder not found: '{gameDir}'. Set it in Settings.");

        var candidates = new List<string>();
        var ddo = Path.Combine(gameDir, "ddo.launcherconfig");
        if (File.Exists(ddo)) candidates.Add(ddo);
        candidates.AddRange(Directory.GetFiles(gameDir, "*.launcherconfig").Where(p => !p.Equals(ddo, StringComparison.OrdinalIgnoreCase)));
        var legacy = Path.Combine(gameDir, "TurbineLauncher.exe.config");
        if (File.Exists(legacy)) candidates.Add(legacy);

        foreach (var path in candidates)
        {
            try
            {
                var settings = Xml.AppSettings(XDocument.Load(path));
                if (settings.TryGetValue("Launcher.DataCenterService.GLS", out var dc) &&
                    settings.TryGetValue("DataCenter.GameName", out var game))
                    return new LocalLauncherConfig(dc, game, settings);
            }
            catch (Exception) { /* try next */ }
        }
        throw new LauncherException($"No ddo.launcherconfig found in '{gameDir}'. Is this the DDO install folder?");
    }
}

public sealed record WorldInfo(string Name, string LoginServerUrl, string ChatServerUrl, string StatusServerUrl, string Language);

public sealed record DatacenterInfo(string AuthServer, string PatchServer, string LauncherConfigUrl, List<WorldInfo> Worlds);

public sealed record Subscription(string Game, string Name, string Description, string Status)
{
    public string Label => string.IsNullOrWhiteSpace(Description) ? Name : $"{Description} ({Name})";
}

public sealed record LoginResult(string Ticket, List<Subscription> Subscriptions);

public sealed record WorldStatus(string LoginServer, string QueueUrl);

public enum WorldState { Up, Busy, Locked, Down }

public sealed record WorldHealth(string Name, WorldState State, long Queue);

/// <summary>Talks to Standing Stone Games' GLS services (same protocol the official launcher uses).</summary>
public static class Gls
{
    const string Ns = "http://www.turbine.com/SE/GLS";
    const string DdoPreviewIp = "198.252.160.33";
    const string DdoPreviewHost = "gls-lm.ddo.com";

    static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = TimeSpan.FromSeconds(20),
            AutomaticDecompression = DecompressionMethods.All,
        };
        var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(90) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hireling", Updater.Current.ToString()));
        return c;
    }

    /// <summary>ddo.com itself or anything under it ("evilddo.com" doesn't count).</summary>
    public static bool IsDdoHost(string host) =>
        host.Equals("ddo.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".ddo.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for an https:// address on ddo.com.</summary>
    public static bool IsDdoHttps(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && IsDdoHost(u.Host);

    /// <summary>Official servers all support HTTPS but hand out http:// URLs; always use HTTPS so passwords never go in clear text.</summary>
    public static string Secure(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return url;
        var host = uri.Host.ToLowerInvariant();
        bool official = IsDdoHost(host) || host == DdoPreviewIp;
        if (!official) return url;
        var b = new UriBuilder(uri) { Scheme = "https", Port = -1 };
        if (host == DdoPreviewIp) b.Host = DdoPreviewHost;
        return b.Uri.ToString();
    }

    static async Task<XDocument> SoapAsync(string url, string action, string innerXml, CancellationToken ct)
    {
        var envelope =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<soap:Envelope xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\">" +
            $"<soap:Body><{action} xmlns=\"{Ns}\">{innerXml}</{action}></soap:Body></soap:Envelope>";
        using var req = new HttpRequestMessage(HttpMethod.Post, Secure(url))
        {
            Content = new StringContent(envelope, Encoding.UTF8, "text/xml"),
        };
        req.Headers.Add("SOAPAction", $"\"{Ns}/{action}\"");
        using var resp = await Http.SendAsync(req, ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        XDocument doc;
        try { doc = XDocument.Parse(text); }
        catch { throw new LauncherException($"{action}: server returned HTTP {(int)resp.StatusCode} with no usable reply. Servers may be down.", Retry.IsTransient(resp.StatusCode), RetryAfter(resp)); }

        // DDO answers a wrong password with HTTP 500 and a "Fault", so a Fault is always a real answer, never a hiccup.
        var fault = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Fault");
        if (fault != null)
        {
            var msg = Xml.Child(fault, "faultstring") ?? "unknown error";
            throw new SoapFaultException(action, msg);
        }
        if (!resp.IsSuccessStatusCode)
            throw new LauncherException($"{action}: HTTP {(int)resp.StatusCode}", Retry.IsTransient(resp.StatusCode), RetryAfter(resp));
        return doc;
    }

    static TimeSpan? RetryAfter(HttpResponseMessage resp) =>
        resp.Headers.RetryAfter is { } r ? r.Delta ?? r.Date - DateTimeOffset.UtcNow : null;

    public static async Task<DatacenterInfo> GetDatacenterAsync(LocalLauncherConfig local, CancellationToken ct)
    {
        var doc = await SoapAsync(local.DataCenterServiceUrl, "GetDatacenters",
            $"<game>{SecurityElement.Escape(local.GameName)}</game>", ct);
        var dcs = doc.Descendants().Where(e => e.Name.LocalName == "Datacenter").ToList();
        var dc = dcs.FirstOrDefault(d => string.Equals(Xml.Child(d, "Name"), local.GameName, StringComparison.OrdinalIgnoreCase))
                 ?? dcs.FirstOrDefault()
                 ?? throw new LauncherException("GetDatacenters: no datacenter in reply.");

        var worlds = dc.Elements().FirstOrDefault(e => e.Name.LocalName == "Worlds")?.Elements()
            .Select(w => new WorldInfo(
                Xml.Child(w, "Name") ?? "",
                Xml.Child(w, "LoginServerUrl") ?? "",
                Xml.Child(w, "ChatServerUrl") ?? "",
                Xml.Child(w, "StatusServerUrl") ?? "",
                Xml.Child(w, "Language") ?? ""))
            .Where(w => w.Name != "")
            .ToList() ?? new();

        return new DatacenterInfo(
            Xml.Child(dc, "AuthServer") ?? throw new LauncherException("GetDatacenters: no AuthServer."),
            Xml.Child(dc, "PatchServer") ?? "",
            Xml.Child(dc, "LauncherConfigurationServer") ?? throw new LauncherException("GetDatacenters: no LauncherConfigurationServer."),
            worlds);
    }

    /// <summary>Plain GET of a public page or feed (official DDO hosts are upgraded to HTTPS).</summary>
    public static Task<string> GetTextAsync(string url, CancellationToken ct) => Http.GetStringAsync(Secure(url), ct);

    public static async Task<Dictionary<string, string>> GetLauncherConfigAsync(string url, CancellationToken ct)
    {
        var text = await Http.GetStringAsync(Secure(url), ct);
        return Xml.AppSettings(XDocument.Parse(text));
    }

    public static async Task<LoginResult> LoginAccountAsync(string authServer, string username, string password, CancellationToken ct)
    {
        // Only ever send a password to Standing Stone Games over HTTPS.
        if (!IsDdoHttps(Secure(authServer)))
            throw new LauncherException($"Refusing to send your password to unexpected login server '{authServer}'.");
        XDocument doc;
        try
        {
            doc = await SoapAsync(authServer, "LoginAccount",
                $"<username>{SecurityElement.Escape(username)}</username>" +
                $"<password>{SecurityElement.Escape(password)}</password>" +
                "<additionalInfo></additionalInfo>", ct);
        }
        catch (SoapFaultException f)
        {
            var m = f.FaultMessage.ToLowerInvariant();
            if (m.Contains("no subscriber formal entity")) throw new LauncherException($"Login failed for '{username}': wrong username or password.");
            if (m.Contains("too short")) throw new LauncherException($"Login failed for '{username}': {f.FaultMessage}");
            throw new LauncherException($"Login failed for '{username}': {f.FaultMessage}");
        }

        var ticket = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Ticket")?.Value
                     ?? throw new LauncherException("LoginAccount: no ticket in reply.");
        var subs = doc.Descendants().Where(e => e.Name.LocalName == "GameSubscription")
            .Select(s => new Subscription(
                Xml.Child(s, "Game") ?? "",
                Xml.Child(s, "Name") ?? "",
                Xml.Child(s, "Description") ?? "",
                Xml.Child(s, "Status") ?? ""))
            .ToList();
        return new LoginResult(ticket, subs);
    }

    public static async Task<WorldStatus> GetWorldStatusAsync(WorldInfo world, string datacenterServiceUrl, CancellationToken ct)
    {
        var (status, hiccup) = await StatusAsync(world.StatusServerUrl, ct);
        if (status == null)
        {
            // Some worlds list a status URL with a bare IP that doesn't answer; retry on the GLS host.
            if (Uri.TryCreate(world.StatusServerUrl, UriKind.Absolute, out var su) &&
                Uri.TryCreate(datacenterServiceUrl, UriKind.Absolute, out var gu) &&
                su.AbsolutePath.EndsWith("/StatusServer.aspx", StringComparison.OrdinalIgnoreCase) &&
                !su.Host.Equals(gu.Host, StringComparison.OrdinalIgnoreCase))
            {
                var prefix = gu.AbsolutePath;
                var i = prefix.IndexOf("/service.asmx", StringComparison.OrdinalIgnoreCase);
                if (i >= 0) prefix = prefix[..i];
                var fixedUrl = new UriBuilder(su) { Host = gu.Host, Port = -1, Path = prefix + "/StatusServer.aspx" }.Uri.ToString();
                (status, hiccup) = await StatusAsync(fixedUrl, ct);
            }
        }
        if (status == null)
            throw new LauncherException($"Server '{world.Name}' is unavailable right now.", hiccup);

        var login = (Xml.Child(status.Root!, "loginservers") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var queue = (Xml.Child(status.Root!, "queueurls") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(queue))
            throw new LauncherException($"Server '{world.Name}' is unavailable right now (no login server listed).");
        return new WorldStatus(login, queue);
    }

    /// <summary>At-a-glance health for the status light.</summary>
    public static async Task<WorldHealth> GetWorldHealthAsync(WorldInfo world, string datacenterServiceUrl, CancellationToken ct)
    {
        var doc = await TryStatusAsync(world.StatusServerUrl, ct);
        if (doc == null && Uri.TryCreate(world.StatusServerUrl, UriKind.Absolute, out var su) && Uri.TryCreate(datacenterServiceUrl, UriKind.Absolute, out var gu)
            && !su.Host.Equals(gu.Host, StringComparison.OrdinalIgnoreCase))
            doc = await TryStatusAsync(new UriBuilder(su) { Host = gu.Host, Port = -1 }.Uri.ToString(), ct);
        if (doc?.Root == null) return new WorldHealth(world.Name, WorldState.Down, 0);
        var queues = Xml.Child(doc.Root, "queueurls") ?? "";
        var roles = Xml.Child(doc.Root, "allow_billing_role") ?? "";
        if (queues.Trim(';', ' ') == "") return new WorldHealth(world.Name, WorldState.Down, 0);
        // Closed to players (e.g. maintenance) when only staff roles may log in.
        if (roles != "" && roles.Split(',').All(r => r.StartsWith("Turbine", StringComparison.OrdinalIgnoreCase)))
            return new WorldHealth(world.Name, WorldState.Locked, 0);
        long Hex(string name) { var v = (Xml.Child(doc.Root!, name) ?? "0").Trim(); if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) v = v[2..]; return long.TryParse(v, System.Globalization.NumberStyles.HexNumber, null, out var n) ? n : 0; }
        var queue = Math.Max(0, Hex("lastassignedqueuenumber") - Hex("nowservingqueuenumber"));
        var full = string.Equals(Xml.Child(doc.Root, "world_full"), "true", StringComparison.OrdinalIgnoreCase);
        return new WorldHealth(world.Name, full || queue > 0 ? WorldState.Busy : WorldState.Up, queue);
    }

    static async Task<XDocument?> TryStatusAsync(string url, CancellationToken ct) => (await StatusAsync(url, ct)).Doc;

    /// <summary>A world's status page, or null; Hiccup says whether it's worth asking again (a server that's simply down isn't).</summary>
    static async Task<(XDocument? Doc, bool Hiccup)> StatusAsync(string url, CancellationToken ct)
    {
        try
        {
            using var resp = await Http.GetAsync(Secure(url), ct);
            if (!resp.IsSuccessStatusCode) return (null, Retry.IsTransient(resp.StatusCode));
            var text = await resp.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(text)) return (null, false);
            return (XDocument.Parse(text), false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested) { return (null, Retry.IsTransient(ex, ct)); }
    }

    /// <summary>Joins the world login queue once. Returns (myNumber, nowServing).</summary>
    public static async Task<(long Number, long NowServing)> TakeANumberAsync(
        string loginQueueUrl, string paramsTemplate, string subscriptionName, string ticket, string worldQueueUrl, CancellationToken ct)
    {
        // The ticket is as good as a password until it expires, so it gets the same rule.
        if (!IsDdoHttps(Secure(loginQueueUrl)))
            throw new LauncherException($"Refusing to send your login ticket to unexpected queue server '{loginQueueUrl}'.");
        if (string.IsNullOrWhiteSpace(paramsTemplate))
            paramsTemplate = "command=TakeANumber&subscription={0}&ticket={1}&ticket_type=GLS&queue_url={2}";
        var form = new List<KeyValuePair<string, string>>();
        foreach (var part in paramsTemplate.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            var key = eq < 0 ? part : part[..eq];
            var val = eq < 0 ? "" : part[(eq + 1)..];
            val = val.Replace("{0}", subscriptionName).Replace("{1}", ticket).Replace("{2}", worldQueueUrl);
            form.Add(new(key, val));
        }
        using var resp = await Http.PostAsync(Secure(loginQueueUrl), new FormUrlEncodedContent(form), ct);
        var text = await resp.Content.ReadAsStringAsync(ct);
        XDocument doc;
        try { doc = XDocument.Parse(text); }
        catch { throw new LauncherException($"World queue: unexpected reply (HTTP {(int)resp.StatusCode}).", Retry.IsTransient(resp.StatusCode), RetryAfter(resp)); }

        var hr = ParseHex(Xml.Find(doc, "HResult") ?? "0");
        if ((hr >> 31 & 1) == 1)
            throw new LauncherException(hr == 0x80004005
                ? "Couldn't join the world login queue. Try again in a minute (servers may be down, or too many logins in a row)."
                : $"World queue error 0x{hr:X8}.", transient: hr == 0x80004005);
        return (ParseHex(Xml.Find(doc, "QueueNumber") ?? "0"), ParseHex(Xml.Find(doc, "NowServingNumber") ?? "0"));
    }

    static long ParseHex(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return long.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : 0;
    }
}

public sealed class SoapFaultException(string action, string faultMessage) : Exception($"{action}: {faultMessage}")
{
    public string FaultMessage { get; } = faultMessage;
}

static class Xml
{
    public static string? Child(XElement e, string localName) =>
        e.Elements().FirstOrDefault(c => c.Name.LocalName == localName)?.Value;

    public static string? Find(XDocument d, string localName) =>
        d.Descendants().FirstOrDefault(c => c.Name.LocalName == localName)?.Value;

    public static Dictionary<string, string> AppSettings(XDocument doc)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var add in doc.Descendants().Where(e => e.Name.LocalName == "add" && e.Parent?.Name.LocalName == "appSettings"))
        {
            var k = add.Attribute("key")?.Value;
            var v = add.Attribute("value")?.Value;
            if (k != null && v != null) dict[k] = v;
        }
        return dict;
    }
}
