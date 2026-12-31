using System.Globalization;
using System.Text.Json;
using OptiGame.Core.Recommend;
using OptiGame.Core.Safety;

namespace OptiGame.Core.SpecCheck;

/// <summary>Pasted requirements as the person accepted them.</summary>
public sealed record PastedLevel(Dictionary<string, string> Fields, string Raw);

/// <summary>A game saved for later. <see cref="Source"/> is "steam", "pcgw" or "pasted".</summary>
public sealed record WantedGame(string Id, string Title, string Source, string? Ref, DateTime AddedUtc,
    PastedLevel? Minimum = null, PastedLevel? Recommended = null);

/// <summary>
/// Wanted games, in wanted.json in the data folder. A file that cannot be read is renamed, never overwritten,
/// and the list starts again with <see cref="Problem"/> saying so.
/// </summary>
public sealed class WantedList
{
    public const int Max = 500;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    readonly List<WantedGame> _items;

    WantedList(List<WantedGame> items) => _items = items;

    static string FilePath => Path.Combine(AppPaths.DataDir, "wanted.json");

    public IReadOnlyList<WantedGame> Items => _items;
    public string Problem { get; private set; } = "";

    public static WantedList Load()
    {
        var path = FilePath;
        if (!File.Exists(path)) return new(new());
        try
        {
            var items = JsonSerializer.Deserialize<List<WantedGame?>>(File.ReadAllText(path)) ?? new();
            return new(items.OfType<WantedGame>()
                .Where(w => !string.IsNullOrEmpty(w.Id) && !string.IsNullOrEmpty(w.Title) && w.Source is "steam" or "pcgw" or "pasted")
                .Take(Max).ToList());
        }
        catch (JsonException)
        {
            var aside = Path.Combine(AppPaths.DataDir,
                "wanted.bad-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json");
            File.Move(path, aside);
            return new(new()) { Problem = "The saved list could not be read, so it was set aside as " + Path.GetFileName(aside) + "." };
        }
    }

    /// <summary>Saves a game from a search. The one already saved comes back. Null when the list is full.</summary>
    public WantedGame? Add(SearchHit hit)
    {
        if (_items.FirstOrDefault(w => w.Source == hit.Source && w.Ref == hit.Id) is { } old) return old;
        return Append(new(NewId(), Clean(hit.Name, 160), hit.Source, hit.Id, DateTime.UtcNow));
    }

    /// <summary>Saves pasted requirements. Null when there is no field to compare, or the list is full.</summary>
    public WantedGame? AddPasted(string title, PastedLevel? minimum, PastedLevel? recommended)
    {
        static PastedLevel? Keep(PastedLevel? level)
        {
            if (level is null) return null;
            var fields = level.Fields.Where(f => Pasted.Fields.Contains(f.Key) && f.Value.Trim().Length > 0)
                .ToDictionary(f => f.Key, f => Clean(f.Value, 400));
            return fields.Count == 0 ? null : new(fields, level.Raw.Length > Pasted.MaxText ? level.Raw[..Pasted.MaxText] : level.Raw);
        }

        var (min, rec) = (Keep(minimum), Keep(recommended));
        if (min is null && rec is null) return null;
        var name = Clean(title, 160);
        return Append(new(NewId(), name.Length > 0 ? name : "Pasted game", "pasted", null, DateTime.UtcNow, min, rec));
    }

    public bool Remove(string id)
    {
        if (_items.RemoveAll(w => w.Id == id) == 0) return false;
        Save();
        return true;
    }

    WantedGame? Append(WantedGame game)
    {
        if (_items.Count >= Max)
        {
            Problem = "You can save up to " + Max.ToString(CultureInfo.InvariantCulture) + " wanted games.";
            return null;
        }
        _items.Add(game);
        Save();
        return game;
    }

    void Save()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        DurableFile.Replace(FilePath, JsonSerializer.Serialize(_items, Json));
    }

    static string NewId() => Guid.NewGuid().ToString("N")[..12];

    static string Clean(string text, int max)
    {
        var s = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return s.Length > max ? s[..max] : s;
    }
}
