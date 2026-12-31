using System.Text.Json;
using System.Text.Json.Serialization;
using OptiGame.Core.Safety;

namespace OptiGame.Core.SpecCheck;

public sealed record Badge(AnswerTone Tone, string Headline, string Line, DateTime CheckedUtc);

/// <summary>
/// The last answer per game, so the list can show it without looking everything up again. A cache, in
/// verdicts.json: answers for other hardware, older than 30 days or in an unreadable file are dropped.
/// </summary>
public sealed class BadgeStore
{
    sealed record Saved(string? Pc, Dictionary<string, Badge?>? Games);

    static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);
    static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    readonly Dictionary<string, Badge> _games = new();
    readonly string _pc;

    BadgeStore(string pc) => _pc = pc;

    static string FilePath => Path.Combine(AppPaths.DataDir, "verdicts.json");

    public static BadgeStore Load(string pc, DateTime? now = null)
    {
        var store = new BadgeStore(pc);
        try
        {
            if (!File.Exists(FilePath)) return store;
            var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath), Json);
            if (saved?.Pc != pc || saved.Games is null) return store;
            foreach (var (id, badge) in saved.Games)
                if (badge is { Headline: not null, Line: not null } && (now ?? DateTime.UtcNow) - badge.CheckedUtc < MaxAge)
                    store._games[id] = badge;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        return store;
    }

    public Badge? Get(string gameId) => _games.GetValueOrDefault(gameId);

    public Badge Set(string gameId, Answer answer, DateTime? now = null) =>
        _games[gameId] = new(answer.Tone, answer.Headline, answer.Line, now ?? DateTime.UtcNow);

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        DurableFile.Replace(FilePath, JsonSerializer.Serialize(new Saved(_pc, _games.ToDictionary(g => g.Key, g => (Badge?)g.Value)), Json));
    }
}
