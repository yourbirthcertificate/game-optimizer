using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>A processor found in text. Kind is exact, variant, estimate or generic.</summary>
public sealed record CpuMatch(string Name, int Score, string Vendor, string Kind);

/// <summary>C# port of the processor half of Game Spec Check's matcher.py; scores in data/cpus.json.</summary>
public static partial class CpuMatcher
{
    static readonly HashSet<string> Stop = new() { "processor", "cpu", "pro", "gold", "silver", "tm", "apu" };
    static readonly Dictionary<string, List<(string[] Key, CpuMatch Cpu)>> Index = new();

    // Typical mainstream desktop Core i5 of each generation; other tiers and laptop chips are derived from it.
    static readonly Dictionary<int, int> I5Base = new()
    {
        [1] = 2500, [2] = 3800, [3] = 4500, [4] = 5000, [5] = 5300, [6] = 5600, [7] = 6100,
        [8] = 9300, [9] = 9600, [10] = 12300, [11] = 17000, [12] = 19500, [13] = 25500, [14] = 26000,
    };
    static readonly Dictionary<int, int> R5Base = new()
    {
        [1] = 12000, [2] = 13200, [3] = 17800, [4] = 16000, [5] = 21500, [6] = 21500, [7] = 27500, [8] = 25000, [9] = 30000,
    };
    static readonly Dictionary<string, double> RyzenTier = new() { ["3"] = 0.6, ["5"] = 1.0, ["7"] = 1.3, ["9"] = 1.9 };
    static readonly Dictionary<string, double> DesktopSuffix = new()
    {
        ["k"] = 1.04, ["kf"] = 1.04, ["ks"] = 1.06, ["f"] = 1.0, ["s"] = 0.93, ["t"] = 0.8, ["te"] = 0.75,
        ["e"] = 0.9, ["c"] = 1.0, ["x"] = 1.03, ["xt"] = 1.04,
    };
    static readonly Dictionary<string, double> MobileSuffix = new()
    {
        ["u"] = 0.6, ["y"] = 0.35, ["m"] = 0.55, ["p"] = 0.7, ["g"] = 0.6, ["h"] = 0.8, ["hs"] = 0.8, ["hq"] = 0.78,
        ["hk"] = 0.82, ["mq"] = 0.78, ["qm"] = 0.78, ["mx"] = 0.8, ["xm"] = 0.8, ["hx"] = 0.9,
    };
    static readonly Dictionary<(string, string), int> GenericTier = new()
    {
        [("i", "3")] = 2500, [("i", "5")] = 4000, [("i", "7")] = 5500, [("i", "9")] = 18000,
        [("ryzen", "3")] = 6500, [("ryzen", "5")] = 12000, [("ryzen", "7")] = 15000, [("ryzen", "9")] = 32000,
        [("ultra", "5")] = 20000, [("ultra", "7")] = 25000, [("ultra", "9")] = 30000,
    };
    static readonly (string Word, int Cores)[] CoreWords =
        { ("single", 1), ("dual", 2), ("triple", 3), ("quad", 4), ("hexa", 6), ("six", 6), ("octa", 8), ("eight", 8) };

    static CpuMatcher()
    {
        using var s = typeof(CpuMatcher).Assembly.GetManifestResourceStream("OptiGame.Core.data.cpus.json")
                      ?? throw new InvalidOperationException("cpus.json is not embedded");
        using var doc = JsonDocument.Parse(s);
        foreach (var c in doc.RootElement.GetProperty("cpus").EnumerateArray())
        {
            var name = c[0].GetString()!;
            var cpu = new CpuMatch(name, c[1].GetInt32(), VendorOf(name), "exact");
            var t = GpuMatcher.Tokens(name, Stop).Where(x => x != "intel").ToList();
            if (t.Count > 1 && t[0] == "core" && t[1] is "i" or "ultra") t.RemoveAt(0);
            if (!Index.TryGetValue(t[0], out var list)) Index[t[0]] = list = new();
            list.Add((t.ToArray(), cpu));
        }
        foreach (var list in Index.Values) list.Sort((a, b) => b.Key.Length.CompareTo(a.Key.Length));
    }

    static string VendorOf(string name) =>
        new[] { "Ryzen", "FX", "Athlon", "Phenom", "A1", "A4", "A6", "A8" }.Any(p => name.StartsWith(p, StringComparison.Ordinal)) ? "amd"
        : name.StartsWith("Snapdragon", StringComparison.Ordinal) ? "qualcomm" : "intel";

    /// <summary>Every processor named in the text.</summary>
    public static List<CpuMatch> Match(string? text)
    {
        var toks = GpuMatcher.Tokens(text, Stop);
        var found = new List<(int At, CpuMatch Cpu)>();
        var covered = new HashSet<int>();
        for (int i = 0; i < toks.Count;)
        {
            (string[] Key, CpuMatch Cpu)? hit = null;
            if (Index.TryGetValue(toks[i], out var list))
                foreach (var entry in list)
                    if (i + entry.Key.Length <= toks.Count && entry.Key.SequenceEqual(toks.Skip(i).Take(entry.Key.Length)))
                    { hit = entry; break; }
            if (hit is not { } h) { i++; continue; }
            int end = i + h.Key.Length;
            for (int j = i; j < end; j++) covered.Add(j);
            found.Add((i, WithSuffix(h.Cpu, end < toks.Count ? toks[end] : "")));
            i = end;
        }
        found.AddRange(FamilyHits(toks, covered));
        var result = found.OrderBy(f => f.At).Select(f => f.Cpu).ToList();
        if (result.Count == 0 && GenericCpu(text) is { } generic) result.Add(generic);
        return result;
    }

    // Same number, different letters: a laptop chip is a different processor.
    static CpuMatch WithSuffix(CpuMatch cpu, string next)
    {
        var key = GpuMatcher.Tokens(cpu.Name, Stop);
        var model = key[^1];
        if (model.Length < 3 || !model.All(char.IsAsciiDigit) || cpu.Vendor == "qualcomm") return cpu;
        var family = key[0] == "ryzen" ? "ryzen" : key.Take(2).Contains("i") ? "i" : "";
        var tier = family.Length > 0 ? key[key.IndexOf(family) + 1] : "";
        if (MobileSuffix.ContainsKey(next) && RyzenTier.ContainsKey(tier))
        {
            var estimate = family == "ryzen" ? EstimateRyzen(tier, model, next) : EstimateIntel(tier, model, next);
            return estimate is { } score ? cpu with { Score = score, Kind = "estimate", Name = cpu.Name + next.ToUpperInvariant() } : cpu;
        }
        return DesktopSuffix.TryGetValue(next, out var factor) && factor != 1.0
            ? cpu with { Score = Round(cpu.Score * factor), Kind = "variant", Name = cpu.Name + next.ToUpperInvariant() }
            : cpu;
    }

    static IEnumerable<(int, CpuMatch)> FamilyHits(List<string> toks, HashSet<int> covered)
    {
        for (int i = 0; i + 1 < toks.Count; i++)
        {
            var family = toks[i];
            var tier = toks[i + 1];
            if (covered.Contains(i) || family is not ("i" or "ryzen" or "ultra") || tier is not ("3" or "5" or "7" or "9")) continue;
            var vendor = family == "ryzen" ? "amd" : "intel";
            var num = i + 2 < toks.Count ? toks[i + 2] : "";
            // "i5 2.4 GHz" has no model number: the next token is a clock speed.
            bool hasModel = num.Length is >= 3 and <= 5 && num.All(char.IsAsciiDigit) && !(i + 3 < toks.Count && toks[i + 3] is "ghz" or "mhz");
            if (hasModel && family != "ultra")
            {
                var suffix = i + 3 < toks.Count && (DesktopSuffix.ContainsKey(toks[i + 3]) || MobileSuffix.ContainsKey(toks[i + 3]) || toks[i + 3] == "ge")
                    ? toks[i + 3] : "";
                if ((family == "ryzen" ? EstimateRyzen(tier, num, suffix) : EstimateIntel(tier, num, suffix)) is { } score)
                {
                    var name = family == "i" ? $"Core i{tier}-{num}{suffix.ToUpperInvariant()}" : $"Ryzen {tier} {num}{suffix.ToUpperInvariant()}";
                    yield return (i, new(name, score, vendor, "estimate"));
                    continue;
                }
            }
            var label = family switch { "i" => $"Core i{tier}", "ryzen" => $"Ryzen {tier}", _ => $"Core Ultra {tier}" };
            if (GenericTier.TryGetValue((family, tier), out var generic))
                yield return (i, new(label + " (any model)", generic, vendor, "generic"));
        }
    }

    static int? EstimateIntel(string tier, string num, string suffix)
    {
        int gen = num.Length == 3 ? 1
            : int.Parse(num.Length == 4 && num[0] != '1' ? num[..1] : num[..2], CultureInfo.InvariantCulture);
        if (!I5Base.TryGetValue(gen, out var baseScore)) return null;
        double mult = tier switch
        {
            "3" => gen <= 7 ? 0.6 : 0.7,
            "5" => 1.0,
            "7" => gen == 11 ? 1.2 : gen <= 10 ? 1.4 : 1.55,
            _ => gen switch { 9 => 1.9, 10 => 1.75, 11 => 1.4, >= 12 => 2.2, _ => 1.8 },
        };
        mult *= MobileSuffix.TryGetValue(suffix, out var m) ? m : DesktopSuffix.GetValueOrDefault(suffix, 1.0);
        return Round(baseScore * mult);
    }

    static int? EstimateRyzen(string tier, string num, string suffix)
    {
        int series = num[0] - '0';
        if (!R5Base.TryGetValue(series, out var baseScore)) return null;
        double mult = RyzenTier[tier];
        if (suffix is "g" or "ge") mult *= series >= 4 ? 0.9 : 0.6;
        else if (suffix == "u") mult *= series >= 4 ? 0.65 : 0.45;
        else mult *= MobileSuffix.TryGetValue(suffix, out var m) ? m : DesktopSuffix.GetValueOrDefault(suffix, 1.0);
        return Round(baseScore * mult);
    }

    /// <summary>"Dual core 2.4 GHz" style requirements: a rough score from the numbers.</summary>
    static CpuMatch? GenericCpu(string? text)
    {
        var low = (text ?? "").ToLowerInvariant();
        int? cores = null;
        foreach (var (word, n) in CoreWords)
            if (Regex.IsMatch(low, $@"\b{word}[\s-]*core")) { cores = n; break; }
        if (cores is null)
        {
            var m = CoresRx().Match(low);
            if (m.Success) cores = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            else if ((m = ThreadsRx().Match(low)).Success) cores = Math.Max(1, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / 2);
        }
        double? ghz = null;
        var g = GhzRx().Match(low);
        if (g.Success) ghz = double.Parse(g.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        else if ((g = MhzRx().Match(low)).Success) ghz = int.Parse(g.Groups[1].Value, CultureInfo.InvariantCulture) / 1000.0;
        if (cores is null && ghz is null) return null;
        int c = cores ?? 1;
        double speed = ghz ?? (c <= 2 ? 2.4 : 3.0);
        c = Math.Min(c, 16);
        int per = c switch { 1 => 200, 2 => 230, 3 => 240, 4 => 250, 6 => 350, 8 => 400, > 8 => 400, _ => 300 };
        var label = c > 1
            ? string.Create(CultureInfo.InvariantCulture, $"{c}-core {speed:0.0} GHz class CPU")
            : string.Create(CultureInfo.InvariantCulture, $"{speed:0.0} GHz single-core class CPU");
        return new(label, Round(c * speed * per), "", "generic");
    }

    static int Round(double v) => (int)Math.Round(v);

    /// <summary>The bar to clear when a requirement lists alternatives: same vendor as ours if listed, else the easiest.</summary>
    public static CpuMatch? PickRequirement(List<CpuMatch> cands, string? localVendor)
    {
        var pool = cands.Where(c => c.Kind != "generic").ToList();
        if (pool.Count == 0) pool = cands;
        var same = pool.Where(c => localVendor is not null && c.Vendor == localVendor).ToList();
        return (same.Count > 0 ? same : pool).MinBy(c => c.Score);
    }

    /// <summary>Best reading of this PC's processor name, or null when unrecognised.</summary>
    public static CpuMatch? Identify(string name)
    {
        var cands = Match(name).Where(c => !(c.Kind == "generic" && c.Vendor.Length == 0)).ToList();
        var named = cands.Where(c => c.Kind != "generic").ToList();
        return (named.Count > 0 ? named : cands).MaxBy(c => c.Score);
    }

    [GeneratedRegex(@"\b(\d{1,2})[\s-]*(?:physical\s*)?cores?\b")] private static partial Regex CoresRx();
    [GeneratedRegex(@"\b(\d{1,2})\s*(?:hardware\s*)?(?:cpu\s*)?threads\b")] private static partial Regex ThreadsRx();
    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*\+?\s*ghz")] private static partial Regex GhzRx();
    [GeneratedRegex(@"(\d{3,4})\s*mhz")] private static partial Regex MhzRx();
}
