using System.Globalization;
using System.Text.Json.Nodes;
using OptiGame.Core.Recommend;
using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>PCGamingWiki when Steam lists nothing, and saying where the two differ. Cached answers only.</summary>
[Collection("data dir")]
public sealed class FallbackTests : IDisposable
{
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly bool _oldNetwork = RequirementSource.AllowNetwork;
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));
    const string App = "999000001";

    public FallbackTests()
    {
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _root);
        RequirementSource.AllowNetwork = false;
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        RequirementSource.AllowNetwork = _oldNetwork;
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    static LocalSpecs Pc() => LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", 16, 8, 11.0, true);

    static void Cache(string key, JsonObject value)
    {
        Directory.CreateDirectory(RequirementSource.CacheDir);
        File.WriteAllText(Path.Combine(RequirementSource.CacheDir, RequirementSource.CacheName(key)), value.ToJsonString());
    }

    static void Steam(string? minimum) => Cache("steamgame2:" + App, new JsonObject
    {
        ["pc"] = minimum is null ? new JsonObject() : new JsonObject { ["minimum"] = minimum },
    });

    static void Wiki(string ram)
    {
        Cache("pcgwappid:" + App, new JsonObject { ["title"] = "Test Game" });
        Cache("pcgwgame3:test game", new JsonObject
        {
            ["name"] = "Test Game",
            ["steam_appid"] = App,
            ["wikitext"] = "{{System requirements\n|OSfamily = Windows\n|minRAM = " + ram + "\n|minGPU = Nvidia GeForce GTX 970\n}}",
        });
    }

    static Task<CheckResult> Check() => GameCheck.ForHitAsync(new("steam", App, "Test Game"), Pc(), installed: false);

    [Fact]
    public void Only_game_pages_linking_to_exactly_this_app_are_looked_at()
    {
        static string Row(string title, string url) => $"{{\"title\":\"{title}\",\"url\":\"{url}\"}}";
        var json = "{\"query\":{\"exturlusage\":[" + string.Join(",",
            Row("The big list of DRM-free games on Steam", "https://store.steampowered.com/app/1091500/?utm=x"),
            Row("Another game", "https://store.steampowered.com/app/10915001/"),
            Row("Cyberpunk 2077", "https://store.steampowered.com/app/1091500/?utm=x"),
            Row("Cyberpunk 2077", "https://store.steampowered.com/app/1091500")) + "]}}";
        Assert.Equal(new[] { "Cyberpunk 2077" }, RequirementSource.ParsePcgwLinks(json, "1091500"));
    }

    [Theory]
    [InlineData("{\"error\":{\"code\":\"permissiondenied\"}}")]
    [InlineData("<html>blocked</html>")]
    public void A_refusal_is_not_an_empty_answer(string body) => Assert.Null(RequirementSource.ParsePcgwLinks(body, "1091500"));

    [Fact]
    public async Task A_game_Steam_lists_nothing_for_uses_PCGamingWiki_and_says_so()
    {
        Steam(null);
        Wiki("8 GB");
        var result = await Check();
        Assert.Equal("PCGamingWiki", result.SourceName);
        Assert.Contains("Steam lists no usable requirements", result.Note);
        Assert.NotNull(result.Report!.Minimum);
        Assert.Equal(App, result.SteamAppId);
    }

    [Fact]
    public async Task Steam_is_kept_when_it_lists_parts()
    {
        Steam("<strong>Memory:</strong> 8 GB RAM");
        Wiki("32 GB");
        var result = await Check();
        Assert.Equal("Steam", result.SourceName);
        Assert.Empty(result.Note);
    }

    [Fact]
    public async Task With_nothing_anywhere_the_Steam_answer_stands()
    {
        Steam(null);
        var result = await Check();
        Assert.Equal("Steam", result.SourceName);
        Assert.Null(result.Report!.Minimum);
    }

    [Fact]
    public async Task Different_memory_amounts_are_reported()
    {
        Steam("<strong>Memory:</strong> 8 GB RAM");
        Wiki("12 GB");
        var differences = await GameCheck.DifferencesAsync(await Check(), Pc(), installed: false);
        Assert.Contains("Minimum memory: Steam asks for 8 GB, PCGamingWiki for 12 GB.", differences);
    }

    [Theory]
    [InlineData("NVIDIA 9800 GT 1GB / AMD HD 4870 1GB", "GeForce 9800 GT")]   // Steam's own wording for GTA V
    [InlineData("Nvidia 8800 GT", "GeForce 8800 GT")]
    public void A_GeForce_written_without_the_word_GeForce_is_still_found(string text, string card) =>
        Assert.Contains(GpuMatcher.Match(text), g => g.Name == card);

    static SpecReport Graphics(string card) => SpecReport.From(Pc(), "<strong>Graphics:</strong> " + card, null, installed: false);

    [Fact]
    public void Parts_of_similar_speed_are_not_a_disagreement() =>
        Assert.Empty(SecondOpinion.Differences(Graphics("GeForce GTX 1060"), Graphics("Radeon RX 580")));

    [Fact]
    public void Much_faster_parts_are_reported()
    {
        var line = Assert.Single(SecondOpinion.Differences(Graphics("GeForce GTX 1060"), Graphics("GeForce RTX 2080")));
        Assert.StartsWith("Minimum graphics: Steam lists", line);
        Assert.Contains("RTX 2080", line);
    }

    [Fact]
    public void Differences_use_a_decimal_point_under_a_decimal_comma()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
        try
        {
            var a = SpecReport.From(Pc(), "<strong>Memory:</strong> 1.5 GB RAM", null, installed: false);
            var b = SpecReport.From(Pc(), "<strong>Memory:</strong> 2.5 GB RAM", null, installed: false);
            Assert.Contains("1.5 GB", Assert.Single(SecondOpinion.Differences(a, b)));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }
}
