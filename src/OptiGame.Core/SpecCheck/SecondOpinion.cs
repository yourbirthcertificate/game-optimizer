namespace OptiGame.Core.SpecCheck;

/// <summary>Where two sources' requirements differ materially, in plain sentences. Port of compare.disagreements.</summary>
public static class SecondOpinion
{
    public static IReadOnlyList<string> Differences(SpecReport steam, SpecReport wiki)
    {
        var lines = new List<string>();
        foreach (var (name, a, b) in new[] { ("Minimum", steam.Minimum, wiki.Minimum), ("Recommended", steam.Recommended, wiki.Recommended) })
        {
            if (a is null || b is null) continue;
            (SpecRow? A, SpecRow? B) Rows(string key) => (a.Rows.FirstOrDefault(r => r.Key == key), b.Rows.FirstOrDefault(r => r.Key == key));

            foreach (var (key, what) in new[] { ("ram", "memory"), ("vram", "video memory") })
            {
                var (x, y) = Rows(key);
                if (x?.NeedValue is { } p && y?.NeedValue is { } q && Math.Abs(p - q) > 0.01)
                    lines.Add($"{name} {what}: Steam asks for {SpecVerdict.Gb(p)}, PCGamingWiki for {SpecVerdict.Gb(q)}.");
            }
            foreach (var (key, what) in new[] { ("cpu", "processor"), ("gpu", "graphics") })
            {
                var (x, y) = Rows(key);
                if (x?.Ratio is { } p && y?.Ratio is { } q && p > 0 && q > 0 && Math.Max(p, q) / Math.Min(p, q) >= 1.3)
                    lines.Add($"{name} {what}: Steam lists {x.Target}, PCGamingWiki lists {y.Target}.");
            }
            if (a.Verdict != b.Verdict && a.Verdict is not (LevelVerdict.Partial or LevelVerdict.Unknown)
                && b.Verdict is not (LevelVerdict.Partial or LevelVerdict.Unknown))
                lines.Add($"The {name.ToLowerInvariant()} check gives a different answer with each source.");
        }
        return lines;
    }
}
