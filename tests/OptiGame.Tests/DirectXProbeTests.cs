using OptiGame.Core.SpecCheck;

namespace OptiGame.Tests;

/// <summary>What Direct3D says this PC's graphics can do, in place of a guess from the card's name.</summary>
public sealed class DirectXProbeTests
{
    [Theory]
    [InlineData(0xC100, 0xB100, 12)]
    [InlineData(null, 0xB000, 11)]
    [InlineData(null, 0xA100, 10)]
    [InlineData(null, 0x9300, 9)]
    [InlineData(null, null, null)]
    public void Feature_levels_map_to_a_DirectX_version(int? d3d12, int? d3d11, int? expected) =>
        Assert.Equal(expected, DirectXProbe.Version(d3d12, d3d11));

    static readonly DirectXAdapter[] Laptop =
    {
        new("Intel(R) Iris(R) Xe Graphics", false, 12),
        new("NVIDIA GeForce RTX 3070 Ti Laptop GPU", false, 12),
        new("Microsoft Basic Render Driver", true, 12),
    };

    [Fact]
    public void The_adapter_matching_the_card_is_used() =>
        Assert.Equal(11, DirectXProbe.Pick(new[] { new DirectXAdapter("Intel(R) HD Graphics 4000", false, 11), Laptop[1] }, "Intel HD Graphics 4000"));

    [Fact]
    public void Software_adapters_are_ignored() =>
        Assert.Null(DirectXProbe.Pick(Laptop, "Microsoft Basic Render Driver"));

    [Fact]
    public void An_unmatched_card_is_left_to_the_estimate() =>
        Assert.Null(DirectXProbe.Pick(Laptop, "AMD Radeon RX 6800"));

    [Fact]
    public void A_tested_version_wins_over_the_estimate_and_is_not_called_one()
    {
        var pc = LocalSpecs.Describe("AMD Ryzen 7 5800X", "NVIDIA GeForce RTX 3070", 16, 8, 11.0, true, testedDirectX: 11);
        var row = SpecReport.From(pc, "<strong>DirectX:</strong> Version 12", null, installed: false).Minimum!.Rows.Single(r => r.Key == "directx");
        Assert.Equal(RowStatus.Fail, row.Status);
        Assert.DoesNotContain("Estimated", row.Note + row.Evidence);
    }

    [Fact]
    public void Asking_Direct3D_does_not_throw()
    {
        foreach (var adapter in DirectXProbe.Adapters())
            Assert.True(adapter.DirectX is null or (>= 9 and <= 12), adapter.Name);
    }
}
