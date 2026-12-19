using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace DDOLauncher;

/// <summary>Imports accounts, characters and multi-account shortcuts from an old DDO-ML setup (ddo-ml.xml + ddo-ml.ini).</summary>
static class DdoMlImport
{
    public sealed record Result(int Accounts, int Characters, int Parties, int PasswordsMissing, List<string> Notes);

    public static Result Import(string xmlPath, AppConfig cfg)
    {
        var dir = Path.GetDirectoryName(xmlPath)!;
        var ini = ReadIni(Path.Combine(dir, "ddo-ml.ini"));
        ini.TryGetValue("ckey", out var ckey);
        var notes = new List<string>();

        int newAccounts = 0, newChars = 0, newParties = 0, noPassword = 0;
        var doc = XDocument.Load(xmlPath);
        foreach (var shortcut in doc.Root!.Elements("shortcut"))
        {
            var label = shortcut.Attribute("label")?.Value?.Trim() ?? "";
            var partyIds = new List<string>();
            foreach (var a in shortcut.Elements("account"))
            {
                var user = a.Attribute("user")?.Value?.Trim() ?? "";
                if (user == "") continue;
                string Val(string el) => a.Element(el)?.Attribute("value")?.Value?.Trim() ?? "";

                var account = cfg.Accounts.FirstOrDefault(x => x.Username.Equals(user, StringComparison.OrdinalIgnoreCase));
                if (account == null)
                {
                    account = new Account { Username = user };
                    cfg.Accounts.Add(account);
                    newAccounts++;
                }
                if (!account.HasPassword)
                {
                    var pass = Val("pass");
                    var enc = a.Element("pass")?.Attribute("encrypted_value")?.Value?.Trim() ?? "";
                    if (pass == "" && enc != "" && !string.IsNullOrEmpty(ckey)) pass = TryDecrypt(enc, ckey) ?? "";
                    if (pass != "") account.SetPassword(pass);
                }
                var sub = Val("subscription");
                if (sub != "" && account.Subscription == "" && !sub.Equals("SubName", StringComparison.OrdinalIgnoreCase)) account.Subscription = sub;

                var name = Val("character");
                if (name.Equals("ToonName", StringComparison.OrdinalIgnoreCase)) name = ""; // DDO-ML's sample placeholder
                var xmlServer = Val("server");
                var ch = cfg.Characters.FirstOrDefault(c => c.AccountId == account.Id && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                                                            && c.Server.Equals(xmlServer, StringComparison.OrdinalIgnoreCase));
                if (ch == null)
                {
                    ch = new CharacterEntry { Name = name, AccountId = account.Id };
                    var server = Val("server");
                    if (server != "") ch.Server = server;
                    var rename = Val("rename");
                    if (rename != "") ch.WindowTitle = rename;
                    var gameDir = Val("directory");
                    if (gameDir != "" && Directory.Exists(gameDir)) ch.GameDirectory = gameDir;
                    var prefs = Val("preferencesFile");
                    if (prefs != "" && !prefs.Contains('{') && File.Exists(prefs)) ch.PrefsFile = prefs;
                    cfg.Characters.Add(ch);
                    newChars++;
                }
                if (!partyIds.Contains(ch.Id)) partyIds.Add(ch.Id);
            }

            // DDO-ML shortcuts with several accounts become saved parties.
            if (partyIds.Count > 1 && label != "" && !cfg.Groups.Any(g => g.Name.Equals(label, StringComparison.OrdinalIgnoreCase)))
            {
                cfg.Groups.Add(new LaunchGroup { Name = label, CharacterIds = partyIds });
                newParties++;
            }
        }

        noPassword = cfg.Accounts.Count(x => !x.HasPassword);
        if (string.IsNullOrWhiteSpace(cfg.GameDirectory) && ini.TryGetValue("directory", out var gd) && Directory.Exists(gd))
        {
            cfg.GameDirectory = gd;
            notes.Add($"Game folder set to {gd}.");
        }
        if (string.IsNullOrWhiteSpace(cfg.DefaultServer) && ini.TryGetValue("server", out var sv) && sv != "")
        {
            cfg.DefaultServer = sv;
            notes.Add($"Default server set to {sv}.");
        }
        return new Result(newAccounts, newChars, newParties, noPassword, notes);
    }

    static Dictionary<string, string> ReadIni(string path)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return d;
        foreach (var line in File.ReadAllLines(path))
        {
            var eq = line.IndexOf('=');
            if (eq > 0) d[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }
        return d;
    }

    // DDO-ML used AutoIt's _Crypt_EncryptData(text, key, CALG_AES_256): CryptoAPI key derived from an MD5 of the key text.
    const uint PROV_RSA_AES = 24, CRYPT_VERIFYCONTEXT = 0xF0000000, CALG_MD5 = 0x8003, CALG_AES_256 = 0x6610, CRYPT_EXPORTABLE = 1;
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptAcquireContext(out IntPtr prov, string? container, string? provider, uint type, uint flags);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CryptCreateHash(IntPtr prov, uint alg, IntPtr key, uint flags, out IntPtr hash);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CryptHashData(IntPtr hash, byte[] data, uint len, uint flags);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CryptDeriveKey(IntPtr prov, uint alg, IntPtr hash, uint flags, out IntPtr key);
    [DllImport("advapi32.dll", SetLastError = true)] static extern bool CryptDecrypt(IntPtr key, IntPtr hash, bool final, uint flags, byte[] data, ref uint len);
    [DllImport("advapi32.dll")] static extern bool CryptDestroyKey(IntPtr key);
    [DllImport("advapi32.dll")] static extern bool CryptDestroyHash(IntPtr hash);
    [DllImport("advapi32.dll")] static extern bool CryptReleaseContext(IntPtr prov, uint flags);

    static string? TryDecrypt(string hex, string ckey)
    {
        IntPtr prov = IntPtr.Zero, hash = IntPtr.Zero, key = IntPtr.Zero;
        try
        {
            if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex[2..];
            var data = Convert.FromHexString(hex);
            if (!CryptAcquireContext(out prov, null, null, PROV_RSA_AES, CRYPT_VERIFYCONTEXT)) return null;
            if (!CryptCreateHash(prov, CALG_MD5, IntPtr.Zero, 0, out hash)) return null;
            var pw = Encoding.Latin1.GetBytes(ckey);
            if (!CryptHashData(hash, pw, (uint)pw.Length, 0)) return null;
            if (!CryptDeriveKey(prov, CALG_AES_256, hash, CRYPT_EXPORTABLE, out key)) return null;
            uint len = (uint)data.Length;
            if (!CryptDecrypt(key, IntPtr.Zero, true, 0, data, ref len)) return null;
            var text = Encoding.Latin1.GetString(data, 0, (int)len);
            return text.Length > 0 && text.All(c => c >= ' ' && c < 127) ? text : null;
        }
        catch { return null; }
        finally
        {
            if (key != IntPtr.Zero) CryptDestroyKey(key);
            if (hash != IntPtr.Zero) CryptDestroyHash(hash);
            if (prov != IntPtr.Zero) CryptReleaseContext(prov, 0);
        }
    }
}
