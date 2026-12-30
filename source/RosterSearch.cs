using System.Text.RegularExpressions;

namespace DDOLauncher;

/// <summary>
/// The search box on the Party tab. Every word has to match somewhere: name, account, server, tags or notes.
/// "quotes" keep words together, and server:, account:, name:, tag: and note: look in one place only.
/// </summary>
static partial class RosterSearch
{
    readonly record struct Term(string Field, string Text);

    [GeneratedRegex("""(?:(name|account|server|tag|note):)?(?:"([^"]*)"?|(\S+))""", RegexOptions.IgnoreCase)]
    private static partial Regex Terms();

    static IEnumerable<Term> Parse(string query) =>
        Terms().Matches(query).Select(m => new Term(m.Groups[1].Value.ToLowerInvariant(), (m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value).Trim())).Where(t => t.Text != "");

    /// <param name="server">The server the character really plays on, also when it's the default one.</param>
    public static bool Matches(CharacterEntry c, string account, string server, string query) =>
        Parse(query).All(t => Places(c, account, server, t.Field).Any(p => Has(p, t.Text)));

    static IEnumerable<string> Places(CharacterEntry c, string account, string server, string field) => field switch
    {
        "name" => [c.Name],
        "account" => [account],
        "server" => [server],
        "tag" => c.Tags,
        "note" => [c.Notes],
        _ => [c.DisplayName, account, server, .. c.Tags, c.Notes],
    };

    static bool Has(string where, string what) => where.Contains(what, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>The line of the notes to show in the list: the one that was searched for, or else the first.</summary>
    public static string NoteLine(CharacterEntry c, string query)
    {
        var lines = c.Notes.Split('\n').Select(l => l.Trim()).ToList();
        var terms = Parse(query).Where(t => t.Field is "" or "note").ToList();
        return lines.FirstOrDefault(l => terms.Any(t => Has(l, t.Text))) ?? lines[0];
    }

    /// <summary>What to put in the box to see one server or one account.</summary>
    public static string Only(string field, string value) => $"{field}:{(value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value)}";
}
