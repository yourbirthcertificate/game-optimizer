using System.Text.Json;
using System.Text.Json.Nodes;

namespace OptiGame.Core.Recommend;

/// <summary>One search answer: a Steam app ("steam", app id) or a PCGamingWiki page ("pcgw", page title).</summary>
public sealed record SearchHit(string Source, string Id, string Name);

/// <summary>Finding a game by name. The words typed, or a game's exact title, are all that is sent.</summary>
public static partial class RequirementSource
{
    static readonly TimeSpan SearchTtl = TimeSpan.FromDays(1);

    /// <summary>Steam's games first, then wiki pages Steam does not list. Null when neither source gave an answer.</summary>
    public static async Task<IReadOnlyList<SearchHit>?> SearchAsync(string term, CancellationToken ct = default)
    {
        term = term.Trim();
        if (term.Length > 100) term = term[..100];
        if (term.Length < 2) return Array.Empty<SearchHit>();
        var key = term.ToLowerInvariant();

        var steam = CachedAsync($"steamsearch2:{key}", SearchTtl, () => FetchBodyAsync(Steam,
            $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(term)}&l=english&cc=US", ct), ct);
        var wiki = CachedAsync($"pcgwsearch2:{key}", SearchTtl, () => FetchBodyAsync(Pcgw,
            "https://www.pcgamingwiki.com/w/api.php?action=opensearch&limit=8&namespace=0&format=json&search=" + Uri.EscapeDataString(term), ct), ct);
        var (s, _) = await steam;
        var (w, _) = await wiki;
        if (s is null && w is null) return null;
        return Merge(ParseSteamSearch(s?["body"]?.GetValue<string>() ?? ""), ParsePcgwSearch(w?["body"]?.GetValue<string>() ?? ""));
    }

    static async Task<JsonNode?> FetchBodyAsync(Host host, string url, CancellationToken ct)
    {
        using var resp = await host.SendAsync(url, ct);
        resp.EnsureSuccessStatusCode();
        return new JsonObject { ["body"] = await resp.Content.ReadAsStringAsync(ct) };
    }

    /// <summary>The requirement blocks of one wiki page. Null when there is no answer or no such page.</summary>
    public static async Task<(string Name, string? SteamAppId, string Wikitext)?> PcgwPageAsync(string title, CancellationToken ct = default)
    {
        var (page, _) = await CachedAsync($"pcgwgame3:{title.ToLowerInvariant()}", GameTtl, () => FetchPcgwPageAsync(title, ct), ct);
        if (page?["wikitext"]?.GetValue<string>() is not { } text) return null;
        return (page["name"]?.GetValue<string>() ?? title, page["steam_appid"]?.GetValue<string>(), text);
    }

    public static List<SearchHit> ParseSteamSearch(string json)
    {
        var hits = new List<SearchHit>();
        try
        {
            if (JsonNode.Parse(json)?["items"] is not JsonArray items) return hits;
            foreach (var item in items.OfType<JsonObject>())
            {
                var type = item["type"]?.ToString();
                var id = item["id"]?.ToString() ?? "";
                if (type is not (null or "app" or "game") || id.Length == 0 || !id.All(char.IsAsciiDigit)) continue;
                if (item["name"] is JsonValue v && v.TryGetValue<string>(out var name) && name.Trim().Length > 0)
                    hits.Add(new("steam", id, name.Trim()));
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        return hits;
    }

    public static List<SearchHit> ParsePcgwSearch(string json)
    {
        var hits = new List<SearchHit>();
        try
        {
            if (JsonNode.Parse(json) is not JsonArray { Count: > 1 } root || root[1] is not JsonArray titles) return hits;
            foreach (var t in titles)
                if (t is JsonValue v && v.TryGetValue<string>(out var title) && title.Trim().Length > 0)
                    hits.Add(new("pcgw", title, title));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        return hits;
    }

    public static IReadOnlyList<SearchHit> Merge(IReadOnlyList<SearchHit> steam, IReadOnlyList<SearchHit> wiki)
    {
        static string Plain(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var seen = steam.Select(h => Plain(h.Name)).ToHashSet();
        return steam.Concat(wiki.Where(h => !seen.Contains(Plain(h.Name)))).ToList();
    }
}
