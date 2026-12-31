using System.Text.RegularExpressions;
using OptiGame.Core.Hardware;
using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

/// <summary>DirectX version a card's architecture is known to support. An estimate from the name; unclear cards get null.</summary>
public static class DirectXEstimate
{
    static readonly (string Pattern, int Version)[] Rules =
    {
        (@"\brtx\b|\bgtx 16\d\d|\bgtx 10\d\d|\bgt 10\d\d|\bgtx 9\d\d|\bgtx (titan )?x\b", 12),
        (@"\bgtx 7[5-9]\d|\bgtx 6[5-9]\d|\bgtx titan\b|\bmx ?\d", 12),
        (@"\bgt[sx]? [2-3]\d\d\b|\b[89]\d00 ?g", 10),
        (@"radeon.*\brx\b|radeon.*\br[579] \d{3}|radeon.*\bvega\b|radeon.*\bhd [78]\d\d\d\b|radeon \d{3}m\b|^(amd )?radeon (integrated )?graphics$", 12),
        (@"radeon.*\bhd [56]\d\d\d\b", 11),
        (@"radeon.*\bhd [34]\d\d\d\b", 10),
        (@"\barc\b|\biris\b|\buhd\b|\bhd (graphics )?(5[0-9]{2}|6[0-9]{2}|p?530|p?630)\b|\bhd (graphics )?(4[2-6]00|5[0-3]00|6000)\b", 12),
        (@"\bhd (graphics )?(2500|4000)\b", 11),
        (@"\bhd (graphics )?(2000|3000)\b", 10),
    };

    public static int? FromModel(string? name)
    {
        var low = Regex.Replace((name ?? "").ToLowerInvariant(), @"\((r|tm)\)", "");
        low = Regex.Replace(low, @"\s+", " ").Trim();
        foreach (var (pattern, version) in Rules)
            if (Regex.IsMatch(low, pattern)) return version;
        return null;
    }
}

/// <summary>This PC, as the verdict needs it.</summary>
public sealed class LocalSpecs
{
    public string CpuName { get; private init; } = "";
    public CpuMatch? Cpu { get; private init; }
    public string GpuName { get; private init; } = "";
    public GpuMatch? Gpu { get; private init; }
    public double? RamGb { get; private init; }
    public double? VramGb { get; private init; }
    public bool Integrated { get; private init; }
    public int? DirectX { get; private init; }
    /// <summary>True when Direct3D on this PC reported <see cref="DirectX"/>; otherwise it is a guess from the name.</summary>
    public bool DirectXTested { get; private init; }
    public double? OsVersion { get; private init; }
    public bool Is64Bit { get; private init; }
    /// <summary>Free space on the fixed drive with the most room.</summary>
    public (string Id, double FreeGb)? BestDrive { get; private init; }

    /// <summary>True for a saved PC: not the one this is running on, so the words and the storage check differ.</summary>
    public bool Saved { get; private set; }

    /// <summary>Changes when a part changes, so an answer kept from before is not shown again.</summary>
    public string Key => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{CpuName}|{GpuName}|{RamGb:0.#}|{VramGb:0.#}|{OsVersion:0.#}");

    public string OsName => OsVersion is { } v
        ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Windows {v:0.#}{(Is64Bit ? " 64-bit" : "")}")
        : "Unknown";

    public static LocalSpecs Describe(string cpu, string gpu, double? ramGb, double? vramGb, double? osVersion, bool is64Bit,
        (string Id, double FreeGb)? bestDrive = null, int? testedDirectX = null)
    {
        var hit = GpuMatcher.Identify(gpu);
        return new LocalSpecs
        {
            CpuName = cpu,
            Cpu = CpuMatcher.Identify(cpu),
            GpuName = gpu,
            Gpu = hit,
            RamGb = ramGb > 0 ? ramGb : null,
            VramGb = vramGb > 0 ? vramGb : null,
            Integrated = Regex.IsMatch(gpu.Trim(), @"\b(uhd|iris|hd graphics|intel\(r\) graphics|intel graphics)\b|^(amd )?radeon(\(tm\))? (integrated )?graphics$|radeon(\(tm\))? vega \d+ graphics|radeon \d{3}m\b|radeon.*\b\d{3}m graphics", RegexOptions.IgnoreCase),
            DirectX = testedDirectX ?? DirectXEstimate.FromModel(hit?.Name ?? gpu) ?? DirectXEstimate.FromModel(gpu),
            DirectXTested = testedDirectX is not null,
            OsVersion = osVersion,
            Is64Bit = is64Bit,
            BestDrive = bestDrive,
        };
    }

    /// <summary>This PC with a saved PC's parts in place of its own. Blank parts stay as they are.</summary>
    public LocalSpecs With(PcBuild build)
    {
        bool swapped = build.Gpu.Length > 0;
        // A card's memory comes with the card: the one here says nothing about the one swapped in.
        var vram = build.VramGb ?? (swapped ? MemoryInName(build.Gpu) : VramGb);
        // No drive: free space here says nothing about another PC, and an upgrade does not change it.
        var pc = Describe(build.Cpu.Length > 0 ? build.Cpu : CpuName, swapped ? build.Gpu : GpuName, build.RamGb ?? RamGb, vram,
            OsVersion, Is64Bit, testedDirectX: !swapped && DirectXTested ? DirectX : null);
        pc.Saved = true;
        return pc;
    }

    static double? MemoryInName(string gpu) =>
        Regex.Match(gpu, @"\b(\d{1,2})\s*GB\b", RegexOptions.IgnoreCase) is { Success: true } m
            ? double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)
            : null;

    public static LocalSpecs From(HardwareInfo hw)
    {
        var os = Environment.OSVersion.Version;
        double? version = os.Major >= 10 ? (os.Build >= 22000 ? 11 : 10) : null;
        (string, double)? best = null;
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (d.DriveType != DriveType.Fixed || !d.IsReady) continue;
                double free = d.AvailableFreeSpace / (double)(1L << 30);
                if (best is null || free > best.Value.Item2) best = (d.Name.TrimEnd('\\'), Math.Round(free, 1));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        // Windows reports installed memory a little short of the sticks (15.7 for 16).
        return Describe(hw.Cpu, hw.Gpu, Math.Ceiling(hw.RamGb - 0.05), hw.GpuVramGb, version, Environment.Is64BitOperatingSystem, best,
            DirectXProbe.Pick(DirectXProbe.Adapters(), hw.Gpu));
    }
}
