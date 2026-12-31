using System.Globalization;
using OptiGame.Core.Hardware;
using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>Verdict rules ported from Game Spec Check (tests/test_verdicts.py).</summary>
public sealed class SpecVerdictTests
{
    static LocalSpecs Pc(string cpu = "AMD Ryzen 7 5800X", string gpu = "NVIDIA GeForce RTX 3070", double? vram = 8, double ram = 32) =>
        LocalSpecs.Describe(cpu, gpu, ram, vram, osVersion: 11.0, is64Bit: true);

    static RequirementLevel Steam(string? os = null, string? cpu = null, string? ram = null, string? gpu = null,
        string? directx = null, string? storage = null)
    {
        var items = string.Concat(new[] { ("OS", os), ("Processor", cpu), ("Memory", ram), ("Graphics", gpu), ("DirectX", directx), ("Storage", storage) }
            .Where(f => f.Item2 is not null).Select(f => $"<li><strong>{f.Item1}:</strong> {f.Item2}<br></li>"));
        return RequirementLevel.FromSteam($"<strong>Minimum:</strong><br><ul>{items}</ul>")!;
    }

    static RowStatus Status(LevelResult r, string key) => r.Rows.Single(x => x.Key == key).Status;

    [Fact]
    public void Unrecognised_processor_and_card_never_give_a_pass()
    {
        var res = SpecVerdict.Compare(Pc(), Steam(os: "Windows 10", cpu: "Quantum Flux 9000 Hyperthreader",
            gpu: "A graphics card from a respectable vendor", ram: "8 GB RAM"));
        Assert.Equal(RowStatus.Pass, Status(res, "ram"));
        Assert.Equal(LevelVerdict.Partial, res.Verdict);
        var summary = SpecVerdict.Summarize(res, null);
        Assert.Equal("Only partly checked", summary.Headline);
        Assert.Contains("processor and graphics", summary.Detail);
    }

    [Fact]
    public void A_definite_failure_survives_unknowns()
    {
        var res = SpecVerdict.Compare(Pc(ram: 8), Steam(cpu: "Quantum Flux 9000", gpu: "Mystery card", ram: "64 GB RAM"));
        Assert.Equal(LevelVerdict.Fail, res.Verdict);
        Assert.Contains("It asks for 64 GB of memory and this PC has 8 GB.", SpecVerdict.Summarize(res, null).Issues);
    }

    [Fact]
    public void A_part_the_listing_does_not_name_is_not_the_same_as_one_that_cannot_be_read()
    {
        var res = SpecVerdict.Compare(Pc(), Steam(os: "Windows 10", gpu: "GeForce GTX 1060", ram: "8 GB RAM"));
        Assert.Equal(UnknownReason.NotListed, res.Rows.Single(r => r.Key == "cpu").Why);
        Assert.Equal(LevelVerdict.Pass, res.Verdict);
        Assert.Contains("does not name a processor", SpecVerdict.Summarize(res, null).Detail);

        res = SpecVerdict.Compare(Pc(), Steam(cpu: "Quantum Flux 9000", gpu: "GeForce GTX 1060", ram: "8 GB RAM"));
        Assert.Equal(UnknownReason.Unreadable, res.Rows.Single(r => r.Key == "cpu").Why);
    }

    [Fact]
    public void A_processor_of_ours_that_is_not_in_the_table_makes_it_partial()
    {
        var res = SpecVerdict.Compare(Pc(cpu: "Totally Unknown Chip"), Steam(cpu: "Core i5-8400", gpu: "GTX 1060", ram: "8 GB RAM"));
        Assert.Equal(UnknownReason.LocalUnknown, res.Rows.Single(r => r.Key == "cpu").Why);
        Assert.Equal(LevelVerdict.Partial, res.Verdict);
    }

    [Theory]
    [InlineData(1.0, RowStatus.Fail)]
    [InlineData(4.0, RowStatus.Fail)]
    [InlineData(6.0, RowStatus.Close)]
    [InlineData(8.0, RowStatus.Pass)]
    public void Video_memory_in_the_graphics_line_is_checked(double have, RowStatus want)
    {
        var res = SpecVerdict.Compare(Pc(gpu: "NVIDIA GeForce RTX 4090", vram: have),
            Steam(cpu: "Core i5-8400", gpu: "GeForce GTX 1060, 8 GB VRAM", ram: "8 GB RAM"));
        Assert.Equal(want, Status(res, "vram"));
    }

    [Fact]
    public void Unknown_video_memory_is_shown_as_unchecked()
    {
        var res = SpecVerdict.Compare(Pc(gpu: "NVIDIA GeForce RTX 3080", vram: null),
            Steam(cpu: "Core i5-8400", gpu: "GeForce GTX 1060, 6 GB VRAM", ram: "8 GB RAM"));
        Assert.Equal(UnknownReason.LocalUnknown, res.Rows.Single(r => r.Key == "vram").Why);
        Assert.Equal(LevelVerdict.Partial, res.Verdict);
    }

    [Fact]
    public void An_unfamiliar_card_gets_no_DirectX_answer()
    {
        var res = SpecVerdict.Compare(Pc(gpu: "Mystery Graphics Adapter 3000", vram: 4),
            Steam(cpu: "Core i5-8400", gpu: "GeForce GTX 1060", ram: "8 GB", directx: "Version 12"));
        Assert.Equal(RowStatus.Unknown, Status(res, "directx"));
    }

    [Theory]
    [InlineData("GeForce GTX 1060", 12)]
    [InlineData("Radeon HD 6870", 11)]
    [InlineData("HD 4000", 11)]
    [InlineData("Intel(R) UHD Graphics 630", 12)]
    [InlineData("GeForce 8800 GT", 10)]
    [InlineData("AMD Radeon(TM) Graphics", 12)]
    [InlineData("Radeon HD 6450 Graphics", 11)]
    [InlineData("Matrox G200", null)]
    public void DirectX_is_estimated_from_the_card_model(string name, int? want) =>
        Assert.Equal(want, DirectXEstimate.FromModel(name));

    [Fact]
    public void Headlines_do_not_promise_performance()
    {
        var res = SpecVerdict.Compare(Pc(), Steam(os: "Windows 10", cpu: "Core i5-2500K", gpu: "GeForce GTX 780", ram: "8 GB RAM"));
        var headline = SpecVerdict.Summarize(res, null).Headline.ToLowerInvariant();
        foreach (var word in new[] { "smooth", "runs well", "fps", "settings" }) Assert.DoesNotContain(word, headline);
    }

    [Fact]
    public void Things_the_table_cannot_check_are_listed()
    {
        var res = SpecVerdict.Compare(Pc(), Steam(cpu: "Core i5-8400 (AVX2 required)", gpu: "GTX 1060", ram: "8 GB", storage: "50 GB SSD"));
        Assert.Contains("AVX2 instructions", res.NotChecked);
        Assert.Contains("an SSD", res.NotChecked);
    }

    [Fact]
    public void Recommended_specs_that_are_missed_still_leave_a_minimum_pass()
    {
        var pc = Pc(ram: 8);
        var summary = SpecVerdict.Summarize(SpecVerdict.Compare(pc, Steam(cpu: "Core i5-8400", gpu: "GTX 1060", ram: "8 GB")),
            SpecVerdict.Compare(pc, Steam(cpu: "Core i5-8400", gpu: "GTX 1060", ram: "32 GB")));
        Assert.Equal("Meets the minimum specs", summary.Headline);
        Assert.Single(summary.Issues);
    }

    [Fact]
    public void Processors_are_read_from_marketing_names_and_laptop_suffixes()
    {
        Assert.Equal("Core i7-12700H", CpuMatcher.Identify("12th Gen Intel(R) Core(TM) i7-12700H")!.Name);
        Assert.True(CpuMatcher.Match("Core i5-9400H").Single().Score < CpuMatcher.Match("Core i5-9400").Single().Score);
        Assert.Equal("generic", CpuMatcher.Match("Dual core 2.4 GHz").Single().Kind);
        Assert.Equal("estimate", CpuMatcher.Match("AMD Ryzen 5 3550X").Single().Kind);
    }

    [Fact]
    public void A_report_holds_both_published_levels_and_skips_free_space_for_an_installed_game()
    {
        static string Html(string ram) => $"<ul><li><strong>Memory:</strong> {ram}</li><li><strong>Graphics:</strong> GTX 1060</li><li><strong>Storage:</strong> 50 GB</li></ul>";
        var report = SpecReport.From(Pc(ram: 8), Html("8 GB"), Html("32 GB"), installed: true);
        Assert.Equal(LevelVerdict.Pass, report.Minimum!.Verdict);
        Assert.Equal(LevelVerdict.Fail, report.Recommended!.Verdict);
        Assert.Equal("Meets the minimum specs", report.Summary.Headline);
        Assert.DoesNotContain(report.Minimum.Rows, r => r.Key == "storage");
        Assert.Equal("No PC specs published", SpecReport.From(Pc(), null, null, installed: true).Summary.Headline);
    }

    [Fact]
    public void Amounts_read_the_same_under_a_decimal_comma()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
        try
        {
            var res = SpecVerdict.Compare(Pc(ram: 15.7), Steam(cpu: "Dual core 2.4 GHz", gpu: "GTX 1060", ram: "1.5 GB"));
            var ram = res.Rows.Single(r => r.Key == "ram");
            Assert.Equal("15.7 GB RAM", ram.Yours);
            Assert.Equal(RowStatus.Pass, ram.Status);
            Assert.Contains("2.4 GHz", res.Rows.Single(r => r.Key == "cpu").Evidence);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }
}
