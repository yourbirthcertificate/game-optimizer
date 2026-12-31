using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>Requirements pasted from a store page, a forum post or a box.</summary>
public sealed class PastedTests
{
    const string Box = """
        Minimum requirements:
        • OS: Windows 10 64-bit
        • Processor: Intel Core i5-8400
        • Memory: 8 GB RAM
        • Graphics: NVIDIA GeForce GTX 1060

        Recommended:
        - Memory: 16 GB RAM
        - Graphics: NVIDIA GeForce RTX 2070
        """;

    [Fact]
    public void Headings_split_minimum_from_recommended()
    {
        var (min, rec) = Pasted.Read(Box);
        Assert.Equal("8 GB RAM", min!.Fields["ram"]);
        Assert.Equal("16 GB RAM", rec!.Fields["ram"]);
    }

    [Fact]
    public void Labelled_lines_are_taken_as_written()
    {
        var (min, _) = Pasted.Read(Box);
        Assert.Equal("Windows 10 64-bit", min!.Fields["os"]);
        Assert.Equal("Intel Core i5-8400", min.Fields["cpu"]);
        Assert.Equal("NVIDIA GeForce GTX 1060", min.Fields["gpu"]);
        Assert.Empty(min.Uncertain);
    }

    [Fact]
    public void Unlabelled_lines_are_marked_as_guesses()
    {
        var (min, rec) = Pasted.Read("Windows 10\n8 GB RAM\nGeForce GTX 970\nCore i5-4460\nBring snacks");
        Assert.Null(rec);
        Assert.Equal("8 GB RAM", min!.Fields["ram"]);
        Assert.Equal("GeForce GTX 970", min.Fields["gpu"]);
        Assert.Equal("Core i5-4460", min.Fields["cpu"]);
        Assert.Equal(new[] { "cpu", "gpu", "os", "ram" }, min.Uncertain.Order());
        Assert.Equal("Bring snacks", Assert.Single(min.Unused));
    }

    [Fact]
    public void Video_memory_is_not_taken_for_the_card()
    {
        var (min, _) = Pasted.Read("Video Memory: 4 GB\nGraphics: GeForce GTX 970");
        Assert.Equal("4 GB", min!.Fields["vram"]);
        Assert.Equal("GeForce GTX 970", min.Fields["gpu"]);
    }

    [Fact]
    public void Text_with_nothing_usable_reads_as_nothing()
    {
        var (min, rec) = Pasted.Read("This game is great, buy it.");
        Assert.Empty(min!.Fields);
        Assert.Null(rec);
        Assert.Equal((null, null), Pasted.Read("   "));
    }

    [Fact]
    public void A_level_with_no_fields_is_not_compared()
    {
        Assert.Null(Pasted.Level(new(new(), "This PC will love it, 64-bit")));
        Assert.Null(Pasted.Level(null));
        Assert.Equal(8, Pasted.Level(new(new() { ["ram"] = "8 GB" }, ""))!.RamGb);
    }

    [Fact]
    public void Very_long_text_is_cut()
    {
        var (min, _) = Pasted.Read(new string('x', 7000) + "\nMemory: 8 GB RAM");
        Assert.DoesNotContain("ram", min!.Fields.Keys);
    }
}
