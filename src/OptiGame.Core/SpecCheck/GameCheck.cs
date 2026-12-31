using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>A check of one game. Without a report, <see cref="Problem"/> says why.</summary>
public sealed record CheckResult(SpecReport? Report, string Name, string? SteamAppId, string SourceName, string Problem = "");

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
        if (hit.Source == "steam")
        {
            var report = await SpecReport.ForSteamAppAsync(hit.Id, pc, installed, ct);
            return new(report, hit.Name, hit.Id, "Steam", report is null
                ? "Steam's requirements could not be read and nothing is cached. Try again when you are online." : "");
        }
        if (await RequirementSource.PcgwPageAsync(hit.Id, ct) is not { } page)
            return new(null, hit.Name, null, "PCGamingWiki", "PCGamingWiki's page could not be read. Try again when you are online.");
        var (min, rec) = RequirementLevel.FromPcgw(page.Wikitext);
        return new(SpecReport.FromLevels(pc, min, rec, installed), page.Name, page.SteamAppId, "PCGamingWiki");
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
