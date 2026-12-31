using OptiGame.Core.Recommend;
using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>Games saved for later, in the data folder.</summary>
[Collection("data dir")]
public sealed class WantedTests : IDisposable
{
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));
    string File_ => Path.Combine(_root, "wanted.json");

    public WantedTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    static readonly SearchHit Ring = new("steam", "1245620", "ELDEN RING");

    static PastedLevel Level(string gpu) => new(new() { ["gpu"] = gpu }, "Graphics: " + gpu);

    [Fact]
    public void Saved_games_come_back()
    {
        var saved = WantedList.Load().Add(Ring)!;
        var again = Assert.Single(WantedList.Load().Items);
        Assert.Equal((saved.Id, "ELDEN RING", "steam", "1245620"), (again.Id, again.Title, again.Source, again.Ref));
    }

    [Fact]
    public void The_same_store_game_is_saved_once()
    {
        var list = WantedList.Load();
        var first = list.Add(Ring)!;
        Assert.Equal(first.Id, list.Add(Ring)!.Id);
        Assert.Single(WantedList.Load().Items);
    }

    [Fact]
    public void Removing_a_game_is_saved()
    {
        var list = WantedList.Load();
        var id = list.Add(Ring)!.Id;
        Assert.True(list.Remove(id));
        Assert.Empty(WantedList.Load().Items);
    }

    [Fact]
    public void Pasted_requirements_keep_their_fields()
    {
        WantedList.Load().AddPasted("  Boxed game ", Level("GTX 970"), null);
        var game = Assert.Single(WantedList.Load().Items);
        Assert.Equal(("Boxed game", "pasted"), (game.Title, game.Source));
        Assert.Equal("GTX 970", game.Minimum!.Fields["gpu"]);
        Assert.Null(game.Recommended);
    }

    [Fact]
    public void Pasted_requirements_with_nothing_in_them_are_not_saved()
    {
        Assert.Null(WantedList.Load().AddPasted("Empty", new(new(), "words"), null));
        Assert.Empty(WantedList.Load().Items);
    }

    [Theory]
    [InlineData("not json {")]
    [InlineData("{\"surprise\": 1}")]
    public void A_damaged_file_is_set_aside_not_overwritten(string content)
    {
        File.WriteAllText(File_, content);
        var list = WantedList.Load();
        Assert.Empty(list.Items);
        Assert.Contains("set aside", list.Problem);
        var aside = Assert.Single(Directory.GetFiles(_root, "wanted.bad-*.json"));
        list.Add(Ring);
        Assert.Equal(content, File.ReadAllText(aside));
    }

    [Fact]
    public void The_list_stops_at_500()
    {
        var entries = Enumerable.Range(0, 500).Select(i =>
            $"{{\"Id\":\"{i}\",\"Title\":\"Game {i}\",\"Source\":\"steam\",\"Ref\":\"{i}\",\"AddedUtc\":\"2026-01-01T00:00:00Z\"}}");
        File.WriteAllText(File_, "[" + string.Join(",", entries) + "]");
        var list = WantedList.Load();
        Assert.Equal(500, list.Items.Count);
        Assert.Null(list.Add(Ring));
        Assert.Contains("500", list.Problem);
    }
}
