using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DDOLauncher;

sealed record AuditRaid(CharacterEntry Character, string Raid, DateTime LeftUtc);

/// <summary>
/// Optional, off by default. Asks DDO Audit (ddoaudit.com, a free fan site) which raids your characters were in during the last 66 hours.
/// It only runs when you press Find raids, and sends nothing but character and server names.
/// The site works from where characters are, so it knows when someone left a raid, not whether they finished it or took the reward.
/// </summary>
static class DdoAudit
{
    const string Api = "https://api.ddoaudit.com/v1/";
    const int PerRequest = 50;   // the site's limit

    static readonly HttpClient Http = CreateClient();
    static HttpClient CreateClient()
    {
        var c = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 << 20 };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Hireling", typeof(DdoAudit).Assembly.GetName().Version?.ToString(3) ?? "0"));
        return c;
    }

    internal sealed record Wrapped<T>([property: JsonPropertyName("data")] T? Data);
    internal sealed record Who([property: JsonPropertyName("id")] long Id, [property: JsonPropertyName("total_level")] int Level);
    internal sealed record Quest([property: JsonPropertyName("id")] long Id, [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("group_size")] string? GroupSize,
        [property: JsonPropertyName("heroic_normal_cr")] int? Heroic, [property: JsonPropertyName("epic_normal_cr")] int? Epic);
    internal sealed record Activity([property: JsonPropertyName("timestamp")] DateTimeOffset When, [property: JsonPropertyName("character_id")] long CharacterId, [property: JsonPropertyName("data")] ActivityData? Data);
    internal sealed record ActivityData([property: JsonPropertyName("quest_ids")] long[]? QuestIds);

    /// <summary>Listed as raids by the site, but they have no raid timer.</summary>
    static readonly string[] NoTimer =
        { "Tempest's Spine", "Artificer Workshops", "Research Facility", "The Subterrane - East", "The Subterrane - Central", "The Subterrane - North", "Kundarak", "Phiarlan" };

    static Dictionary<long, Quest>? _raids;
    static DateTime _raidsRead;

    public static async Task<(List<AuditRaid> Found, List<string> Problems)> FindAsync(IEnumerable<CharacterEntry> characters, string defaultServer, CancellationToken ct)
    {
        var problems = new List<string>();
        var known = new Dictionary<long, (CharacterEntry Character, int Level)>();
        foreach (var c in characters)
        {
            var server = (c.Server == "" ? defaultServer : c.Server).Trim();
            if (string.IsNullOrWhiteSpace(c.Name) || server == "") continue;
            using var resp = await Http.GetAsync($"{Api}characters/{Uri.EscapeDataString(server.ToLowerInvariant())}/{Uri.EscapeDataString(c.Name.Trim().ToLowerInvariant())}", ct);
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.BadRequest)
            {
                problems.Add(resp.StatusCode switch
                {
                    HttpStatusCode.Forbidden => $"{c.Name} is set to anonymous in game, so DDO Audit won't show it.",
                    HttpStatusCode.BadRequest => $"DDO Audit doesn't cover {c.Name}'s server ({server}).",
                    _ => $"DDO Audit doesn't know {c.Name} on {server}.",
                });
                continue;
            }
            if (Friendly(resp) is { } why) throw new HttpRequestException(why);
            var who = JsonSerializer.Deserialize<Wrapped<Who>>(await resp.Content.ReadAsStringAsync(ct))?.Data;
            if (who != null) known.TryAdd(who.Id, (c, who.Level));
        }
        if (known.Count == 0) return (new(), problems);

        // Hireling can sit in the tray for days, so the list of raids is fetched again after a day.
        if (_raids == null || DateTime.UtcNow - _raidsRead > TimeSpan.FromDays(1))
        {
            _raids = Raids(await GetAsync<List<Quest>>("quests", ct));
            _raidsRead = DateTime.UtcNow;
        }
        var activity = new List<Activity>();
        foreach (var ids in known.Keys.Chunk(PerRequest))
            activity.AddRange(await GetAsync<List<Activity>>("activity/raids?character_ids=" + string.Join(",", ids), ct));
        return (Pick(activity, _raids, known), problems);
    }

    internal static Dictionary<long, Quest> Raids(IEnumerable<Quest> quests) =>
        quests.Where(q => q.GroupSize == "Raid" && !NoTimer.Contains(q.Name)).GroupBy(q => q.Id).ToDictionary(g => g.Key, g => g.First());

    /// <summary>The latest visit to each raid. Where a heroic and an epic raid share a map, the character's level decides which it was.</summary>
    internal static List<AuditRaid> Pick(IEnumerable<Activity> activity, Dictionary<long, Quest> raids, Dictionary<long, (CharacterEntry Character, int Level)> known)
    {
        var latest = new Dictionary<(long, string), AuditRaid>();
        foreach (var a in activity.OrderBy(a => a.When))
        {
            if (!known.TryGetValue(a.CharacterId, out var who)) continue;
            var could = (a.Data?.QuestIds ?? []).Where(raids.ContainsKey).Select(id => raids[id]).ToList();
            bool epic = who.Level >= 20;
            var q = could.FirstOrDefault(q => (epic ? q.Epic : q.Heroic) != null) ?? could.FirstOrDefault();
            if (q == null) continue;
            var name = RaidNames.Match(q.Name) ?? q.Name;
            latest[(a.CharacterId, name)] = new AuditRaid(who.Character, name, a.When.UtcDateTime);
        }
        return latest.Values.ToList();
    }

    static async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        using var resp = await Http.GetAsync(Api + path, ct);
        if (Friendly(resp) is { } why) throw new HttpRequestException(why);
        var reply = JsonSerializer.Deserialize<Wrapped<T>>(await resp.Content.ReadAsStringAsync(ct));
        return reply is { Data: { } data } ? data : throw new HttpRequestException("DDO Audit sent an answer Hireling doesn't understand.");
    }

    static string? Friendly(HttpResponseMessage r) =>
        r.IsSuccessStatusCode ? null
        : r.StatusCode == HttpStatusCode.TooManyRequests ? "DDO Audit is busy. Wait a minute and try again."
        : $"DDO Audit isn't working right now ({(int)r.StatusCode}).";
}
