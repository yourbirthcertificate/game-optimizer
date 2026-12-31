using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OptiGame.Core.Library;

/// <summary>
/// Games from the Xbox app, the EA app, Ubisoft Connect, Battle.net and itch. Port of Game Spec Check's
/// discovery/launchers.py, reading each launcher's own records. Only records that can only mean a game are used:
/// the live side boosts, and can close apps, when something from this list runs.
/// </summary>
public static partial class Launchers
{
    internal static readonly string[] UninstallKeys =
    {
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
    };

    [GeneratedRegex(@"soundtrack|\bost\b|redistributable|redist\b|dedicated server|\bsdk\b|artbook|art book|\bbenchmark\b|\beditor\b$|\bmod tools?\b|\bplaytest\b$", RegexOptions.IgnoreCase)]
    internal static partial Regex NotAGame();

    public static void Scan(ScanResult r, IScanEnv env)
    {
        foreach (var (name, scan) in new (string, Action<ScanResult, IScanEnv>)[]
                 { ("Xbox", Xbox), ("EA", Ea), ("Ubisoft", Ubisoft), ("Battle.net", BattleNet), ("itch", Itch) })
        {
            try { scan(r, env); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                r.Notes.Add($"Could not read {name}'s games: {e.Message}");
            }
        }
    }

    /// <summary>False for a drive, Program Files, Windows and the like: taking one for a game folder would make every app in it a game.</summary>
    public static bool IsGameFolder(string dir)
    {
        string full;
        try { full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        var parts = full.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return false;
        if (parts[1].Equals("Windows", StringComparison.OrdinalIgnoreCase)) return false;
        if (parts.Length == 2 && parts[1] is var top && new[] { "Program Files", "Program Files (x86)", "ProgramData", "Users" }.Contains(top, StringComparer.OrdinalIgnoreCase)) return false;
        return !new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
        }.Any(f => string.Equals(Environment.GetFolderPath(f), full, StringComparison.OrdinalIgnoreCase));
    }

    static void Add(ScanResult r, string store, string id, string name, string? dir, LaunchAction? launch = null)
    {
        if (string.IsNullOrWhiteSpace(name) || NotAGame().IsMatch(name)) return;
        if (string.IsNullOrWhiteSpace(dir) || dir.Contains('\0') || !IsGameFolder(dir) || !Directory.Exists(dir)) return;
        r.Games.Add(new GameInfo { Id = id, Name = Clean(name), InstallDir = Path.GetFullPath(dir).TrimEnd('\\', '/'), Store = store, Launch = launch });
    }

    internal static string Clean(string title)
    {
        var t = new string(title.Where(c => !char.IsControl(c) && c is not ('™' or '®' or '©')).ToArray()).Trim();
        return t.Length > 160 ? t[..160] : t;
    }

    static string? Text(IReadOnlyDictionary<string, object> values, string name) => values.TryGetValue(name, out var v) ? v.ToString() : null;

    internal static IEnumerable<(string Key, IReadOnlyDictionary<string, object> Values)> Installed(IScanEnv env)
    {
        foreach (var (user, path) in new[] { (false, UninstallKeys[0]), (false, UninstallKeys[1]), (true, UninstallKeys[0]) })
            foreach (var sub in env.SubKeys(user, path))
                yield return (sub, env.Values(user, path + @"\" + sub));
    }

    // ------------------------------------------------------------------ Ubisoft

    static void Ubisoft(ScanResult r, IScanEnv env)
    {
        const string installs = @"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs";
        var names = Installed(env).Where(e => e.Key.StartsWith("Uplay Install ", StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.Key["Uplay Install ".Length..]).ToDictionary(g => g.Key, g => Text(g.First().Values, "DisplayName"));
        foreach (var id in env.SubKeys(false, installs))
        {
            if (Text(env.Values(false, installs + @"\" + id), "InstallDir") is not { } dir || dir.Contains('\0')) continue;
            var name = names.GetValueOrDefault(id) ?? Path.GetFileName(dir.TrimEnd('\\', '/'));
            Add(r, "Ubisoft", "ubisoft:" + id, name, dir,
                id.Length is > 0 and <= 10 && id.All(char.IsAsciiDigit) ? new("uri", $"uplay://launch/{id}/0") : null);
        }
    }

    // ------------------------------------------------------------------ EA

    static void Ea(ScanResult r, IScanEnv env)
    {
        // Stricter than the old tool: only folders with EA's own install data, which the EA app itself does not have.
        foreach (var (key, v) in Installed(env))
        {
            if (Text(v, "InstallLocation") is not { Length: > 0 } dir || dir.Contains('\0')) continue;
            if (!File.Exists(Path.Combine(dir, "__Installer", "installerdata.xml"))) continue;
            Add(r, "EA", "ea:" + key, Text(v, "DisplayName") ?? "", dir);
        }
    }

    // ------------------------------------------------------------------ Battle.net

    [GeneratedRegex(@"--uid=([\w-]+)")]
    private static partial Regex Uid();

    static void BattleNet(ScanResult r, IScanEnv env)
    {
        foreach (var (_, v) in Installed(env))
        {
            var name = Text(v, "DisplayName") ?? "";
            var uninstall = Text(v, "UninstallString") ?? "";
            var uid = Uid().Match(uninstall);
            if (name == "Battle.net" || !uid.Success || !uninstall.Contains("battle.net", StringComparison.OrdinalIgnoreCase)) continue;
            Add(r, "Battle.net", "battlenet:" + uid.Groups[1].Value, name, Text(v, "InstallLocation"));
        }
    }

    // ------------------------------------------------------------------ itch

    /// <summary>Install receipts in the itch app's default folder. Games installed elsewhere are not found.</summary>
    static void Itch(ScanResult r, IScanEnv env)
    {
        var apps = Path.Combine(env.AppData, "itch", "apps");
        if (!Directory.Exists(apps)) return;
        foreach (var dir in Directory.EnumerateDirectories(apps).Take(500))
        {
            var receipt = Path.Combine(dir, ".itch", "receipt.json.gz");
            if (!File.Exists(receipt)) continue;
            try
            {
                using var gz = new GZipStream(File.OpenRead(receipt), CompressionMode.Decompress);
                var text = new StringBuilder();
                using (var reader = new StreamReader(gz))
                {
                    var buffer = new char[8192];
                    for (int n; text.Length < 1 << 20 && (n = reader.Read(buffer)) > 0;) text.Append(buffer, 0, n);
                }
                var game = JsonNode.Parse(text.ToString())?["game"];
                if (game?["classification"]?.ToString() is { } kind && kind != "game") continue;
                if (game?["title"]?.ToString() is { } title) Add(r, "itch", "itch:" + game["id"], title, dir);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or System.Text.Json.JsonException or InvalidOperationException)
            {
                r.Notes.Add($"Skipped an unreadable itch receipt in {Path.GetFileName(dir)}.");
            }
        }
    }

    // ------------------------------------------------------------------ Xbox

    static void Xbox(ScanResult r, IScanEnv env)
    {
        foreach (var root in env.Drives.SelectMany(GamingRoots))
        {
            if (!Directory.Exists(root)) continue;
            foreach (var folder in Directory.EnumerateDirectories(root).Take(500))
            {
                var config = new[] { Path.Combine(folder, "Content", "MicrosoftGame.config"), Path.Combine(folder, "MicrosoftGame.config") }.FirstOrDefault(File.Exists);
                if (config is null) continue;
                XElement? game;
                try { game = new FileInfo(config).Length > 1 << 20 ? null : XDocument.Load(config).Root; }
                catch (System.Xml.XmlException) { game = null; }
                if (game is null) { r.Notes.Add($"Skipped an unreadable Xbox game config in {Path.GetFileName(folder)}."); continue; }

                var identity = game.Element("Identity")?.Attribute("Name")?.Value;
                var publisher = game.Element("Identity")?.Attribute("Publisher")?.Value;
                var title = game.Element("ShellVisuals")?.Attribute("DefaultDisplayName")?.Value;
                var app = game.Element("ExecutableList")?.Element("Executable")?.Attribute("Id")?.Value;
                var launch = identity is null || publisher is null || app is null ? null
                    : new LaunchAction("uri", $@"shell:AppsFolder\{identity}_{PublisherId(publisher)}!{app}");
                Add(r, "Xbox", "xbox:" + (identity ?? Path.GetFileName(folder)),
                    title is null || title.StartsWith("ms-resource", StringComparison.Ordinal) ? Path.GetFileName(folder) : title,
                    Path.GetDirectoryName(config), launch);
            }
        }
    }

    /// <summary>Folders named in a drive's .GamingRoot file, where the Xbox app installs; else XboxGames.</summary>
    static IEnumerable<string> GamingRoots(string drive)
    {
        var roots = new List<string>();
        try
        {
            var file = Path.Combine(drive, ".GamingRoot");
            if (File.Exists(file) && new FileInfo(file).Length <= 65536)
            {
                var data = File.ReadAllBytes(file);
                if (data.Length > 8 && Encoding.ASCII.GetString(data, 0, 4) == "RGBX")
                    foreach (var part in Encoding.Unicode.GetString(data, 8, data.Length - 8).Split('\0'))
                        if (part.Trim() is { Length: > 0 } p && !p.Contains('\uFFFD'))
                            roots.Add(Path.Combine(drive, p.TrimStart('\\', '/')));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (roots.Count == 0) roots.Add(Path.Combine(drive, "XboxGames"));
        return roots;
    }

    const string Crockford = "0123456789abcdefghjkmnpqrstvwxyz";

    /// <summary>The 13 characters Windows puts after a package name, worked out from the publisher.</summary>
    public static string PublisherId(string publisher)
    {
        var digest = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        var bits = string.Concat(digest.Take(8).Select(b => Convert.ToString(b, 2).PadLeft(8, '0'))) + "0";
        return string.Concat(Enumerable.Range(0, 13).Select(i => Crockford[Convert.ToInt32(bits.Substring(i * 5, 5), 2)]));
    }
}
