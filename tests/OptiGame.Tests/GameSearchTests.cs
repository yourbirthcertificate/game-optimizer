using OptiGame.Core.Recommend;
using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>Search answers from Steam and PCGamingWiki, and PCGamingWiki's requirement blocks. No network.</summary>
public sealed class GameSearchTests
{
    const string SteamJson = """
        {"total":3,"items":[
          {"type":"app","name":"ELDEN RING","id":1245620},
          {"type":"app","name":"ELDEN RING NIGHTREIGN","id":2622380},
          {"type":"bundle","name":"Elden bundle","id":9}]}
        """;
    const string PcgwJson = """["elden",["Elden Ring","Elden: Path of the Forgotten"],["",""],["",""]]""";

    [Fact]
    public void Steam_games_are_read_and_other_kinds_are_left_out()
    {
        var hits = RequirementSource.ParseSteamSearch(SteamJson);
        Assert.Equal(new SearchHit("steam", "1245620", "ELDEN RING"), hits[0]);
        Assert.Equal(2, hits.Count);
    }

    [Fact]
    public void A_wiki_page_that_Steam_already_lists_is_not_shown_twice()
    {
        var all = RequirementSource.Merge(RequirementSource.ParseSteamSearch(SteamJson), RequirementSource.ParsePcgwSearch(PcgwJson));
        Assert.Equal(new[] { "ELDEN RING", "ELDEN RING NIGHTREIGN", "Elden: Path of the Forgotten" }, all.Select(h => h.Name));
        Assert.Equal("pcgw", all[^1].Source);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Too many requests</html>")]
    [InlineData("[]")]
    [InlineData("{\"items\":\"no\"}")]
    [InlineData("{\"items\":[{\"name\":5,\"id\":\"x\"}]}")]
    public void A_strange_answer_gives_no_results(string body)
    {
        Assert.Empty(RequirementSource.ParseSteamSearch(body));
        Assert.Empty(RequirementSource.ParsePcgwSearch(body));
    }

    [Fact]
    public void Only_an_exact_title_counts_as_the_same_game()
    {
        var hits = RequirementSource.ParseSteamSearch(SteamJson);
        Assert.Equal("1245620", GameCheck.Exact(hits, "Elden Ring™")!.Id);
        Assert.Null(GameCheck.Exact(hits, "Elden"));
    }

    [Fact]
    public void The_wiki_Windows_block_becomes_both_levels()
    {
        const string page = """
            {{System requirements
            |OSfamily = Windows
            |minOS    = 7
            |minCPU   = Intel Core i5-3570K
            |minCPU2  = AMD FX-8310
            |minRAM   = 8 GB
            |minHD    = 70 GB
            |minGPU   = Nvidia GeForce GTX 780
            |minVRAM  = 3 GB
            |recOS    = 10
            |recCPU   = Intel Core i7-4790
            |recRAM   = 12 GB<ref>a note</ref>
            |recGPU   = [[Nvidia]] GeForce GTX 1060
            }}
            """;
        var (min, rec) = RequirementLevel.FromPcgw(page);
        Assert.Equal(7, min!.OsVersion);
        Assert.Equal(8, min.RamGb);
        Assert.Equal(3, min.VramGb);
        Assert.Equal(2, min.Cpus.Count);
        Assert.Equal(12, rec!.RamGb);
        Assert.Equal("GeForce GTX 1060", rec.Gpus.Single().Name);
    }

    [Fact]
    public void A_wiki_page_without_a_Windows_block_has_no_levels()
    {
        var (min, rec) = RequirementLevel.FromPcgw("{{System requirements\n|OSfamily = OS X\n|minRAM = 8 GB\n}}");
        Assert.Null(min);
        Assert.Null(rec);
    }
}
