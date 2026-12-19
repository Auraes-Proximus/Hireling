using System.Text;

namespace DDOLauncher;

/// <summary>Minimal in-place INI editor that keeps every other line exactly as it was.</summary>
static class IniFile
{
    public static void SetValues(string path, string section, Dictionary<string, string> values)
    {
        var lines = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).ToList() : new List<string>();
        int start = lines.FindIndex(l => l.Trim().Equals($"[{section}]", StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            lines.Add($"[{section}]");
            start = lines.Count - 1;
        }
        int end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;

        var pending = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
        for (int i = start + 1; i < end; i++)
        {
            var eq = lines[i].IndexOf('=');
            if (eq <= 0) continue;
            var key = lines[i][..eq].Trim();
            if (pending.Remove(key, out var v)) lines[i] = $"{key}={v}";
        }
        lines.InsertRange(end, pending.Select(kv => $"{kv.Key}={kv.Value}"));
        File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
    }
}
