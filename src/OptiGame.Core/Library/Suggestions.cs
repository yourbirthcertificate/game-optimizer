using System.Text;
using System.Text.RegularExpressions;

namespace OptiGame.Core.Library;

/// <summary>Something that looks like a game but that no launcher lists.</summary>
public sealed record Suggestion(string Name, string Folder, string Evidence);

/// <summary>
/// Looks through installed programs and Start menu shortcuts. Port of Game Spec Check's discovery/generic.py.
/// What it finds is offered, never added: a wrong guess in the library would be boosted like a game.
/// </summary>
public static partial class Suggestions
{
    [GeneratedRegex(@"runtime|directx|visual c\+\+|\.net|framework|driver|launcher|uninstall|setup|installer|updater|\bupdate\b|helper|service|" +
        @"crash ?report|anti-?cheat|battleye|overlay|vcredist|physx|nvidia|geforce|^steam$|social club|amd software|radeon software|intel|" +
        @"epic games|epic online|ubisoft connect|uplay|\bea app\b|ea desktop|\borigin\b|gog galaxy|battle\.net|\bitch\b|xbox|game bar|discord|" +
        @"\bobs\b|afterburner|rivatuner|\bmanual\b|readme|documentation|\bconfig(uration)?\b|\bsettings\b|\bhelp\b|website|support|register",
        RegexOptions.IgnoreCase)]
    private static partial Regex NotAGame();

    static readonly HashSet<string> MarkerFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "unityplayer.dll", "gameassembly.dll", "steam_api.dll", "steam_api64.dll", "eossdk-win64-shipping.dll", "eossdk-win32-shipping.dll",
        "galaxy.dll", "galaxy64.dll", "binkw32.dll", "binkw64.dll", "bink2w32.dll", "bink2w64.dll", "fmod.dll", "fmod64.dll", "fmodex.dll",
        "fmodex64.dll", "fmodstudio.dll", "fmodstudio64.dll", "physxloader.dll", "physx3_x64.dll", "physx3_x86.dll", "nvngx_dlss.dll",
        "libxess.dll", "amd_fidelityfx_dx12.dll", "discord_game_sdk.dll", "renpy.exe", "data.win", "game.rgss3a", "game.rgssad",
        "uplay_r1_loader64.dll", "steam_appid.txt", "goggame.dll",
    };
    static readonly string[] MarkerSuffixes = { ".pck", ".upk", ".bsa", ".ba2", ".vpk", ".forge", ".rpa", ".wad" };
    // Apps built on a browser engine ship these; with them, only real engine files count.
    static readonly string[] BrowserFiles = { "chrome_100_percent.pak", "resources.pak", "cef.pak", "libcef.dll", "icudtl.dat", "snapshot_blob.bin", "v8_context_snapshot.bin" };
    static readonly HashSet<string> BinFolders = new(StringComparer.OrdinalIgnoreCase) { "bin", "bin64", "binaries", "win64", "x64", "game", "engine" };

    static List<string> List(Func<IEnumerable<string>> read)
    {
        try { return read().Take(400).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return new(); }
    }

    static bool IsMarker(string name) => MarkerFiles.Contains(name) || MarkerSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>Game-only files in a folder or one level down in a bin folder. Reads directory listings only.</summary>
    public static IReadOnlyList<string> Markers(string folder)
    {
        var files = List(() => Directory.EnumerateFiles(folder)).Select(f => Path.GetFileName(f)).ToList();
        var dirs = List(() => Directory.EnumerateDirectories(folder));
        bool unreal = Directory.Exists(Path.Combine(folder, "Engine", "Binaries"));
        if (files.Any(f => BrowserFiles.Contains(f, StringComparer.OrdinalIgnoreCase)) && !unreal &&
            !files.Any(f => f.Equals("unityplayer.dll", StringComparison.OrdinalIgnoreCase) || f.Equals("gameassembly.dll", StringComparison.OrdinalIgnoreCase)))
            return Array.Empty<string>();

        var found = new SortedSet<string>(files.Where(IsMarker), StringComparer.OrdinalIgnoreCase);
        if (unreal) found.Add("Engine/Binaries");
        foreach (var dir in dirs)
        {
            var name = Path.GetFileName(dir);
            bool data = name.EndsWith("_data", StringComparison.OrdinalIgnoreCase);
            if (data && File.Exists(Path.Combine(dir, "globalgamemanagers"))) found.Add(name + "/globalgamemanagers");
            if (!data && !BinFolders.Contains(name)) continue;
            foreach (var file in List(() => Directory.EnumerateFiles(dir)))
                if (IsMarker(Path.GetFileName(file))) found.Add(name + "/" + Path.GetFileName(file));
        }
        return found.Take(8).ToList();
    }

    public static IReadOnlyList<Suggestion> Find(IScanEnv env, IEnumerable<GameInfo> library)
    {
        var known = library.Select(g => LibraryScanner.NormalizeDir(g.InstallDir) + "\\").ToList();
        var found = new Dictionary<string, Suggestion>(StringComparer.OrdinalIgnoreCase);

        void Offer(string name, string folder, string from)
        {
            name = Launchers.Clean(name);
            if (name.Length == 0 || NotAGame().IsMatch(name) || Launchers.NotAGame().IsMatch(name) || !Launchers.IsGameFolder(folder) || !Directory.Exists(folder)) return;
            var key = LibraryScanner.NormalizeDir(folder) + "\\";
            // Inside a known game, or holding one: either way it is already covered.
            if (found.ContainsKey(key) || known.Any(k => key.StartsWith(k, StringComparison.Ordinal) || k.StartsWith(key, StringComparison.Ordinal))) return;
            var markers = Markers(folder);
            if (markers.Count > 0) found[key] = new(name, folder.TrimEnd('\\', '/'), $"{from} with game files ({string.Join(", ", markers.Take(2))}).");
        }

        foreach (var (_, v) in Launchers.Installed(env))
        {
            string? Text(string n) => v.TryGetValue(n, out var value) ? value.ToString() : null;
            if (Text("DisplayName") is not { } name || Text("SystemComponent") == "1" || Text("ParentKeyName") is not null) continue;
            if (NotAGame().IsMatch(Text("Publisher") ?? "")) continue;
            var folder = Text("InstallLocation")?.Trim('"');
            if (string.IsNullOrWhiteSpace(folder) && Text("DisplayIcon")?.Split(',')[0].Trim('"') is { } icon && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                folder = Path.GetDirectoryName(icon);
            if (!string.IsNullOrWhiteSpace(folder) && !folder.Contains('\0')) Offer(name, folder, "Installed program");
        }

        foreach (var menu in new[] { env.ProgramData, env.AppData })
        {
            var top = Path.Combine(menu, "Microsoft", "Windows", "Start Menu", "Programs");
            if (!Directory.Exists(top)) continue;
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            foreach (var lnk in Directory.EnumerateFiles(top, "*.lnk", options).Take(3000))
                if (LinkTarget(lnk) is { } exe && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(exe) && Path.GetDirectoryName(exe) is { } folder)
                    Offer(Path.GetFileNameWithoutExtension(lnk), folder, "Start menu shortcut to a folder");
        }
        return found.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The local target of a .lnk file, read as data: the shortcut is never opened through the shell.</summary>
    public static string? LinkTarget(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 65536) return null;
            var data = File.ReadAllBytes(path);
            if (data.Length < 0x4C || BitConverter.ToInt32(data, 0) != 0x4C) return null;
            int flags = BitConverter.ToInt32(data, 0x14), at = 0x4C;
            if ((flags & 1) != 0) at += 2 + BitConverter.ToUInt16(data, at);   // the shell item list
            if ((flags & 2) == 0) return null;
            int header = BitConverter.ToInt32(data, at + 4), kind = BitConverter.ToInt32(data, at + 8);
            if ((kind & 1) == 0) return null;                                  // not on a local drive
            if (header >= 0x24 && BitConverter.ToInt32(data, at + 28) is var wide and > 0)
            {
                int end = at + wide;
                while (end + 1 < data.Length && (data[end] != 0 || data[end + 1] != 0)) end += 2;
                return Encoding.Unicode.GetString(data, at + wide, end - (at + wide)) is { Length: > 0 } u ? u : null;
            }
            string Read(int offset)
            {
                int start = at + offset, end = Array.IndexOf(data, (byte)0, start);
                return Encoding.Latin1.GetString(data, start, end - start);
            }
            var suffix = BitConverter.ToInt32(data, at + 24);
            var target = Read(BitConverter.ToInt32(data, at + 16)) + (suffix > 0 ? Read(suffix) : "");
            return target.Length > 0 ? target : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or OverflowException) { return null; }
    }
}
