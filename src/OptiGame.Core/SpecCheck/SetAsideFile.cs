using System.Globalization;
using System.Text.Json;
using OptiGame.Core.Safety;

namespace OptiGame.Core.SpecCheck;

/// <summary>
/// A list the person saved, as JSON in the data folder. A file that cannot be read is renamed, never
/// overwritten, so nothing saved is lost without a trace.
/// </summary>
internal static class SetAsideFile
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static (List<T> Items, string Problem) Load<T>(string name) where T : class
    {
        var path = Path.Combine(AppPaths.DataDir, name + ".json");
        if (!File.Exists(path)) return (new(), "");
        try
        {
            return ((JsonSerializer.Deserialize<List<T?>>(File.ReadAllText(path)) ?? new()).OfType<T>().ToList(), "");
        }
        catch (JsonException)
        {
            var aside = name + ".bad-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".json";
            File.Move(path, Path.Combine(AppPaths.DataDir, aside));
            return (new(), "The saved list could not be read, so it was set aside as " + aside + ".");
        }
    }

    public static void Save<T>(string name, List<T> items)
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        DurableFile.Replace(Path.Combine(AppPaths.DataDir, name + ".json"), JsonSerializer.Serialize(items, Json));
    }

    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>One line of typed text: no control characters, trimmed and cut.</summary>
    public static string Clean(string text, int max)
    {
        var s = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return s.Length > max ? s[..max] : s;
    }
}
