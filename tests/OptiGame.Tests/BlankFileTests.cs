using System.Text;
using System.Text.Json;
using OptiGame.Core.Hardware;
using OptiGame.Core.Library;
using OptiGame.Core.Optimize;
using OptiGame.Core.Safety;

namespace OptiGame.Tests;

/// <summary>A crash can leave a file at its full length holding only zero bytes. Temp folders only.</summary>
[Collection("data dir")]
public sealed class BlankFileTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-blank-" + Guid.NewGuid().ToString("N"));
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly string _oldLocal = Planner.LocalAppData;
    readonly string _oldRoaming = Planner.RoamingAppData;
    readonly string _oldProfile = Planner.ZomboidUserProfile;
    readonly Func<string?> _oldSteamRoot = Planner.CounterStrikeSteamRoot;

    public BlankFileTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", Path.Combine(_root, "data"));
        Planner.LocalAppData = Path.Combine(_root, "local");
        Planner.RoamingAppData = Path.Combine(_root, "roaming");
        Planner.ZomboidUserProfile = Path.Combine(_root, "profile");
        Planner.CounterStrikeSteamRoot = () => Path.Combine(_root, "Steam");
    }

    public void Dispose()
    {
        Planner.LocalAppData = _oldLocal;
        Planner.RoamingAppData = _oldRoaming;
        Planner.ZomboidUserProfile = _oldProfile;
        Planner.CounterStrikeSteamRoot = _oldSteamRoot;
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ------------------------------------------------------------------ preview

    [Theory]
    [InlineData("unreal")]
    [InlineData("source")]
    [InlineData("redengine")]
    [InlineData("rule")]
    [InlineData("eldenring")]
    [InlineData("helldivers")]
    [InlineData("zomboid")]
    [InlineData("counterstrike2")]
    public void A_blank_settings_file_is_skipped_with_a_plain_reason(string kind)
    {
        var (game, file, rules) = Fixture(kind);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[512]);
        var hardware = new HardwareInfo { NativeWidth = 1920, NativeHeight = 1080 };

        var plan = Planner.Plan(game, hardware, OptimizeRequest.Default(hardware, QualityStep.High), rules);

        Assert.Equal(PlanStatus.Skipped, plan.Status);
        Assert.Equal(SkipKind.Blank, plan.SkipKind);
        Assert.Equal("Settings file is blank", plan.SkipText);
        Assert.Empty(plan.Files);
        Assert.Equal($"{Path.GetFileName(file)} is blank (only zero bytes), probably after a crash. " +
                     "The game or a backup under History and restore can recreate it.", Assert.Single(plan.Skipped));
        Assert.Contains(PlanAction.LaunchOnceAndRescan, plan.Actions);
        Assert.Contains(PlanAction.OpenSettingsFolder, plan.Actions);
        Assert.DoesNotContain(PlanAction.AddRule, plan.Actions);
        Assert.Equal(new byte[512], File.ReadAllBytes(file));
    }

    (GameInfo game, string file, List<GameRule> rules) Fixture(string kind)
    {
        var install = Directory.CreateDirectory(Path.Combine(_root, "install-" + kind)).FullName;
        GameInfo Game(string id, GameEngine engine = GameEngine.Unknown, string? detail = null, string? appId = null) =>
            new() { Id = id, Name = kind, Store = "Steam", InstallDir = install, Engine = engine, EngineDetail = detail, SteamAppId = appId };
        var none = new List<GameRule>();
        switch (kind)
        {
            case "unreal":
                return (Game("test:u", GameEngine.Unreal, "BlankFixtureGame"),
                    Path.Combine(Planner.LocalAppData, "BlankFixtureGame", "Saved", "Config", "Windows", "GameUserSettings.ini"), none);
            case "source":
                return (Game("test:s", GameEngine.Source, "fixture"), Path.Combine(install, "fixture", "cfg", "video.txt"), none);
            case "redengine":
                return (Game("test:r", GameEngine.RedEngine),
                    Path.Combine(Planner.LocalAppData, "CD Projekt Red", "Cyberpunk 2077", "UserSettings.json"), none);
            case "rule":
                var rule = new GameRule
                {
                    Id = "blank", ReplaceEngineHandler = true,
                    Match = new RuleMatch { InstallDirs = { "install-rule" } },
                    Files = { new RuleFile { Format = "json", Path = @"{install}\settings.json", Set = { ["a"] = JsonSerializer.SerializeToElement(1) } } },
                };
                return (Game("test:j"), Path.Combine(install, "settings.json"), [rule]);
            case "eldenring":
                return (Game("steam:1245620", appId: "1245620"), Path.Combine(Planner.RoamingAppData, "EldenRing", "GraphicsConfig.xml"), none);
            case "helldivers":
                return (Game("steam:553850", appId: "553850"),
                    Path.Combine(Planner.RoamingAppData, "Arrowhead", "Helldivers2", "user_settings.config"), none);
            case "zomboid":
                return (Game("steam:108600", appId: "108600"), Path.Combine(Planner.ZomboidUserProfile, "Zomboid", "options.ini"), none);
            default:
                var config = Directory.CreateDirectory(Path.Combine(_root, "Steam", "config")).FullName;
                File.WriteAllText(Path.Combine(config, "loginusers.vdf"), """ "users" { "76561197960265729" { "MostRecent" "1" } } """);
                return (Game("steam:730", GameEngine.Source2, appId: "730"),
                    Path.Combine(_root, "Steam", "userdata", "1", "730", "local", "cfg", "cs2_video.txt"), none);
        }
    }

    // ------------------------------------------------------------------ restore

    static readonly byte[] Original = Encoding.UTF8.GetBytes("original contents");
    static readonly byte[] Updated = Encoding.UTF8.GetBytes("updated contents");

    (string file, string runId) Applied(string format)
    {
        var file = Path.Combine(_root, "settings.dat");
        File.WriteAllBytes(file, Original);
        var game = new GameInfo { Id = "test:1", Name = "Test Game", InstallDir = Path.Combine(_root, "game"), Store = "Test" };
        Directory.CreateDirectory(game.InstallDir);
        var plan = new GamePlan { Game = game, Step = QualityStep.High, Status = PlanStatus.Ready };
        var edit = new FileEdit { Path = file, Original = Original, Updated = Updated, Format = format };
        edit.Changes.Add(new SettingChange("x", "1", "2") { Locator = format + "|x", OldRaw = "1", NewRaw = "2" });
        plan.Files.Add(edit);
        return (file, Applier.Apply([plan], "test").RunId!);
    }

    static BackupRun Run(string id) => Applier.Runs().Single(r => r.Id == id);

    [Theory]
    [InlineData("ini")]
    [InlineData("kv")]
    [InlineData("json")]
    [InlineData("red")]
    [InlineData("gvas")]
    [InlineData("xml")]
    [InlineData("sjson")]
    [InlineData("flat-ini")]
    public void A_full_restore_replaces_a_blank_settings_file(string format)
    {
        var (file, runId) = Applied(format);
        var blank = new byte[Updated.Length];
        File.WriteAllBytes(file, blank);

        var plan = Applier.PlanRestore(Run(runId));
        var item = Assert.Single(plan.Items);
        Assert.False(item.CanUndoChanges);
        Assert.Equal("the file is blank (only zero bytes), probably after a crash; only the full backup can be put back", item.WhyNoUndo);

        var undo = Applier.Restore(plan, RestoreMode.UndoChanges);
        Assert.Empty(undo.Applied);
        Assert.Single(undo.Refused);
        Assert.Equal(blank, File.ReadAllBytes(file));

        var full = Applier.Restore(Applier.PlanRestore(Run(runId)), RestoreMode.FullBackup);
        Assert.Empty(full.Errors);
        Assert.Single(full.Applied);
        Assert.Equal(Original, File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData(false, RestoreMode.FullBackup)]
    [InlineData(false, RestoreMode.UndoChanges)]
    [InlineData(true, RestoreMode.FullBackup)]
    [InlineData(true, RestoreMode.UndoChanges)]
    public void A_blank_backup_is_never_written_over_the_settings_file(bool fileBlankToo, RestoreMode mode)
    {
        var (file, runId) = Applied("ini");
        var run = Run(runId);
        File.WriteAllBytes(Path.Combine(run.Dir, run.Entries[0].BackupFile!), new byte[Original.Length]);
        if (fileBlankToo) File.WriteAllBytes(file, new byte[Updated.Length]);
        var before = File.ReadAllBytes(file);

        var plan = Applier.PlanRestore(run);
        var item = Assert.Single(plan.Items);
        Assert.Null(item.BackupBytes);
        Assert.False(item.CanUndoChanges);
        Assert.Equal("the backup file is blank (only zero bytes), probably after a crash", item.WhyNoUndo);

        var result = Applier.Restore(plan, mode);
        Assert.Empty(result.Applied);
        Assert.DoesNotContain("full restore", Assert.Single(result.Refused), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, File.ReadAllBytes(file));
    }
}
