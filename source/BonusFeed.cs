using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DDOLauncher;

/// <summary>One DDO bonus (bonus days, XP weekend, etc.) found in the official launcher news feed.</summary>
public sealed record BonusInfo(string Title, string Summary, string Link, DateTimeOffset Start, DateTimeOffset? End, IReadOnlyList<string> Kinds)
{
    /// <summary>Posts with no end date we could read count as running for a few days after they were posted.</summary>
    public DateTimeOffset EffectiveEnd => End ?? Start.AddDays(4);
    public bool IsActive(DateTimeOffset now) => now >= Start && now < EffectiveEnd;
    public bool IsUpcoming(DateTimeOffset now) => now < Start && Start - now < TimeSpan.FromDays(10);
}

/// <summary>
/// Reads the official DDO launcher news feed (the one the official launcher shows; its address comes from DDO's
/// launcher settings as URL.NewsFeed) and picks out bonus announcements with their start and end times.
/// Standing Stone writes dates like "now through December 20th"; with no time given, a bonus runs to the end of
/// that day, US Eastern time.
/// </summary>
public static class BonusFeed
{
    public const string FallbackUrl = "https://www.ddo.com/en/launcher-feed.xml";

    static readonly string[] Months = CultureInfo.InvariantCulture.DateTimeFormat.MonthNames.Where(m => m != "").ToArray();
    static readonly string MonthRx = "(" + string.Join("|", Months.Concat(new[] { "Jan", "Feb", "Mar", "Apr", "Jun", "Jul", "Aug", "Sept", "Sep", "Oct", "Nov", "Dec" })) + @")\.?";
    const string DayRx = @"(\d{1,2})(?:st|nd|rd|th)?";
    const string YearRx = @"(?:,?\s*(\d{4}))?";
    const string TimeRx = @"(?:\s*(?:at\s*)?(\d{1,2})(?::(\d{2}))?\s*([AaPp])\.?[Mm]\.?)?";
    static readonly string DateRx = MonthRx + @"\s+" + DayRx + YearRx + TimeRx;
    static readonly Regex EndRx = new(@"\b(?:through|thru|until|till|ends?|ending|runs? to)\s+(?:(?:the\s+)?(?:Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday),?\s+)?" + DateRx, RegexOptions.IgnoreCase);
    static readonly Regex StartRx = new(@"\b(?:starting|starts?|begins?|beginning|from)\s+(?:(?:on\s+)?(?:Sunday|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday),?\s+)?" + DateRx, RegexOptions.IgnoreCase);
    static readonly Regex RangeRx = new(MonthRx + @"\s+" + DayRx + @"\s*(?:-|–|to)\s*(?:" + MonthRx + @"\s+)?" + DayRx + YearRx, RegexOptions.IgnoreCase);

    static readonly Regex BonusDaysRx = new(@"\bbonus\s+days?\b", RegexOptions.IgnoreCase);
    static readonly Regex BoostRx = new(@"(?:\b(?:double|triple|bonus)|\+\s?\d+\s?%)\s+(?:[\w'\-]+\s+){0,4}?(xp|experience|loot|renown|favor|remnants?|drops?|dice|ingredients|crafting)\b", RegexOptions.IgnoreCase);
    static readonly Regex StoreRx = new(@"\b(sales?|deals?|coffer|bundle|% off|ddo store|ddo market|point packs?)\b", RegexOptions.IgnoreCase);

    public static List<BonusInfo> Parse(string xml)
    {
        var list = new List<BonusInfo>();
        var doc = XDocument.Parse(xml);
        foreach (var item in doc.Descendants("item"))
        {
            var title = Clean((string?)item.Element("title") ?? "");
            var text = Clean((string?)item.Element("description") ?? "");
            var link = ((string?)item.Element("link") ?? "").Trim();
            if (!TryPubDate((string?)item.Element("pubDate"), out var pub)) continue;
            if (!IsBonus(title, text)) continue;

            var all = title + ". " + text;
            var end = FindDate(EndRx, all, pub, endOfDay: true);
            var start = FindDate(StartRx, all, pub, endOfDay: false);
            if (end == null && RangeRx.Match(all) is { Success: true } rm)
            {
                var y = rm.Groups[5].Success ? int.Parse(rm.Groups[5].Value) : (int?)null;
                start ??= MakeDate(rm.Groups[1].Value, int.Parse(rm.Groups[2].Value), y, null, pub, endOfDay: false);
                end = MakeDate(rm.Groups[3].Success ? rm.Groups[3].Value : rm.Groups[1].Value, int.Parse(rm.Groups[4].Value), y, null, pub, endOfDay: true);
            }
            var s = start ?? pub;
            if (end is { } e && e <= s) end = null;   // couldn't make sense of it
            list.Add(new BonusInfo(title, Summary(text), link, s, end, Kinds(all)));
        }
        return list;
    }

    static bool IsBonus(string title, string text)
    {
        if (BonusDaysRx.IsMatch(title) || BonusDaysRx.IsMatch(text)) return !StoreRx.IsMatch(title);
        if (StoreRx.IsMatch(title)) return false;
        return BoostRx.IsMatch(title) || (Regex.IsMatch(title, @"\b(weekend|bonus|xp|loot|renown|event)\b", RegexOptions.IgnoreCase) && BoostRx.IsMatch(text));
    }

    static List<string> Kinds(string s)
    {
        var k = new List<string>();
        void Add(string pattern, string name) { if (Regex.IsMatch(s, pattern, RegexOptions.IgnoreCase) && !k.Contains(name)) k.Add(name); }
        Add(@"\b(xp|experience)\b", "XP");
        Add(@"\b(loot|drops?|chests?)\b", "loot");
        Add(@"\bremnants?\b", "remnants");
        Add(@"\brenown\b", "renown");
        Add(@"\bfavor\b", "favor");
        Add(@"\b(crafting|ingredients)\b", "crafting");
        Add(@"\blantern\b", "lantern");
        return k;
    }

    static string Summary(string text)
    {
        var t = Regex.Replace(text, @"\s+", " ").Trim();
        return t.Length > 280 ? t[..277].TrimEnd() + "..." : t;
    }

    /// <summary>HTML-escaped description → plain text.</summary>
    static string Clean(string s)
    {
        s = WebUtility.HtmlDecode(s);
        s = Regex.Replace(s, @"<br\s*/?>|</p>|</li>", "\n", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, "<[^>]+>", " ");
        s = WebUtility.HtmlDecode(s).Replace('\u200b', ' ');
        s = Regex.Replace(s, @"[ \t]+", " ");
        return Regex.Replace(s, @"\s*\n\s*", "\n").Trim();
    }

    static bool TryPubDate(string? s, out DateTimeOffset when)
    {
        when = default;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = Regex.Replace(s.Trim(), @"([+-])(\d{2})(\d{2})$", "$1$2:$3");   // "-0800" → "-08:00"
        return DateTimeOffset.TryParseExact(s, new[] { "ddd, dd MMM yyyy HH:mm:ss zzz", "ddd, d MMM yyyy HH:mm:ss zzz", "r" },
            CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out when) || DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out when);
    }

    static DateTimeOffset? FindDate(Regex rx, string text, DateTimeOffset pub, bool endOfDay)
    {
        var m = rx.Match(text);
        if (!m.Success) return null;
        int? year = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : null;
        (int H, int M)? time = null;
        if (m.Groups[4].Success)
        {
            int h = int.Parse(m.Groups[4].Value) % 12, min = m.Groups[5].Success ? int.Parse(m.Groups[5].Value) : 0;
            if (m.Groups[6].Value.Equals("p", StringComparison.OrdinalIgnoreCase)) h += 12;
            time = (h, min);
        }
        return MakeDate(m.Groups[1].Value, int.Parse(m.Groups[2].Value), year, time, pub, endOfDay);
    }

    static DateTimeOffset? MakeDate(string monthText, int day, int? year, (int H, int M)? time, DateTimeOffset pub, bool endOfDay)
    {
        int month = MonthNumber(monthText);
        if (month == 0 || day < 1 || day > 31) return null;
        // No year: the first one on or after the post (an end date can't be months before it was posted).
        int y = year ?? pub.Year;
        if (year == null && new DateTime(y, month, Math.Min(day, DateTime.DaysInMonth(y, month))) < pub.Date.AddDays(-14)) y++;
        if (day > DateTime.DaysInMonth(y, month)) return null;
        var local = time is { } t ? new DateTime(y, month, day, t.H, t.M, 0) : endOfDay ? new DateTime(y, month, day, 23, 59, 59) : new DateTime(y, month, day, 0, 0, 0);
        var tz = Eastern();
        return new DateTimeOffset(local, tz.GetUtcOffset(local));
    }

    static int MonthNumber(string s)
    {
        s = s.TrimEnd('.');
        for (int i = 0; i < Months.Length; i++)
            if (Months[i].StartsWith(s.Length >= 3 ? s[..3] : s, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    static TimeZoneInfo? _eastern;
    static TimeZoneInfo Eastern()
    {
        if (_eastern != null) return _eastern;
        foreach (var id in new[] { "Eastern Standard Time", "America/New_York" })
        {
            try { return _eastern = TimeZoneInfo.FindSystemTimeZoneById(id); } catch { }
        }
        return _eastern = TimeZoneInfo.CreateCustomTimeZone("US Eastern (fixed)", TimeSpan.FromHours(-5), "US Eastern", "US Eastern");
    }

    /// <summary>"Sun 11:59 PM", or "Sun, Dec 27 11:59 PM" if it's more than 6 days away. Shown in this PC's time zone.</summary>
    public static string When(DateTimeOffset t, DateTimeOffset now)
    {
        var local = t.ToLocalTime();
        var days = (local.Date - now.ToLocalTime().Date).TotalDays;
        var time = local.ToString("h:mm tt", CultureInfo.CurrentCulture);
        if (days <= 0) return "today " + time;
        if (days == 1) return "tomorrow " + time;
        return days <= 6 ? $"{local:ddd} {time}" : $"{local:ddd, MMM d} {time}";
    }
}
