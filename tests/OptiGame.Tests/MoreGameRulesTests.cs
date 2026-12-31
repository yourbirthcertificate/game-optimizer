using System.Globalization;
using System.Text;
using OptiGame.Core;
using OptiGame.Core.Hardware;
using OptiGame.Core.Library;
using OptiGame.Core.Optimize;
using OptiGame.Core.Safety;

namespace OptiGame.Tests;

/// <summary>
/// The built-in rules for games without an engine handler. Every fixture is made up: it copies the shape of the
/// game's settings file, not anyone's real one. The rules' paths are swapped for temporary files.
/// </summary>
[Collection("data dir")]
public sealed class MoreGameRulesTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("optigame-rules-").FullName;
    readonly string? _oldData = AppPaths.Override;
    readonly Func<string?> _oldSteam = RuleSet.SteamRoot;

    public MoreGameRulesTests() => AppPaths.Override = Path.Combine(_root, "data");

    public void Dispose()
    {
        AppPaths.Override = _oldData;
        RuleSet.SteamRoot = _oldSteam;
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>Per rule: the file before, after a preview at 2560x1440 with VSync off and a 162 cap, and a line the player might change later.</summary>
    static readonly Dictionary<string, (DisplayModeChoice Mode, string Before, string After, string Other, string OtherChanged)> Cases = new()
    {
        ["antonblast"] = (DisplayModeChoice.Windowed,
            """{"windowScale":6.0,"subtitles":true,"fullscreen":true,"screenshakeIntensity":0.40000000000000002,"vsync":true,"language":"EN"}""",
            """{"windowScale":6.0,"subtitles":true,"fullscreen":false,"screenshakeIntensity":0.40000000000000002,"vsync":false,"language":"EN"}""",
            "\"language\":\"EN\"", "\"language\":\"NL\""),
        ["project-pitt"] = (DisplayModeChoice.Recommended,
            "[graphics]\n\npreset=\"high\"\nwindow_size=Vector2i(3840, 2160)\nwindow_mode=4\nfps_limit=175\nbrightness=1.0\nvsync=true\n",
            "[graphics]\n\npreset=\"high\"\nwindow_size=Vector2i(3840, 2160)\nwindow_mode=4\nfps_limit=162\nbrightness=1.0\nvsync=false\n",
            "brightness=1.0", "brightness=1.2"),
        ["dungeons-and-degenerate-gamblers"] = (DisplayModeChoice.Windowed,
            "[Settings]\n\nmusic=2\nis_fullscreen=true\nis_fs_exclusive=true\naspect_ratio=\"16:9\"\n",
            "[Settings]\n\nmusic=2\nis_fullscreen=false\nis_fs_exclusive=false\naspect_ratio=\"16:9\"\n",
            "music=2", "music=1"),
        ["binding-of-isaac-rebirth"] = (DisplayModeChoice.Windowed,
            "[Options]\r\nLanguage=0\r\nFullscreen=1\r\nVSync=1\r\nWindowWidth=960\r\n",
            "[Options]\r\nLanguage=0\r\nFullscreen=0\r\nVSync=0\r\nWindowWidth=960\r\n",
            "Language=0", "Language=1"),
        ["rimworld"] = (DisplayModeChoice.Windowed,
            "\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<PrefsData>\r\n  <volumeMaster>0.8</volumeMaster>\r\n  <screenWidth>1920</screenWidth>\r\n  <screenHeight>1080</screenHeight>\r\n  <fullscreen>True</fullscreen>\r\n</PrefsData>",
            "\uFEFF<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<PrefsData>\r\n  <volumeMaster>0.8</volumeMaster>\r\n  <screenWidth>2560</screenWidth>\r\n  <screenHeight>1440</screenHeight>\r\n  <fullscreen>False</fullscreen>\r\n</PrefsData>",
            "<volumeMaster>0.8</volumeMaster>", "<volumeMaster>0.5</volumeMaster>"),
        ["deadlock"] = (DisplayModeChoice.Recommended,
            "\"video.cfg\"\n{\n\t\"Version\"\t\t\"16\"\n\t\"setting.defaultres\"\t\t\"1920\"\n\t\"setting.defaultresheight\"\t\t\"1080\"\n\t\"setting.fullscreen\"\t\t\"0\"\n\t\"setting.nowindowborder\"\t\t\"1\"\n\t\"setting.mat_vsync\"\t\t\"1\"\n\t\"setting.r_citadel_shadow_quality\"\t\t\"1\"\n}\n",
            "\"video.cfg\"\n{\n\t\"Version\"\t\t\"16\"\n\t\"setting.defaultres\"\t\t\"2560\"\n\t\"setting.defaultresheight\"\t\t\"1440\"\n\t\"setting.fullscreen\"\t\t\"1\"\n\t\"setting.nowindowborder\"\t\t\"0\"\n\t\"setting.mat_vsync\"\t\t\"0\"\n\t\"setting.r_citadel_shadow_quality\"\t\t\"1\"\n}\n",
            "shadow_quality\"\t\t\"1\"", "shadow_quality\"\t\t\"2\""),
        ["tiny-glade"] = (DisplayModeChoice.Windowed,
            "(\n    video: (\n        display: (\n            fullscreen: true,\n            allow_exclusive_fullscreen: false,\n            fullscreen_config: Best,\n        ),\n        vsync_enable: true,\n        dof_enable: true,\n        fps_limit: 0.0,\n    ),\n)\n",
            "(\n    video: (\n        display: (\n            fullscreen: false,\n            allow_exclusive_fullscreen: false,\n            fullscreen_config: Best,\n        ),\n        vsync_enable: false,\n        dof_enable: true,\n        fps_limit: 162.0,\n    ),\n)\n",
            "dof_enable: true", "dof_enable: false"),
        ["lethal-league"] = (DisplayModeChoice.Windowed,
            "application : \n{\n  video : \n  {\n    fullscreen = true;\n    fullscreen_mode = 0;\n    fullscreen_resolution_x = 1920;\n    fullscreen_resolution_y = 1080;\n    vsync = true;\n  };\n};\n",
            "application : \n{\n  video : \n  {\n    fullscreen = false;\n    fullscreen_mode = 0;\n    fullscreen_resolution_x = 2560;\n    fullscreen_resolution_y = 1440;\n    vsync = false;\n  };\n};\n",
            "fullscreen_mode = 0", "fullscreen_mode = 1"),
    };

    public static TheoryData<string> Ids
    {
        get { var d = new TheoryData<string>(); foreach (var id in Cases.Keys) d.Add(id); return d; }
    }

    static GameRule Rule(string id)
    {
        var errors = new List<string>();
        var rules = RuleSet.Load(errors);
        Assert.Empty(errors);
        return Assert.Single(rules, r => r.Id == id);
    }

    /// <summary>The game as the rule matches it, with every file of the rule pointed at a temporary copy.</summary>
    (GameInfo Game, GameRule Rule, List<string> Paths) Arrange(string id, string content)
    {
        var rule = Rule(id);
        var install = Directory.CreateDirectory(Path.Combine(_root, id)).FullName;
        var paths = new List<string>();
        for (int i = 0; i < rule.Files.Count; i++)
        {
            var path = Path.Combine(install, i.ToString(CultureInfo.InvariantCulture), Path.GetFileName(rule.Files[i].Path));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));
            rule.Files[i].Path = path;
            paths.Add(path);
        }
        var appId = Assert.Single(rule.Match.SteamAppIds);
        var game = new GameInfo { Id = "steam:" + appId, SteamAppId = appId, Store = "Steam", Name = rule.Name, InstallDir = install, Engine = GameEngine.Unknown };
        return (game, rule, paths);
    }

    static GamePlan Preview(GameInfo game, GameRule rule, DisplayModeChoice mode) => Planner.Plan(game, new HardwareInfo(), new OptimizeRequest
    {
        Display = new DisplayInfo(), Step = QualityStep.High, FpsMode = FpsMode.Custom, FpsCap = 162,
        Resolution = (2560, 1440), DisplayMode = mode, VSync = VSyncChoice.Off,
    }, [rule]);

    static void UnderDutch(Action test)
    {
        var previous = CultureInfo.CurrentCulture;
        try { CultureInfo.CurrentCulture = new CultureInfo("nl-NL"); test(); }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [MemberData(nameof(Ids))]
    public void Apply_writes_only_the_listed_values_and_undo_restores_the_exact_bytes(string id) => UnderDutch(() =>
    {
        var c = Cases[id];
        var (game, rule, paths) = Arrange(id, c.Before);
        var plan = Preview(game, rule, c.Mode);
        Assert.Equal(PlanStatus.Ready, plan.Status);
        Assert.Equal(paths.Count, plan.Files.Count);
        foreach (var edit in plan.Files) Assert.Equal(c.After, Encoding.UTF8.GetString(edit.Updated));

        var applied = Applier.Apply([plan], "fixture");
        Assert.Single(applied.Applied);
        foreach (var path in paths) Assert.Equal(Encoding.UTF8.GetBytes(c.After), File.ReadAllBytes(path));

        var run = Applier.Runs().Single(r => r.Id == applied.RunId);
        Assert.Single(Applier.Restore(Applier.PlanRestore(run), RestoreMode.UndoChanges).Applied);
        foreach (var path in paths) Assert.Equal(Encoding.UTF8.GetBytes(c.Before), File.ReadAllBytes(path));
    });

    [Theory]
    [MemberData(nameof(Ids))]
    public void Undo_keeps_what_the_player_changed_afterwards(string id) => UnderDutch(() =>
    {
        var c = Cases[id];
        var (game, rule, paths) = Arrange(id, c.Before);
        var applied = Applier.Apply([Preview(game, rule, c.Mode)], "fixture");
        foreach (var path in paths)
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(c.After.Replace(c.Other, c.OtherChanged, StringComparison.Ordinal)));

        var run = Applier.Runs().Single(r => r.Id == applied.RunId);
        Assert.Single(Applier.Restore(Applier.PlanRestore(run), RestoreMode.UndoChanges).Applied);
        foreach (var path in paths)
            Assert.Equal(c.Before.Replace(c.Other, c.OtherChanged, StringComparison.Ordinal), Encoding.UTF8.GetString(File.ReadAllBytes(path)));
    });

    [Fact]
    public void Borderless_leaves_a_single_fullscreen_switch_alone()
    {
        var c = Cases["tiny-glade"];
        var (game, rule, _) = Arrange("tiny-glade", c.Before);
        var plan = Preview(game, rule, DisplayModeChoice.Borderless);
        Assert.DoesNotContain(plan.Files.SelectMany(f => f.Changes), x => x.Setting == "fullscreen");
        Assert.Contains(plan.Skipped, s => s.Contains("fullscreen", StringComparison.Ordinal) && s.Contains("borderless", StringComparison.Ordinal));
    }

    [Fact]
    public void Borderless_in_Deadlock_is_a_window_without_a_border()
    {
        var c = Cases["deadlock"];
        var (game, rule, _) = Arrange("deadlock", c.Before.Replace("nowindowborder\"\t\t\"1\"", "nowindowborder\"\t\t\"0\"", StringComparison.Ordinal));
        var changes = Preview(game, rule, DisplayModeChoice.Borderless).Files.Single().Changes;
        Assert.Contains(changes, x => x.Setting == "setting.nowindowborder" && x.NewRaw == "1");
        Assert.DoesNotContain(changes, x => x.Setting == "setting.fullscreen"); // already a window
    }

    [Theory]
    [InlineData("vsync_enable: true,\n        vsync_enable: true,")]   // listed twice
    [InlineData("vsync_enable: Some(true),")]                          // not a plain value
    public void A_line_setting_that_cannot_be_told_apart_is_left_alone(string line)
    {
        var c = Cases["tiny-glade"];
        var (game, rule, _) = Arrange("tiny-glade", c.Before.Replace("vsync_enable: true,", line, StringComparison.Ordinal));
        var plan = Preview(game, rule, c.Mode);
        Assert.DoesNotContain(plan.Files.SelectMany(f => f.Changes), x => x.Setting == "vsync_enable");
        Assert.Contains(plan.Skipped, s => s.Contains("vsync_enable", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("deadlock", "userdata/1/1422450/local/cfg/video.txt")]
    [InlineData("tiny-glade", "Tiny Glade/Steam/76561197960265729/settings.ron")]
    public void The_Steam_account_in_a_path_comes_from_the_one_account_on_this_PC(string id, string tail)
    {
        var login = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "Steam", "config")).FullName, "loginusers.vdf");
        File.WriteAllText(login, """ "users" { "76561197960265729" { "MostRecent" "1" } } """);
        RuleSet.SteamRoot = () => Path.Combine(_root, "Steam");
        var game = new GameInfo { Id = "steam:1", Name = id, Store = "Steam", InstallDir = _root };
        var path = RuleSet.ExpandPath(Assert.Single(Rule(id).Files).Path, game);
        Assert.EndsWith(tail, path.Replace('\\', '/'), StringComparison.Ordinal);

        File.WriteAllText(login, """ "users" { "76561197960265729" {} "76561197960265730" {} } """);
        var (steamGame, rule, _) = (new GameInfo { Id = "steam:" + id, SteamAppId = Rule(id).Match.SteamAppIds[0], Name = id, Store = "Steam", InstallDir = _root }, Rule(id), 0);
        var plan = Preview(steamGame, rule, DisplayModeChoice.Windowed);
        Assert.Empty(plan.Files);
        Assert.Equal(SkipKind.LocationNotFound, plan.SkipKind);
        Assert.Contains(plan.Skipped, s => s.Contains("Steam account", StringComparison.Ordinal));
    }
}
