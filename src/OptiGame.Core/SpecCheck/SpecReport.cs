using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>The answer for one game: the words, and the rows behind them per published level.</summary>
public sealed record SpecReport(SpecSummary Summary, LevelResult? Minimum, LevelResult? Recommended)
{
    public static SpecReport From(LocalSpecs pc, string? minimumHtml, string? recommendedHtml, bool installed) =>
        FromLevels(pc, RequirementLevel.FromSteam(minimumHtml), RequirementLevel.FromSteam(recommendedHtml), installed);

    public static SpecReport FromLevels(LocalSpecs pc, RequirementLevel? minimum, RequirementLevel? recommended, bool installed)
    {
        LevelResult? Check(RequirementLevel? level) => level is null ? null : SpecVerdict.Compare(pc, level, installed);
        LevelResult? min = Check(minimum), rec = Check(recommended);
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
