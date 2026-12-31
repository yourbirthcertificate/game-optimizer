using System.Text;
using OptiGame.Core.Hardware;
using OptiGame.Core.Library;
using OptiGame.Core.Live;
using OptiGame.Core.Optimize;
using OptiGame.Core.Rules;
using OptiGame.Core.Safety;

namespace OptiGame.Tests;

/// <summary>What reaches the disk, and in which order. Temp data folder and fake game folder only.</summary>
[Collection("data dir")]
public sealed class DurableWriteTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-durable-" + Guid.NewGuid().ToString("N"));
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly List<string> _flushed = new();
    Action<string>? _atFlush;

    public DurableWriteTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", Path.Combine(_root, "data"));
        DurableFile.Flushed += Record;
    }

    public void Dispose()
    {
        DurableFile.Flushed -= Record;
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    /// <summary>Other test classes run in parallel, so only paths under this test's folder count.</summary>
    void Record(string path)
    {
        if (!path.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) return;
        _flushed.Add(Path.GetFileName(path));
        _atFlush?.Invoke(Path.GetFileName(path));
    }

    GamePlan PlanFor(string file, string newText)
    {
        var game = new GameInfo { Id = "test:1", Name = "Test Game", InstallDir = Path.Combine(_root, "game"), Store = "Test" };
        Directory.CreateDirectory(game.InstallDir);
        var plan = new GamePlan { Game = game, Step = QualityStep.High, Status = PlanStatus.Ready };
        var edit = new FileEdit { Path = file, Original = File.ReadAllBytes(file), Updated = Encoding.UTF8.GetBytes(newText), Format = "ini" };
        edit.Changes.Add(new SettingChange("x", "1", "2") { Locator = "ini|A|x", OldRaw = "1", NewRaw = "2" });
        plan.Files.Add(edit);
        return plan;
    }

    string Settings()
    {
        var file = Path.Combine(_root, "settings.ini");
        File.WriteAllText(file, "[A]\nx=1\n");
        return file;
    }

    [Fact]
    public void Apply_has_the_backup_and_manifest_on_disk_before_the_settings_file_is_replaced()
    {
        var file = Settings();
        string? targetAtLastFlush = null, backupAtLastFlush = null, manifestAtLastFlush = null;
        _atFlush = name =>
        {
            if (name != "settings.ini.gameopt-tmp") return;
            var run = Assert.Single(Applier.Runs());
            targetAtLastFlush = File.ReadAllText(file);
            manifestAtLastFlush = File.ReadAllText(Path.Combine(run.Dir, "manifest.json"));
            backupAtLastFlush = File.ReadAllText(Path.Combine(run.Dir, run.Entries[0].BackupFile!));
        };

        var result = Applier.Apply([PlanFor(file, "[A]\nx=2\n")], "test");

        Assert.Empty(result.Errors);
        Assert.Equal(["001-settings.ini", "manifest.json.tmp", "settings.ini.gameopt-tmp"], _flushed);
        Assert.Equal("[A]\nx=1\n", targetAtLastFlush);
        Assert.Equal("[A]\nx=1\n", backupAtLastFlush);
        Assert.Contains("001-settings.ini", manifestAtLastFlush);
        Assert.Equal("[A]\nx=2\n", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(RestoreMode.FullBackup)]
    [InlineData(RestoreMode.UndoChanges)]
    public void Restore_has_its_safety_backup_and_manifest_on_disk_before_the_settings_file_is_replaced(RestoreMode mode)
    {
        var file = Settings();
        var applied = Applier.Apply([PlanFor(file, "[A]\nx=2\n")], "test");
        var plan = Applier.PlanRestore(Applier.Runs().Single(r => r.Id == applied.RunId));
        _flushed.Clear();
        string? targetAtLastFlush = null;
        _atFlush = name => { if (name == "settings.ini.gameopt-tmp") targetAtLastFlush = File.ReadAllText(file); };

        var result = Applier.Restore(plan, mode);

        Assert.Empty(result.Errors);
        Assert.Equal(["001-settings.ini", "manifest.json.tmp", "settings.ini.gameopt-tmp"], _flushed);
        Assert.Equal("[A]\nx=2\n", targetAtLastFlush);
        Assert.Equal("[A]\nx=1\n", File.ReadAllText(file));
    }

    [Fact]
    public void Preferences_reach_the_disk_before_they_replace_the_old_file()
    {
        new Prefs().Save();
        Assert.Equal(["prefs.json.tmp"], _flushed);
    }

    [Fact]
    public void The_copy_of_old_preferences_reaches_the_disk()
    {
        Directory.CreateDirectory(Path.Combine(_root, "data"));
        File.WriteAllText(Path.Combine(_root, "data", "prefs.json"), """{ "Version": 1 }""");
        Prefs.Load(keepV1Copy: true);
        Assert.Equal(["prefs.json.v1.bak.tmp"], _flushed);
        Assert.Equal("""{ "Version": 1 }""", File.ReadAllText(Path.Combine(_root, "data", "prefs.json.v1.bak")));
    }

    [Fact]
    public void An_import_writes_its_safety_copy_and_the_new_preferences_to_disk()
    {
        new Prefs().Save();
        var plan = PrefsTransfer.Analyze(PrefsTransfer.Export(new Prefs()), new Prefs(), ImportMode.Replace,
            ConflictPolicy.TakeImported, existingRules: new Dictionary<string, string>());
        Assert.True(plan.CanApply);
        plan.RulesToWrite["a"] = """{ "id": "a" }""";
        _flushed.Clear();

        PrefsTransfer.Apply(plan);

        Assert.Equal(["prefs.json.before-import.tmp", "prefs.json.tmp", "a.json.tmp"], _flushed);
    }

    [Fact]
    public void Live_settings_reach_the_disk_before_they_replace_the_old_file()
    {
        new LiveStore(Path.Combine(_root, "data")).Save();
        Assert.Equal(["live.json.tmp"], _flushed);
    }

    [Fact]
    public void A_saved_rule_reaches_the_disk_and_an_existing_rule_is_replaced_whole()
    {
        var path = RuleBuilder.Save("""{ "id": "a" }""", "a");
        RuleBuilder.Save("""{ "id": "b" }""", "a", overwrite: true);
        Assert.Equal(["a.json.tmp", "a.json.tmp"], _flushed);
        Assert.Equal("""{ "id": "b" }""", File.ReadAllText(path));
        Assert.Throws<IOException>(() => RuleBuilder.Save("{}", "a"));
    }
}
