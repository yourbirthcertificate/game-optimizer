using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>A check of one game. Without a report, <see cref="Problem"/> says why.</summary>
public sealed record CheckResult(SpecReport? Report, string Name, string? SteamAppId, string SourceName, string Problem = "")
{
    /// <summary>Why the source is not the one you would expect.</summary>
    public string Note { get; init; } = "";
}

/// <summary>Looks a game up and compares it: by search hit, by Steam app id, or by exact title.</summary>
public static class GameCheck
{
    public static SearchHit? Exact(IEnumerable<SearchHit> hits, string title)
    {
        static string Plain(string s) => s.Replace("®", "").Replace("™", "").Replace("©", "").Trim();
        return hits.FirstOrDefault(h => string.Equals(Plain(h.Name), Plain(title), StringComparison.OrdinalIgnoreCase));
    }

    public static async Task<CheckResult> ForHitAsync(SearchHit hit, LocalSpecs pc, bool installed, CancellationToken ct = default)
    {
        if (hit.Source == "steam") return await ForSteamAsync(hit, pc, installed, ct);
        if (await RequirementSource.PcgwPageAsync(hit.Id, ct) is not { } page)
            return new(null, hit.Name, null, "PCGamingWiki", "PCGamingWiki's page could not be read. Try again when you are online.");
        var (min, rec) = RequirementLevel.FromPcgw(page.Wikitext);
        return new(SpecReport.FromLevels(pc, min, rec, installed), page.Name, page.SteamAppId, "PCGamingWiki");
    }

    /// <summary>Steam's requirements; PCGamingWiki's when Steam has none that name a part.</summary>
    static async Task<CheckResult> ForSteamAsync(SearchHit hit, LocalSpecs pc, bool installed, CancellationToken ct)
    {
        var blocks = await RequirementSource.SteamBlocksAsync(hit.Id, ct);
        var min = RequirementLevel.FromSteam(blocks?.Minimum);
        var rec = RequirementLevel.FromSteam(blocks?.Recommended);
        if (!Usable(min) && !Usable(rec) && await WikiAsync(hit.Id, ct) is { } wiki)
            return new(SpecReport.FromLevels(pc, wiki.Minimum, wiki.Recommended, installed), hit.Name, hit.Id, "PCGamingWiki")
            {
                Note = blocks is null
                    ? "Steam's requirements could not be read, so PCGamingWiki's are shown."
                    : "Steam lists no usable requirements, so PCGamingWiki's are shown.",
            };
        return blocks is null
            ? new(null, hit.Name, hit.Id, "Steam", "Steam's requirements could not be read and nothing is cached. Try again when you are online.")
            : new(SpecReport.FromLevels(pc, min, rec, installed), hit.Name, hit.Id, "Steam");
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
    public static async Task<CheckResult> ForGameAsync(string? steamAppId, string title, LocalSpecs pc, bool installed, CancellationToken ct = default)
    {
        if (steamAppId is not null) return await ForHitAsync(new("steam", steamAppId, title), pc, installed, ct);
        var hits = await RequirementSource.SearchAsync(title, ct);
        if (hits is null)
            return new(null, title, null, "", "Steam and PCGamingWiki could not be reached. Try again when you are online.");
        return Exact(hits, title) is { } hit
            ? await ForHitAsync(hit, pc, installed, ct)
            : new(null, title, null, "", "No Steam or PCGamingWiki page has this exact title. You can link a Steam app id in the game's Settings panel.");
    }
}
