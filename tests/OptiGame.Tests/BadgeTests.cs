using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>The answers kept for the games list.</summary>
[Collection("data dir")]
public sealed class BadgeTests : IDisposable
{
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));
    static readonly DateTime Now = new(2026, 12, 31, 12, 0, 0, DateTimeKind.Utc);
    static readonly Answer No = new(AnswerTone.No, "No", "Your memory is below the minimum.");

    public BadgeTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    static void Keep(string pc)
    {
        var store = BadgeStore.Load(pc, Now);
        store.Set("steam:1", No, Now);
        store.Save();
    }

    [Fact]
    public void Answers_come_back_for_the_same_hardware()
    {
        Keep("a");
        var badge = BadgeStore.Load("a", Now.AddDays(1)).Get("steam:1");
        Assert.Equal((AnswerTone.No, "No", "Your memory is below the minimum."), (badge!.Tone, badge.Headline, badge.Line));
    }

    [Fact]
    public void An_answer_for_other_hardware_is_not_shown()
    {
        Keep("a");
        Assert.Null(BadgeStore.Load("b", Now).Get("steam:1"));
    }

    [Fact]
    public void An_old_answer_is_dropped()
    {
        Keep("a");
        Assert.Null(BadgeStore.Load("a", Now.AddDays(31)).Get("steam:1"));
    }

    [Theory]
    [InlineData("{oops")]
    [InlineData("null")]
    [InlineData("{\"Pc\":\"a\",\"Games\":{\"steam:1\":null}}")]
    public void A_damaged_cache_starts_empty(string text)
    {
        File.WriteAllText(Path.Combine(_root, "verdicts.json"), text);
        Assert.Null(BadgeStore.Load("a", Now).Get("steam:1"));
    }

    [Fact]
    public void The_hardware_key_changes_with_a_part()
    {
        LocalSpecs Pc(double ram) => LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", ram, 8, 11.0, true);
        Assert.Equal(Pc(16).Key, Pc(16).Key);
        Assert.NotEqual(Pc(16).Key, Pc(32).Key);
    }
}
