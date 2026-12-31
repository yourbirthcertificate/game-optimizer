using System.Globalization;
using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>The short answer and the gauges behind the "Can I run it" view.</summary>
public sealed class AnswerTests
{
    static LocalSpecs Pc(string cpu = "AMD Ryzen 7 5800X", string gpu = "NVIDIA GeForce RTX 3070", double? vram = 8, double ram = 32) =>
        LocalSpecs.Describe(cpu, gpu, ram, vram, osVersion: 11.0, is64Bit: true);

    static string Html(string? cpu = "Core i5-8400", string? gpu = "GeForce GTX 1060", string? ram = "8 GB RAM",
        string? os = null, string? directx = null)
    {
        var items = new[] { ("OS", os), ("Processor", cpu), ("Memory", ram), ("Graphics", gpu), ("DirectX", directx) }
            .Where(f => f.Item2 is not null).Select(f => $"<li><strong>{f.Item1}:</strong> {f.Item2}<br></li>");
        return $"<ul>{string.Concat(items)}</ul>";
    }

    static SpecReport Report(LocalSpecs pc, string? min, string? rec) => SpecReport.From(pc, min, rec, installed: true);

    static Gauge Gauge(SpecReport r, string key) => Gauges.From(r).Single(g => g.Key == key);

    [Fact]
    public void Meeting_the_recommended_specs_runs_great()
    {
        var a = Answer.From(Report(Pc(), Html(), Html(ram: "16 GB RAM")));
        Assert.Equal(AnswerTone.Great, a.Tone);
        Assert.Equal("Runs great", a.Headline);
    }

    [Fact]
    public void The_part_short_of_recommended_is_named()
    {
        var a = Answer.From(Report(Pc(), Html(), Html(ram: "64 GB RAM")));
        Assert.Equal(AnswerTone.Minimum, a.Tone);
        Assert.Equal("Yes, at minimum", a.Headline);
        Assert.Equal("Your memory holds it back from recommended.", a.Line);
    }

    [Fact]
    public void Two_parts_short_of_recommended_are_both_named()
    {
        var a = Answer.From(Report(Pc(cpu: "Intel Core i5-8400", ram: 8), Html(), Html(cpu: "Core i9-13900K", ram: "32 GB RAM")));
        Assert.Equal("Your processor and memory hold it back from recommended.", a.Line);
    }

    static string Vague() => Html(cpu: "Quantum Flux 9000", gpu: "Quantum Pixel 9000", ram: "16 GB RAM");

    [Fact]
    public void Far_above_the_minimum_runs_when_recommended_cannot_be_read()
    {
        var a = Answer.From(Report(Pc(), Html(cpu: "Core i3-6100", gpu: "GeForce GTX 750 Ti"), Vague()));
        Assert.Equal(AnswerTone.Great, a.Tone);
        Assert.Equal("Yes, it runs", a.Headline);
        Assert.Equal("Well above the minimum. The recommended specs could not be checked.", a.Line);
    }

    [Fact]
    public void Far_above_the_minimum_runs_when_only_the_minimum_is_published()
    {
        var a = Answer.From(Report(Pc(), Html(cpu: "Core i3-6100", gpu: "GeForce GTX 750 Ti"), null));
        Assert.Equal(AnswerTone.Great, a.Tone);
        Assert.Equal("Yes, it runs", a.Headline);
        Assert.Equal("Well above the minimum. No recommended specs are published.", a.Line);
    }

    [Theory]
    [InlineData("Ryzen 5 1600", "GeForce RTX 3060 Ti")]   // graphics only just ahead
    [InlineData("Ryzen 7 3700X", "GeForce GTX 750 Ti")]   // processor only just ahead
    public void Just_above_the_minimum_stays_at_minimum(string cpu, string gpu)
    {
        var a = Answer.From(Report(Pc(), Html(cpu: cpu, gpu: gpu), Vague()));
        Assert.Equal(AnswerTone.Minimum, a.Tone);
        Assert.Equal("Yes, at minimum", a.Headline);
    }

    [Fact]
    public void Near_the_minimum_is_only_just()
    {
        var a = Answer.From(Report(Pc(ram: 8), Html(ram: "10 GB RAM"), null));
        Assert.Equal(AnswerTone.Close, a.Tone);
        Assert.Equal("Only just", a.Headline);
    }

    [Fact]
    public void Below_the_minimum_is_no()
    {
        var a = Answer.From(Report(Pc(), Html(ram: "64 GB RAM"), null));
        Assert.Equal(AnswerTone.No, a.Tone);
        Assert.Equal("No", a.Headline);
        Assert.Equal("Your memory is below the minimum.", a.Line);
    }

    [Fact]
    public void Failing_specs_that_are_only_recommended_is_not_a_no()
    {
        var a = Answer.From(Report(Pc(), null, Html(ram: "64 GB RAM")));
        Assert.Equal(AnswerTone.Unsure, a.Tone);
        Assert.Contains("Only recommended", a.Line);
    }

    [Fact]
    public void A_requirement_that_could_not_be_read_is_never_a_yes()
    {
        var a = Answer.From(Report(Pc(), Html(cpu: "Quantum Flux 9000"), null));
        Assert.Equal(AnswerTone.Unsure, a.Tone);
        Assert.Equal("Can't fully tell", a.Headline);
    }

    [Fact]
    public void Nothing_published_says_so()
    {
        var a = Answer.From(Report(Pc(), null, null));
        Assert.Equal(AnswerTone.Unsure, a.Tone);
        Assert.Contains("not published", a.Line);
        Assert.Empty(Gauges.From(Report(Pc(), null, null)));
    }

    [Fact]
    public void A_gauge_marks_minimum_and_recommended_against_this_pc()
    {
        var g = Gauge(Report(Pc(ram: 16), Html(ram: "8 GB RAM"), Html(ram: "24 GB RAM")), "ram");
        Assert.True(g.MinMark < g.Bar && g.Bar < g.RecMark);
        Assert.Equal(0.9, g.RecMark!.Value, 3);
        Assert.Equal(GaugeState.Short, g.State);
        Assert.Equal("8 GB short", g.Short);
    }

    [Theory]
    [InlineData("2048 GB RAM")]
    [InlineData("8192 GB RAM")]
    [InlineData("1 MB RAM")]
    public void Gauges_stay_inside_the_track(string asked)
    {
        var g = Gauge(Report(Pc(ram: 16), Html(ram: asked), null), "ram");
        Assert.InRange(g.Bar, 0, 1);
        Assert.InRange(g.MinMark!.Value, 0, 1);
    }

    [Fact]
    public void Graphics_comes_first()
    {
        Assert.Equal(new[] { "gpu", "cpu", "ram" }, Gauges.From(Report(Pc(), Html(), null)).Select(g => g.Key));
    }

    [Fact]
    public void Gauge_numbers_use_a_decimal_point_under_a_decimal_comma()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("nl-NL");
        try { Assert.Equal("1.5x needed", Gauge(Report(Pc(ram: 24), Html(ram: "16 GB RAM"), null), "ram").Short); }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void A_storage_warning_is_said_once()
    {
        var pc = LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", 32, 8, 11.0, true, ("C:", 10));
        var report = SpecReport.From(pc, "<strong>Storage:</strong> 50 GB available space", null, installed: false);
        Assert.NotEmpty(report.Summary.StorageNote);
        Assert.DoesNotContain(Gauges.Others(report), line => line.StartsWith("Storage", StringComparison.Ordinal));
    }

    [Fact]
    public void Windows_and_directx_share_one_line()
    {
        var fine = Gauges.Others(Report(Pc(), Html(os: "Windows 10", directx: "Version 12"), null));
        Assert.Equal("Windows and DirectX are fine.", fine.Single());

        var old = Gauges.Others(Report(LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", 32, 8, 10.0, true),
            Html(os: "Windows 11"), null));
        Assert.Contains("Windows 11", old.Single());
    }
}
