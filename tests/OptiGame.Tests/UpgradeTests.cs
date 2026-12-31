using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>What changing parts does to one game's answer.</summary>
public sealed class UpgradeTests
{
    static LocalSpecs Pc(double ram) => LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", ram, 8, 11.0, true);

    static SpecReport Report(double ram, string? min, string? rec = null) => SpecReport.From(Pc(ram),
        min is null ? null : $"<strong>Memory:</strong> {min}", rec is null ? null : $"<strong>Memory:</strong> {rec}", installed: true);

    static UpgradeChange Change(double before, double after, string? min, string? rec = null) =>
        Upgrade.Compare(Report(before, min, rec), Report(after, min, rec));

    [Fact]
    public void Now_meets_recommended() => Assert.Equal(UpgradeChange.NewlyRecommended, Change(8, 32, "8 GB", "16 GB"));

    [Fact]
    public void Now_meets_minimum() => Assert.Equal(UpgradeChange.NewlyMinimum, Change(8, 16, "16 GB", "64 GB"));

    [Fact]
    public void Still_below() => Assert.Equal(UpgradeChange.StillBelow, Change(4, 8, "32 GB"));

    [Fact]
    public void Still_borderline() => Assert.Equal(UpgradeChange.Borderline, Change(4, 14, "16 GB"));

    [Fact]
    public void Worse_than_this_PC()
    {
        Assert.Equal(UpgradeChange.Worse, Change(16, 4, "16 GB"));
        Assert.Equal(UpgradeChange.Worse, Change(16, 8, "8 GB", "16 GB"));   // loses recommended
    }

    [Fact]
    public void Dropping_from_fine_to_borderline_is_worse() => Assert.Equal(UpgradeChange.Worse, Change(16, 14, "16 GB"));

    [Fact]
    public void No_change() => Assert.Equal(UpgradeChange.NoChange, Change(16, 32, "8 GB"));

    [Fact]
    public void Partly_checked_is_never_a_gain()
    {
        var before = Report(4, "16 GB");
        var after = SpecReport.From(Pc(32), "<strong>Memory:</strong> 16 GB<br><strong>Processor:</strong> Quantum Flux 9000", null, installed: true);
        Assert.Equal(UpgradeChange.Incomplete, Upgrade.Compare(before, after));
        Assert.Equal(UpgradeChange.Incomplete, Upgrade.Compare(before, Report(32, null)));
    }

    [Fact]
    public void Met_where_it_could_not_be_checked_before()
    {
        var unknown = SpecReport.From(LocalSpecs.Describe("x", "NVIDIA GeForce RTX 3070", null, 8, 11.0, true),
            "<strong>Memory:</strong> 8 GB", null, installed: true);
        Assert.Equal(UpgradeChange.NowMet, Upgrade.Compare(unknown, Report(16, "8 GB")));
    }

    [Fact]
    public void Every_change_has_words()
    {
        foreach (var change in Enum.GetValues<UpgradeChange>()) Assert.NotEmpty(Upgrade.Words(change));
    }
}
