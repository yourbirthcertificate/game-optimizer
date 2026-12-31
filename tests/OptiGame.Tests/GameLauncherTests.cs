using OptiGame.Core.Library;

namespace OptiGame.Tests;

/// <summary>What Play may start. Nothing here starts anything.</summary>
public sealed class GameLauncherTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));

    public GameLauncherTests() => Directory.CreateDirectory(_root);
    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    GameInfo Game(string? kind, string target) => new()
    {
        Id = "t:1", Name = "Test", InstallDir = Path.Combine(_root, "game"), Store = "Steam",
        Launch = kind is null ? null : new(kind, target),
    };

    [Theory]
    [InlineData("steam://rungameid/1091500")]
    [InlineData("uplay://launch/635/0")]
    [InlineData("com.epicgames.launcher://apps/ns%3Acat%3AFortnite?action=launch&silent=true")]
    [InlineData("shell:AppsFolder\\Studio.Game_8wekyb3d8bbwe!Game")]
    public void A_launchers_own_action_is_started(string target)
    {
        var command = GameLauncher.Command(Game("uri", target))!;
        Assert.Equal(target, command.FileName);
        Assert.True(command.UseShellExecute);
        Assert.Empty(command.Arguments);
    }

    [Theory]
    [InlineData("steam://rungameid/1091500 -dev")]
    [InlineData("steam://install/1091500")]
    [InlineData("https://example.com/")]
    [InlineData("shell:AppsFolder\\x!y\\..\\..\\cmd.exe")]
    [InlineData("cmd.exe /c del")]
    public void Anything_else_stored_as_an_action_is_refused(string target) => Assert.Null(GameLauncher.Command(Game("uri", target)));

    [Fact]
    public void An_exe_must_exist_inside_the_games_folder()
    {
        var inside = Path.Combine(_root, "game", "bin", "game.exe");
        var outside = Path.Combine(_root, "other.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(inside)!);
        File.WriteAllText(inside, "");
        File.WriteAllText(outside, "");

        var command = GameLauncher.Command(Game("exe", inside))!;
        Assert.Equal((inside, Path.GetDirectoryName(inside)), (command.FileName, command.WorkingDirectory));
        Assert.Null(GameLauncher.Command(Game("exe", outside)));
        Assert.Null(GameLauncher.Command(Game("exe", Path.Combine(_root, "game", "..", "other.exe"))));
        Assert.Null(GameLauncher.Command(Game("exe", Path.Combine(_root, "game", "missing.exe"))));
    }

    [Fact]
    public void No_known_way_means_no_Play() => Assert.Null(GameLauncher.Command(Game(null, "")));

    [Fact]
    public void Epics_action_needs_all_three_ids()
    {
        Assert.Equal("com.epicgames.launcher://apps/ns%3Acat%3Aapp?action=launch&silent=true", GameLauncher.Epic("ns", "cat", "app")!.Target);
        Assert.Null(GameLauncher.Epic("ns", null, "app"));
    }

    [Fact]
    public void A_copy_without_an_action_takes_the_one_another_source_has()
    {
        var steam = new GameInfo { Id = "steam:1", Name = "A", InstallDir = @"C:\g\a", Store = "Steam" };
        var gog = new GameInfo { Id = "gog:1", Name = "A", InstallDir = @"C:\g\a", Store = "GOG", Launch = new("exe", @"C:\g\a\a.exe") };
        Assert.Equal(gog.Launch, Assert.Single(LibraryScanner.Deduplicate(new[] { steam, gog })).Launch);
    }
}
