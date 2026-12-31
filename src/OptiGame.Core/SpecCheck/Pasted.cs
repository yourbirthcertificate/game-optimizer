using System.Text.RegularExpressions;

namespace OptiGame.Core.SpecCheck;

/// <summary>One level as read from pasted text, for the person to check before it is compared.</summary>
/// <param name="Fields">os, cpu, gpu, ram, vram, directx, storage: only what was found.</param>
/// <param name="Uncertain">Fields guessed from a line without a label, or naming no exact part.</param>
/// <param name="Unused">Lines that gave nothing.</param>
public sealed record PasteRead(Dictionary<string, string> Fields, string Raw, List<string> Uncertain, List<string> Unused);

/// <summary>
/// Requirements pasted from anywhere. Port of Game Spec Check's paste.py: a field under a label is taken as
/// written, a field guessed from an unlabelled line is marked, and a field that cannot be found stays empty.
/// </summary>
public static partial class Pasted
{
    public const int MaxText = 6000;
    public static readonly IReadOnlyList<string> Fields = new[] { "os", "cpu", "gpu", "ram", "vram", "directx", "storage" };

    static readonly string[] VideoMemoryLabels = { "video memory", "vram", "graphics memory", "dedicated video memory", "video ram" };

    static readonly (string Key, Regex Rx)[] Guesses =
    {
        ("ram", Guess(@"\d+(?:[.,]\d+)?\s*(?:gb|mb)\s*(?:of\s+)?(?:system\s+)?(?:ram|memory)\b")),
        ("vram", Guess(@"\d+(?:[.,]\d+)?\s*(?:gb|mb)\s*(?:of\s+)?(?:dedicated\s+)?(?:vram|video\s*memory)")),
        ("storage", Guess(@"\d+(?:[.,]\d+)?\s*(?:tb|gb|mb)\b.*\b(?:storage|disk|space|ssd|hdd|drive)\b|\b(?:storage|disk|space|ssd|hdd)\b.*\d+\s*(?:tb|gb|mb)\b")),
        ("directx", Guess(@"\bdirect\s*x\s*\d{1,2}|\bdx\s*1[0-2]\b")),
        ("os", Guess(@"\bwindows\b|\bwin\s*(?:7|8|10|11)\b")),
    };

    static Regex Guess(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static (PasteRead? Minimum, PasteRead? Recommended) Read(string? text)
    {
        var (min, rec) = Split(text ?? "");
        return (min is null ? null : ReadLevel(min), rec is null ? null : ReadLevel(rec));
    }

    /// <summary>What will be compared. Null when there is no field: empty fields are not checked.</summary>
    public static RequirementLevel? Level(PastedLevel? level) =>
        level is { Fields.Count: > 0 } ? RequirementLevel.From(level.Fields, level.Raw) : null;

    static (string? Minimum, string? Recommended) Split(string text)
    {
        if (text.Length > MaxText) text = text[..MaxText];
        text = text.Replace("\r\n", "\n");
        var marks = Heading().Matches(text);
        if (marks.Count == 0) return (text.Trim().Length > 0 ? text.Trim() : null, null);

        string? min = null, rec = null;
        for (int i = 0; i < marks.Count; i++)
        {
            int from = marks[i].Index + marks[i].Length, to = i + 1 < marks.Count ? marks[i + 1].Index : text.Length;
            var chunk = text[from..Math.Max(from, to)].Trim();
            if (chunk.Length == 0) continue;
            if (marks[i].Groups[1].Value.StartsWith("min", StringComparison.OrdinalIgnoreCase)) min ??= chunk;
            else rec ??= chunk;
        }
        var before = text[..marks[0].Index].Trim();
        if (before.Length > 0) min ??= before;
        return (min, rec);
    }

    static PasteRead ReadLevel(string text)
    {
        var fields = new Dictionary<string, string>();
        var uncertain = new List<string>();
        var unlabelled = new List<string>();
        foreach (var line in text.Split('\n').Select(l => Bullet().Replace(l, "").Trim()).Where(l => l.Length > 0))
        {
            var m = Label().Match(line);
            var label = m.Success ? m.Groups[1].Value.ToLowerInvariant().Trim() : "";
            var key = VideoMemoryLabels.Contains(label) ? "vram" : RequirementLevel.Labels.GetValueOrDefault(label);
            if (key is not null && !fields.ContainsKey(key)) fields[key] = m.Groups[2].Value.Trim();
            else unlabelled.Add(line);
        }

        var used = new HashSet<string>();
        foreach (var line in unlabelled)
        {
            var key = Guesses.FirstOrDefault(g => !fields.ContainsKey(g.Key) && g.Rx.IsMatch(line)).Key;
            if (key is null && !fields.ContainsKey("cpu") && CpuMatcher.Match(line).Count > 0 && Recommend.GpuMatcher.Match(line).Count == 0) key = "cpu";
            if (key is null && !fields.ContainsKey("gpu") && Recommend.GpuMatcher.Match(line).Count > 0) key = "gpu";
            if (key is null) continue;
            fields[key] = line;
            uncertain.Add(key);
            used.Add(line);
        }

        // A labelled field that names no exact part is worth a second look too.
        if (fields.TryGetValue("cpu", out var cpu) && !uncertain.Contains("cpu") && CpuMatcher.Match(cpu).All(c => c.Kind == "generic")) uncertain.Add("cpu");
        if (fields.TryGetValue("gpu", out var gpu) && !uncertain.Contains("gpu") && Recommend.GpuMatcher.Match(gpu).All(g => g.Kind == "generic")) uncertain.Add("gpu");

        return new(fields, text.Trim(), uncertain, unlabelled.Where(l => !used.Contains(l)).Take(20).ToList());
    }

    [GeneratedRegex(@"^\s*(minimum|min\.?|recommended|rec\.?)\b(?:\s+(?:system\s+)?requirements?)?\s*[:\-]?\s*", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex Heading();
    [GeneratedRegex(@"^[\s•·*\-–—>]+")]
    private static partial Regex Bullet();
    [GeneratedRegex(@"^([A-Za-z][A-Za-z /]{1,30}?)\s*[®™]?\s*[:\-–]\s*(\S.*)$")]
    private static partial Regex Label();
}
