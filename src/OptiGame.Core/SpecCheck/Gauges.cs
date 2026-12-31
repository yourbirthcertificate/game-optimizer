using System.Globalization;

namespace OptiGame.Core.SpecCheck;

/// <summary>Good: meets what is listed. Short: meets the minimum only, or is at its edge. Bad: below the minimum.</summary>
public enum GaugeState { Good, Short, Bad }

/// <summary>
/// One comparable part as a bar. <see cref="Bar"/> is this PC and the marks are what the game lists, all as
/// fractions of the same track, so the longest of the three sits at 0.9.
/// </summary>
public sealed record Gauge(string Key, string Label, string Yours, GaugeState State, double Bar, double? MinMark, double? RecMark, string Short)
{
    public string? MinimumText { get; init; }
    public string? RecommendedText { get; init; }
}

public static class Gauges
{
    static readonly string[] Order = { "gpu", "cpu", "ram", "vram" };

    static SpecRow? Row(LevelResult? level, string key) => level?.Rows.FirstOrDefault(r => r.Key == key);

    static string Name(string key, string label) => key == "os" ? "Windows" : label;

    public static IReadOnlyList<Gauge> From(SpecReport report)
    {
        var gauges = new List<Gauge>();
        foreach (var key in Order)
        {
            SpecRow? min = Row(report.Minimum, key), rec = Row(report.Recommended, key);
            if (min?.Ratio is null && rec?.Ratio is null) continue;

            // A mark is what the game asks for, measured against what this PC has.
            double? minMark = Mark(min), recMark = Mark(rec);
            double scale = Math.Max(1, Math.Max(minMark ?? 0, recMark ?? 0)) / 0.9;

            var state = min?.Status == RowStatus.Fail ? GaugeState.Bad
                : min?.Status == RowStatus.Close || rec?.Status is RowStatus.Close or RowStatus.Fail ? GaugeState.Short
                : GaugeState.Good;

            var first = min ?? rec!;
            gauges.Add(new Gauge(key, first.Label, first.Yours, state, 1 / scale, minMark / scale, recMark / scale,
                Words(rec?.Ratio is not null ? rec : min!))
            {
                MinimumText = min?.Required,
                RecommendedText = rec?.Required,
            });
        }
        return gauges;
    }

    static double? Mark(SpecRow? row) => row?.Ratio is { } r ? 1 / Math.Max(r, 0.01) : null;

    static string Words(SpecRow row)
    {
        double ratio = row.Ratio!.Value;
        if (ratio >= 1.1) return string.Create(CultureInfo.InvariantCulture, $"{ratio:0.#}x needed");
        bool memory = row.Key is "ram" or "vram";
        if (ratio >= 0.95) return memory ? "Enough" : "Matches";
        if (memory && row.NeedValue is { } need && row.HaveValue is { } have) return SpecVerdict.Gb(need - have) + " short";
        return string.Create(CultureInfo.InvariantCulture, $"{Math.Round(ratio * 100)}% as fast");
    }

    /// <summary>The parts with no bar: one line for those that are fine, then one for each that is not.</summary>
    public static IReadOnlyList<string> Others(SpecReport report)
    {
        var barred = From(report).Select(g => g.Key).ToHashSet();
        var rows = new[] { report.Minimum, report.Recommended }
            .Where(l => l is not null).SelectMany(l => l!.Rows)
            .Where(r => !barred.Contains(r.Key) && r.Why != UnknownReason.NotListed)
            // A shortage of space has its own line under these.
            .Where(r => !(r.Key == "storage" && r.Status == RowStatus.Warn && report.Summary.StorageNote.Length > 0))
            .GroupBy(r => r.Key).ToList();

        var fine = rows.Where(g => g.All(r => r.Status == RowStatus.Pass)).Select(g => Name(g.Key, g.First().Label)).ToList();
        var lines = new List<string>();
        if (fine.Count > 0)
            lines.Add((fine.Count == 1 ? fine[0] : string.Join(", ", fine.Take(fine.Count - 1)) + " and " + fine[^1]) +
                      (fine.Count == 1 ? " is fine." : " are fine."));
        foreach (var g in rows)
        {
            if (g.FirstOrDefault(r => r.Status != RowStatus.Pass) is not { } bad) continue;
            lines.Add($"{Name(g.Key, bad.Label)}: {(bad.Note.Length > 0 ? bad.Note : bad.Status == RowStatus.Unknown ? "not checked." : "not met.")}");
        }
        return lines;
    }
}
