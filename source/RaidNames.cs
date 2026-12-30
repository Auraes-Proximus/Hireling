namespace DDOLauncher;

/// <summary>Raid names, and matching ones that are spelled a little differently or were misread.</summary>
static class RaidNames
{
    /// <summary>2 days 18 hours (DDO wiki, "Raid timer", Dec 2026).</summary>
    public static readonly TimeSpan Lockout = TimeSpan.FromHours(66);

    static readonly string[] All = TimerDialog.Raids.Append("The Legendary Shroud").ToArray();

    public static string? Match(string name)
    {
        var key = Key(name);
        if (key.Length < 4) return null;
        var ranked = All.Select(r => (Raid: r, Off: Distance(Key(r), key))).OrderBy(x => x.Off).Take(2).ToList();
        // Close to one raid, and clearly closer to it than to any other.
        int allowed = Math.Max(1, key.Length / 7);
        return ranked[0].Off <= allowed && ranked[1].Off > ranked[0].Off ? ranked[0].Raid : null;
    }

    public static bool Same(string a, string b) => Key(a) == Key(b);

    static string Key(string s)
    {
        s = s.ToLowerInvariant();
        if (s.StartsWith("the ")) s = s[4..]; else if (s.StartsWith("a ")) s = s[2..];
        return string.Concat(s.Where(char.IsLetterOrDigit));
    }

    static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            int diagonal = row[0];
            row[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1));
                diagonal = row[j];
                row[j] = cost;
            }
        }
        return row[^1];
    }
}
