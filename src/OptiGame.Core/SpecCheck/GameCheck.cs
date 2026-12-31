using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>A check of one game. Without a report, <see cref="Problem"/> says why.</summary>
public sealed record CheckResult(SpecReport? Report, string Name, string? SteamAppId, string SourceName, string Problem = "")
{
    /// <summary>Why the source is not the one you would expect.</summary>
    public string Note { get; init; } = "";
}

/// <summary>What one lookup found, not yet compared with any PC. Without requirements, <see cref="Problem"/> says why.</summary>
public sealed record GameLevels(string Name, string? SteamAppId, string SourceName, RequirementLevel? Minimum, RequirementLevel? Recommended)
{
    public string Problem { get; init; } = "";
    /// <summary>Why the source is not the one you would expect.</summary>
    public string Note { get; init; } = "";

    public CheckResult Check(LocalSpecs pc, bool installed) => Problem.Length > 0
        ? new(null, Name, SteamAppId, SourceName, Problem)
        : new(SpecReport.FromLevels(pc, Minimum, Recommended, installed), Name, SteamAppId, SourceName) { Note = Note };
}

/// <summary>Looks a game up and compares it: by search hit, by Steam app id, or by exact title.</summary>
public static class GameCheck
{
    public static SearchHit? Exact(IEnumerable<SearchHit> hits, string title)
    {
        static string Plain(string s) => s.Replace("®", "").Replace("™", "").Replace("©", "").Trim();
        return hits.FirstOrDefault(h => string.Equals(Plain(h.Name), Plain(title), StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<CheckResult> ForHitAsync(SearchHit hit, LocalSpecs pc, bool installed, CancellationToken ct = default) =>
        (await LevelsForHitAsync(hit, ct)).Check(pc, installed);

    /// <summary>One lookup that can then be compared with any number of PCs.</summary>
    public static async Task<GameLevels> LevelsForHitAsync(SearchHit hit, CancellationToken ct = default)
    {
        if (hit.Source == "steam") return await SteamLevelsAsync(hit, ct);
        if (await RequirementSource.PcgwPageAsync(hit.Id, ct) is not { } page)
            return new(hit.Name, null, "PCGamingWiki", null, null) { Problem = "PCGamingWiki's page could not be read. Try again when you are online." };
        var (min, rec) = RequirementLevel.FromPcgw(page.Wikitext);
        return new(page.Name, page.SteamAppId, "PCGamingWiki", min, rec);
    }

    /// <summary>Steam's requirements; PCGamingWiki's when Steam has none that name a part.</summary>
    static async Task<GameLevels> SteamLevelsAsync(SearchHit hit, CancellationToken ct)
    {
        var blocks = await RequirementSource.SteamBlocksAsync(hit.Id, ct);
        var min = RequirementLevel.FromSteam(blocks?.Minimum);
        var rec = RequirementLevel.FromSteam(blocks?.Recommended);
        if (!Usable(min) && !Usable(rec) && await WikiAsync(hit.Id, ct) is { } wiki)
            return new(hit.Name, hit.Id, "PCGamingWiki", wiki.Minimum, wiki.Recommended)
            {
                Note = blocks is null
                    ? "Steam's requirements could not be read, so PCGamingWiki's are shown."
                    : "Steam lists no usable requirements, so PCGamingWiki's are shown.",
            };
        return blocks is null
            ? new(hit.Name, hit.Id, "Steam", null, null) { Problem = "Steam's requirements could not be read and nothing is cached. Try again when you are online." }
            : new(hit.Name, hit.Id, "Steam", min, rec);
    }

    static bool Usable(RequirementLevel? level) => level is not null && (level.Cpus.Count > 0 || level.Gpus.Count > 0 || level.RamGb is not null);

    /// <summary>The wiki's levels for a Steam app. Null when it has no page or nothing usable on it.</summary>
    static async Task<(RequirementLevel? Minimum, RequirementLevel? Recommended)?> WikiAsync(string appId, CancellationToken ct)
    {
        if (await RequirementSource.PcgwTitleAsync(appId, ct) is not { } title) return null;
        if (await RequirementSource.PcgwPageAsync(title, ct) is not { } page) return null;
        var (min, rec) = RequirementLevel.FromPcgw(page.Wikitext);
        return Usable(min) || Usable(rec) ? (min, rec) : null;
    }

    /// <summary>Where PCGamingWiki differs from a Steam answer. Empty when it does not, or cannot be asked.</summary>
    public static async Task<IReadOnlyList<string>> DifferencesAsync(CheckResult result, LocalSpecs pc, bool installed, CancellationToken ct = default)
    {
        if (result is not { SourceName: "Steam", Report: { } steam, SteamAppId: { } appId }) return Array.Empty<string>();
        return await WikiAsync(appId, ct) is { } wiki
            ? SecondOpinion.Differences(steam, SpecReport.FromLevels(pc, wiki.Minimum, wiki.Recommended, installed))
            : Array.Empty<string>();
    }

    /// <summary>For a game in the library. Without an app id the title has to match exactly.</summary>
    public static async Task<CheckResult> ForGameAsync(string? steamAppId, string title, LocalSpecs pc, bool installed, CancellationToken ct = default) =>
        (await LevelsForGameAsync(steamAppId, title, ct)).Check(pc, installed);

    public static async Task<GameLevels> LevelsForGameAsync(string? steamAppId, string title, CancellationToken ct = default)
    {
        if (steamAppId is not null) return await LevelsForHitAsync(new("steam", steamAppId, title), ct);
        var hits = await RequirementSource.SearchAsync(title, ct);
        if (hits is null)
            return new(title, null, "", null, null) { Problem = "Steam and PCGamingWiki could not be reached. Try again when you are online." };
        return Exact(hits, title) is { } hit
            ? await LevelsForHitAsync(hit, ct)
            : new(title, null, "", null, null) { Problem = "No Steam or PCGamingWiki page has this exact title. You can link a Steam app id in the game's Settings panel." };
    }
}
