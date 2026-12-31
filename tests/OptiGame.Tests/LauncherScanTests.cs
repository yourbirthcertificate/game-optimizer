using System.IO.Compression;
using System.Text;
using OptiGame.Core.Library;

namespace OptiGame.Tests;

/// <summary>The other launchers, read from a made-up registry and temporary folders.</summary>
public sealed class LauncherScanTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));
    readonly FakeEnv _env;

    public LauncherScanTests()
    {
        Directory.CreateDirectory(_root);
        _env = new FakeEnv(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    sealed class FakeEnv(string root) : IScanEnv
    {
        public Dictionary<string, Dictionary<string, object>> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);
        public void Key(string path, params (string, object)[] values) => Keys[path] = values.ToDictionary(v => v.Item1, v => v.Item2, StringComparer.OrdinalIgnoreCase);
        public IReadOnlyDictionary<string, object> Values(bool user, string path) =>
            Keys.TryGetValue((user ? @"HKCU\" : @"HKLM\") + path, out var v) ? v : new Dictionary<string, object>();
        public IReadOnlyList<string> SubKeys(bool user, string path)
        {
            var prefix = (user ? @"HKCU\" : @"HKLM\") + path + @"\";
            return Keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select(k => k[prefix.Length..].Split('\\')[0]).Distinct().ToList();
        }
        public IReadOnlyList<string> Drives => new[] { Path.Combine(root, "drive") };
        public string AppData => Path.Combine(root, "appdata");
        public string ProgramData => Path.Combine(root, "programdata");
    }

    const string Uninstall = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    string Folder(params string[] parts)
    {
        var dir = Path.Combine(new[] { _root }.Concat(parts).ToArray());
        Directory.CreateDirectory(dir);
        return dir;
    }

    static void Write(string path, string text = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    ScanResult Scan()
    {
        var r = new ScanResult();
        Launchers.Scan(r, _env);
        return r;
    }

    [Fact]
    public void Ubisoft_games_come_from_their_install_records()
    {
        var dir = Folder("drive", "games", "Far Game");
        _env.Key(@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\635", ("InstallDir", dir + "/"));
        _env.Key(Uninstall + @"\Uplay Install 635", ("DisplayName", "Far Game"));
        var game = Assert.Single(Scan().Games);
        Assert.Equal(("ubisoft:635", "Far Game", "Ubisoft"), (game.Id, game.Name, game.Store));
        Assert.Equal("uplay://launch/635/0", game.Launch!.Target);
    }

    [Fact]
    public void EA_games_need_EAs_own_install_data_so_the_launcher_is_not_listed()
    {
        var game = Folder("drive", "EA Games", "Racer");
        Write(Path.Combine(game, "__Installer", "installerdata.xml"), "<x/>");
        _env.Key(Uninstall + @"\{a}", ("DisplayName", "Racer"), ("InstallLocation", game), ("Publisher", "Electronic Arts"));
        _env.Key(Uninstall + @"\{b}", ("DisplayName", "EA app"), ("InstallLocation", Folder("drive", "EA app")), ("Publisher", "Electronic Arts"),
            ("UninstallString", "EAInstaller.exe"));
        var found = Assert.Single(Scan().Games);
        Assert.Equal(("ea:{a}", "Racer", "EA"), (found.Id, found.Name, found.Store));
    }

    [Fact]
    public void BattleNet_games_are_the_ones_it_uninstalls_by_product_id()
    {
        var dir = Folder("drive", "Games", "Hearth");
        _env.Key(Uninstall + @"\Hearth", ("DisplayName", "Hearth"), ("InstallLocation", dir), ("UninstallString", @"""C:\ProgramData\Battle.net\Agent\Blizzard Uninstaller.exe"" --uid=hs_beta"));
        _env.Key(Uninstall + @"\Battle.net", ("DisplayName", "Battle.net"), ("InstallLocation", Folder("drive", "bnet")), ("UninstallString", "battle.net --uid=battle.net"));
        var game = Assert.Single(Scan().Games);
        Assert.Equal(("battlenet:hs_beta", "Battle.net"), (game.Id, game.Store));
        Assert.Null(game.Launch);
    }

    [Theory]
    [InlineData("game", 1)]
    [InlineData("tool", 0)]
    public void Itch_games_come_from_their_install_receipts(string kind, int expected)
    {
        var dir = Folder("appdata", "itch", "apps", "tiny");
        var receipt = Path.Combine(dir, ".itch", "receipt.json.gz");
        Directory.CreateDirectory(Path.GetDirectoryName(receipt)!);
        using (var gz = new GZipStream(File.Create(receipt), CompressionMode.Compress))
            gz.Write(Encoding.UTF8.GetBytes($$$"""{"game":{"id":42,"title":"Tiny","classification":"{{{kind}}}"}}"""));
        Assert.Equal(expected, Scan().Games.Count);
    }

    [Fact]
    public void Xbox_games_are_the_folders_with_a_game_config()
    {
        var content = Folder("drive", "XboxGames", "Halo", "Content");
        Write(Path.Combine(content, "MicrosoftGame.config"), """
            <Game><Identity Name="Studio.Halo" Publisher="CN=Studio" /><ShellVisuals DefaultDisplayName="Halo" />
            <ExecutableList><Executable Name="halo.exe" Id="Game" /></ExecutableList></Game>
            """);
        Folder("drive", "XboxGames", "GameSave");
        var game = Assert.Single(Scan().Games);
        Assert.Equal(("xbox:Studio.Halo", "Halo", "Xbox", content), (game.Id, game.Name, game.Store, game.InstallDir));
        Assert.StartsWith(@"shell:AppsFolder\Studio.Halo_", game.Launch!.Target);
        Assert.EndsWith("!Game", game.Launch.Target);
    }

    [Fact]
    public void The_publisher_id_matches_Windows() =>
        Assert.Equal("8wekyb3d8bbwe", Launchers.PublisherId("CN=Microsoft Corporation, O=Microsoft Corporation, L=Redmond, S=Washington, C=US"));

    [Fact]
    public void A_broken_record_skips_only_itself()
    {
        Write(Path.Combine(Folder("drive", "XboxGames", "Broken", "Content"), "MicrosoftGame.config"), "<Game");
        var dir = Folder("drive", "games", "Far Game");
        _env.Key(@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\635", ("InstallDir", dir));
        _env.Key(@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\636", ("InstallDir", "\0bad"));
        Assert.Single(Scan().Games);
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"D:\")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Program Files (x86)\")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"C:\Users")]
    public void A_folder_that_holds_far_more_than_a_game_is_refused(string dir) => Assert.False(Launchers.IsGameFolder(dir));

    [Fact]
    public void An_ordinary_game_folder_is_accepted() => Assert.True(Launchers.IsGameFolder(@"D:\Games\Halo"));

    // ------------------------------------------------------------------ suggestions

    [Fact]
    public void A_program_with_game_files_is_offered_and_one_without_is_not()
    {
        var game = Folder("drive", "Indie");
        Write(Path.Combine(game, "UnityPlayer.dll"));
        var app = Folder("drive", "Editor");
        Write(Path.Combine(app, "app.dll"));
        _env.Key(Uninstall + @"\indie", ("DisplayName", "Indie Quest"), ("InstallLocation", game));
        _env.Key(Uninstall + @"\app", ("DisplayName", "Photo Thing"), ("InstallLocation", app));
        var found = Assert.Single(Suggestions.Find(_env, Array.Empty<GameInfo>()));
        Assert.Equal(("Indie Quest", game), (found.Name, found.Folder));
        Assert.Contains("UnityPlayer.dll", found.Evidence);
    }

    [Fact]
    public void A_browser_based_app_is_not_a_game_even_with_a_game_like_file()
    {
        var app = Folder("drive", "Peripheral");
        Write(Path.Combine(app, "resources.pak"));
        Write(Path.Combine(app, "fmod.dll"));
        Assert.Empty(Suggestions.Markers(app));
    }

    [Fact]
    public void Known_games_and_tools_are_not_offered()
    {
        var known = Folder("drive", "Known");
        Write(Path.Combine(known, "steam_api64.dll"));
        var tool = Folder("drive", "Tool");
        Write(Path.Combine(tool, "steam_api64.dll"));
        _env.Key(Uninstall + @"\known", ("DisplayName", "Known"), ("InstallLocation", known));
        _env.Key(Uninstall + @"\tool", ("DisplayName", "Some Game Launcher"), ("InstallLocation", tool));
        var library = new[] { new GameInfo { Id = "steam:1", Name = "Known", InstallDir = known, Store = "Steam" } };
        Assert.Empty(Suggestions.Find(_env, library));
    }

    [Fact]
    public void A_Start_menu_shortcut_to_a_game_is_offered()
    {
        var game = Folder("drive", "Shortcut Game");
        var exe = Path.Combine(game, "play.exe");
        Write(exe);
        Write(Path.Combine(game, "steam_api.dll"));
        var lnk = Path.Combine(Folder("appdata", "Microsoft", "Windows", "Start Menu", "Programs"), "Shortcut Game.lnk");
        File.WriteAllBytes(lnk, Link(exe));
        Assert.Equal(exe, Suggestions.LinkTarget(lnk));
        Assert.Equal("Shortcut Game", Assert.Single(Suggestions.Find(_env, Array.Empty<GameInfo>())).Name);
    }

    [Fact]
    public void A_damaged_shortcut_has_no_target()
    {
        var lnk = Path.Combine(_root, "bad.lnk");
        File.WriteAllBytes(lnk, new byte[] { 0x4C, 0, 0, 0, 9, 9 });
        Assert.Null(Suggestions.LinkTarget(lnk));
    }

    /// <summary>The smallest shell link with a local target: header, then LinkInfo with a base path.</summary>
    static byte[] Link(string target)
    {
        var path = Encoding.Latin1.GetBytes(target + "\0");
        var data = new MemoryStream();
        var w = new BinaryWriter(data);
        var header = new byte[0x4C];
        header[0] = 0x4C;
        header[0x14] = 0x02;   // has LinkInfo
        w.Write(header);
        const int size = 0x1C;
        w.Write(size + path.Length + 1);   // LinkInfoSize
        w.Write(size);                     // header size
        w.Write(1);                        // local base path
        w.Write(0);
        w.Write(size);                     // LocalBasePathOffset
        w.Write(0);
        w.Write(size + path.Length);       // suffix: empty
        w.Write(path);
        w.Write((byte)0);
        return data.ToArray();
    }
}
