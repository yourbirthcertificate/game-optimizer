using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>Other PCs and planned parts, and what they look like to the comparison.</summary>
[Collection("data dir")]
public sealed class PcBuildTests : IDisposable
{
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));

    public PcBuildTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    static LocalSpecs Pc() => LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", 16, 8, 11.0, true, ("C:", 100), testedDirectX: 12);

    static PcBuild Build(string cpu = "", string gpu = "", double? ram = null, double? vram = null, string id = "") => new(id, "Plan", cpu, gpu, ram, vram);

    [Fact]
    public void Saved_PCs_come_back()
    {
        var saved = PcBuildList.Load().Save(Build(gpu: " RTX 4080 ", ram: 32))!;
        var again = Assert.Single(PcBuildList.Load().Items);
        Assert.Equal((saved.Id, "Plan", "RTX 4080", 32.0), (again.Id, again.Name, again.Gpu, again.RamGb));
    }

    [Fact]
    public void Saving_again_replaces()
    {
        var list = PcBuildList.Load();
        var first = list.Save(Build(ram: 32))!;
        list.Save(first with { RamGb = 64 });
        Assert.Equal(64, Assert.Single(PcBuildList.Load().Items).RamGb);
    }

    [Fact]
    public void At_least_one_part_is_needed()
    {
        var list = PcBuildList.Load();
        Assert.Null(list.Save(Build(cpu: "  ", ram: 0)));
        Assert.Contains("at least one part", list.Problem);
        Assert.Empty(PcBuildList.Load().Items);
    }

    [Fact]
    public void Removing_a_PC_is_saved()
    {
        var list = PcBuildList.Load();
        Assert.True(list.Remove(list.Save(Build(ram: 32))!.Id));
        Assert.Empty(PcBuildList.Load().Items);
    }

    [Fact]
    public void The_list_stops_at_50()
    {
        var list = PcBuildList.Load();
        for (int i = 0; i < 50; i++) Assert.NotNull(list.Save(Build(ram: 32)));
        Assert.Null(list.Save(Build(ram: 32)));
        Assert.Contains("50", list.Problem);
    }

    [Fact]
    public void A_damaged_file_is_set_aside()
    {
        File.WriteAllText(Path.Combine(_root, "pcs.json"), "{oops");
        Assert.Contains("set aside", PcBuildList.Load().Problem);
        Assert.Single(Directory.GetFiles(_root, "pcs.bad-*.json"));
    }

    [Fact]
    public void Blank_parts_are_this_PCs()
    {
        var pc = Pc().With(Build(ram: 64));
        Assert.Equal(("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", 64.0, 8.0), (pc.CpuName, pc.GpuName, pc.RamGb, pc.VramGb));
        Assert.True(pc.DirectXTested);
        Assert.Null(pc.BestDrive);    // free space is this PC's own, so it is not carried over
    }

    [Fact]
    public void A_swapped_card_is_not_called_tested_and_takes_memory_from_its_name()
    {
        var pc = Pc().With(Build(gpu: "GeForce RTX 3060 12GB"));
        Assert.Equal(12, pc.VramGb);
        Assert.False(pc.DirectXTested);
        Assert.Null(Pc().With(Build(gpu: "GeForce RTX 4080")).VramGb);
        Assert.Equal(16, Pc().With(Build(gpu: "GeForce RTX 4080", vram: 16)).VramGb);
    }

    [Theory]
    [InlineData(4.0, "8 GB", "16 GB")]          // below the minimum
    [InlineData(16.0, "8 GB", "32 GB")]         // held back from recommended
    [InlineData(14.0, "16 GB", null)]           // only just
    [InlineData(4.0, null, "16 GB")]            // below, only recommended published
    [InlineData(32.0, null, "16 GB")]
    [InlineData(32.0, "16 GB", null)]
    public void A_saved_PC_is_never_called_this_PC(double ram, string? min, string? rec)
    {
        static string? Html(string? gb) => gb is null ? null : $"<strong>Memory:</strong> {gb}<br><strong>Storage:</strong> 500 GB available space";
        var report = SpecReport.From(Pc().With(Build(ram: ram)), Html(min), Html(rec), installed: false);
        var answer = Answer.From(report);
        var said = new[] { report.Summary.Headline, report.Summary.Detail, report.Summary.StorageNote, answer.Headline, answer.Line }
            .Concat(report.Summary.Issues)
            .Concat((report.Minimum?.Rows ?? Array.Empty<SpecRow>()).Concat(report.Recommended?.Rows ?? Array.Empty<SpecRow>()).Select(r => r.Note));
        Assert.All(said, line =>
        {
            Assert.DoesNotContain("this PC", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Your ", line, StringComparison.Ordinal);
        });
        Assert.Empty(report.Summary.StorageNote);    // this PC's free space says nothing about another one
    }

    [Theory]
    [InlineData("", true, null)]
    [InlineData(" 32 ", true, 32.0)]
    [InlineData("32 GB", true, 32.0)]
    [InlineData("1,5", true, 1.5)]
    [InlineData("1.5gb", true, 1.5)]
    [InlineData("lots", false, null)]
    [InlineData("1.000,5", false, null)]
    [InlineData("-4", false, null)]
    public void Typed_amounts_are_read_the_same_in_any_regional_format(string text, bool ok, double? expected)
    {
        var old = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "nl-NL", "en-US" })
            {
                System.Globalization.CultureInfo.CurrentCulture = new(culture);
                Assert.Equal(ok, PcBuildList.TryGb(text, out var gb));
                Assert.Equal(expected, gb);
            }
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void An_unknown_part_stays_unknown()
    {
        var pc = Pc().With(Build(cpu: "Quantum Flux 9000", gpu: "Quantum Pixel 9000"));
        Assert.Null(pc.Cpu);
        Assert.Null(pc.Gpu);
    }
}
