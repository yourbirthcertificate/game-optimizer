using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>One published level (minimum or recommended) reduced to comparable numbers. Port of requirements.py.</summary>
public sealed partial class RequirementLevel
{
    public IReadOnlyDictionary<string, string> Fields { get; private init; } = new Dictionary<string, string>();
    public string Raw { get; private init; } = "";
    public double? OsVersion { get; private init; }
    public bool Needs64Bit { get; private init; }
    public List<CpuMatch> Cpus { get; private init; } = new();
    public List<GpuMatch> Gpus { get; private init; } = new();
    public double? RamGb { get; private init; }
    public double? VramGb { get; private init; }
    public int? DirectX { get; private init; }
    public double? StorageGb { get; private init; }

    public string? Field(string key) => Fields.GetValueOrDefault(key);

    internal static readonly Dictionary<string, string> Labels = new()
    {
        ["os"] = "os", ["operating system"] = "os", ["supported os"] = "os",
        ["processor"] = "cpu", ["cpu"] = "cpu",
        ["memory"] = "ram", ["ram"] = "ram", ["system memory"] = "ram",
        ["graphics"] = "gpu", ["video card"] = "gpu", ["video"] = "gpu", ["graphics card"] = "gpu", ["gpu"] = "gpu",
        ["directx"] = "directx", ["directx version"] = "directx", ["directx®"] = "directx",
        ["storage"] = "storage", ["hard drive"] = "storage", ["hard disk space"] = "storage",
        ["hard disk"] = "storage", ["hdd"] = "storage", ["disk space"] = "storage",
    };

    // VRAM -> the kind of card that shipped with that much memory.
    static readonly (double Gb, int Score)[] VramClass =
    {
        (0.064, 30), (0.128, 60), (0.256, 150), (0.512, 400), (1, 900), (2, 2500), (3, 4500), (4, 6500), (6, 10000),
        (8, 14000), (12, 20000), (16, 26000),
    };
    static readonly Dictionary<int, int> DxClass = new() { [8] = 20, [9] = 100, [10] = 400, [11] = 800, [12] = 2500 };

    /// <summary>One Steam requirements blob (HTML). Null when there is nothing in it.</summary>
    public static RequirementLevel? FromSteam(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var fields = new Dictionary<string, string>();
        foreach (Match m in FieldRx().Matches(html))
        {
            var value = Regex.Replace(Text(m.Groups[2].Value), @"\s*\n\s*", " ").Trim();
            if (Labels.TryGetValue(Text(m.Groups[1].Value).ToLowerInvariant().Trim(' ', '*'), out var key) && value.Length > 0)
                fields.TryAdd(key, value);
        }
        var raw = Regex.Replace(Text(html), @"\n{2,}", "\n");
        raw = Regex.Replace(raw, @"^(minimum|recommended)\s*:?\s*", "", RegexOptions.IgnoreCase).Trim();
        if (fields.Count == 0)
            foreach (var line in raw.Split('\n'))   // older listings: plain "Label: value" lines
            {
                var m = LineRx().Match(line.Trim());
                if (m.Success && Labels.TryGetValue(m.Groups[1].Value.ToLowerInvariant().Trim(), out var key))
                    fields.TryAdd(key, m.Groups[2].Value.Trim());
            }
        return fields.Count == 0 && raw.Length == 0 ? null : From(fields, raw);
    }

    /// <summary>The Windows block of a PCGamingWiki page. Both levels are null when it has none.</summary>
    public static (RequirementLevel? Minimum, RequirementLevel? Recommended) FromPcgw(string wikitext)
    {
        foreach (var p in RequirementSource.PcgwWindowsBlocks(wikitext))
        {
            RequirementLevel? Level(string prefix)
            {
                string Alts(string name) => string.Join(" / ",
                    new[] { "", "2", "3" }.Select(n => p.GetValueOrDefault(prefix + name + n) ?? "").Where(v => v.Length > 0));
                var f = new Dictionary<string, string>();
                if (p.GetValueOrDefault(prefix + "OS") is { Length: > 0 } os)
                    f["os"] = os.Contains("win", StringComparison.OrdinalIgnoreCase) ? os : "Windows " + os;
                foreach (var (name, key) in new[] { ("CPU", "cpu"), ("RAM", "ram"), ("HD", "storage"), ("GPU", "gpu"), ("DX", "directx") })
                    if (Alts(name) is { Length: > 0 } v) f[key] = v;
                if (p.GetValueOrDefault(prefix + "VRAM") is { Length: > 0 } vram) f["vram"] = vram;
                return f.Count == 0 ? null : From(f, "");
            }

            RequirementLevel? min = Level("min"), rec = Level("rec");
            if (min is not null || rec is not null) return (min, rec);
        }
        return (null, null);
    }

    /// <summary>Fields (os, cpu, ram, gpu, vram, directx, storage) into numbers.</summary>
    public static RequirementLevel From(IReadOnlyDictionary<string, string> f, string raw)
    {
        string? Get(string k) => f.TryGetValue(k, out var v) ? v : null;
        var whole = string.Join(" ", f.Values.Prepend(raw));
        bool plain = f.Count == 0;

        var cpuText = Get("cpu") ?? (plain ? raw : "");
        var gpuText = Get("gpu") ?? (plain ? raw : "");

        var ram = SizeGb(Get("ram"));
        if (ram is null && plain && RamRx().Match(raw) is { Success: true } rm) ram = SizeGb(rm.Value);

        var vram = SizeGb(Get("vram"));
        if (vram is null && VramRx().Match(gpuText) is { Success: true } vm) vram = SizeGb(vm.Value);

        int? dx = null;
        var d = Regex.Match(Get("directx") ?? "", @"\d{1,2}");
        var dv = d.Success ? d.Value : Regex.Match(gpuText, @"(?:directx|dx)\W{0,3}(\d{1,2})", RegexOptions.IgnoreCase).Groups[1].Value;
        if (int.TryParse(dv, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 7 and <= 12) dx = n;

        var gpus = gpuText.Length > 0 ? GpuMatcher.Match(gpuText) : new();
        if (gpus.All(g => g.Kind == "generic"))
        {
            // No card named: fall back to the memory size, then the DirectX level.
            var size = vram ?? (Get("gpu") is not null ? SizeGb(gpuText) : null);
            if (size is <= 32)
            {
                gpus = new() { FromVram(size.Value) };
                vram = size;
            }
            else if (gpus.Count == 0 && dx is { } level && DxClass.TryGetValue(level, out var score) && gpuText.Length > 0)
                gpus = new() { new GpuMatch($"DirectX {level.ToString(CultureInfo.InvariantCulture)} class graphics card", score, "", "generic") };
        }

        return new RequirementLevel
        {
            Fields = f,
            Raw = raw,
            OsVersion = WindowsVersion(Get("os") ?? (plain ? raw : "")),
            Needs64Bit = Regex.IsMatch(whole, @"64\s*-?\s*bit|\bx64\b", RegexOptions.IgnoreCase),
            Cpus = cpuText.Length > 0 ? CpuMatcher.Match(cpuText) : new(),
            Gpus = gpus,
            RamGb = ram,
            VramGb = vram,
            DirectX = dx,
            StorageGb = SizeGb(Get("storage")),
        };
    }

    static GpuMatch FromVram(double gb)
    {
        int score = VramClass[0].Score;
        foreach (var (size, s) in VramClass) if (gb >= size * 0.95) score = s;
        var label = gb >= 1 ? string.Create(CultureInfo.InvariantCulture, $"{gb:0.###} GB")
            : string.Create(CultureInfo.InvariantCulture, $"{Math.Round(gb * 1024)} MB");
        return new GpuMatch(label + " graphics card class", score, "", "generic");
    }

    static double? SizeGb(string? text)
    {
        var m = SizeRx().Match(text ?? "");
        if (!m.Success) return null;
        double unit = m.Groups[2].Value.ToLowerInvariant() switch
        {
            "tb" => 1024, "gb" or "g" => 1, "mb" or "m" => 1.0 / 1024, _ => 1.0 / 1048576,
        };
        return Math.Round(double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture) * unit, 3);
    }

    static double? WindowsVersion(string text)
    {
        var low = text.ToLowerInvariant();
        var found = new List<double>();
        if (Regex.IsMatch(low, @"\bxp\b")) found.Add(5.1);
        if (low.Contains("vista")) found.Add(6.0);
        if (Regex.IsMatch(low, @"\b(2000|98|95|me)\b") && low.Contains("win")) found.Add(5.0);
        foreach (Match m in Regex.Matches(low, @"(?<![\d.])(11|10|8\.1|8|7)(?![\d.])(?!\s*-?\s*bit)"))
            found.Add(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
        return found.Count > 0 ? found.Min() : null;
    }

    static string Text(string fragment)
    {
        var s = Regex.Replace(fragment, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        s = WebUtility.HtmlDecode(Regex.Replace(s, "<[^>]+>", ""));
        return Regex.Replace(s, @"[ \t\r\f\v]+", " ").Trim(' ', '\n', ':');
    }

    [GeneratedRegex(@"<strong>\s*([^<]{1,40}?)\s*\*?\s*:\s*\*?\s*</strong>(.*?)(?=<strong>|</li>|</ul>|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FieldRx();
    [GeneratedRegex(@"^(?:required|minimum|recommended)?\s*([A-Za-z][A-Za-z ]{1,24}?)\s*[®™]?\s*:\s*(\S.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex LineRx();
    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(tb|gb|mb|kb|g|m)\b", RegexOptions.IgnoreCase)] private static partial Regex SizeRx();
    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(gb|mb)\s*(?:of\s+)?(?:system\s+)?(?:ram|memory)", RegexOptions.IgnoreCase)] private static partial Regex RamRx();
    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(gb|mb)\s*(?:of\s+)?(?:dedicated\s+)?(?:v-?ram|video\s*(?:memory|ram)|vram|graphics\s*memory)", RegexOptions.IgnoreCase)]
    private static partial Regex VramRx();
}
