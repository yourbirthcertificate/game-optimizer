using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>The answer for one game: the words, and the rows behind them per published level.</summary>
public sealed record SpecReport(SpecSummary Summary, LevelResult? Minimum, LevelResult? Recommended)
{
    public static SpecReport From(LocalSpecs pc, string? minimumHtml, string? recommendedHtml, bool installed)
    {
        LevelResult? Check(string? html) =>
            RequirementLevel.FromSteam(html) is { } level ? SpecVerdict.Compare(pc, level, installed) : null;
        LevelResult? min = Check(minimumHtml), rec = Check(recommendedHtml);
        return new(SpecVerdict.Summarize(min, rec), min, rec);
    }

    /// <summary>
    /// Checks a game by Steam app id, using the same cached lookup as the recommendation.
    /// Null when there is no answer (offline with nothing cached, or Steam did not reply).
    /// </summary>
    public static async Task<SpecReport?> ForSteamAppAsync(string appId, LocalSpecs pc, bool installed, CancellationToken ct = default) =>
        await RequirementSource.SteamBlocksAsync(appId, ct) is { } blocks
            ? From(pc, blocks.Minimum, blocks.Recommended, installed)
            : null;
}
