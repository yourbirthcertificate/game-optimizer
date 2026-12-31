using System.Globalization;

namespace OptiGame.Core.SpecCheck;

/// <summary>Another PC, or this one with planned parts. A blank part means "the same as this PC".</summary>
public sealed record PcBuild(string Id, string Name, string Cpu, string Gpu, double? RamGb, double? VramGb);

/// <summary>Saved PCs, in pcs.json in the data folder. ("Profiles" already means quality profiles here.)</summary>
public sealed class PcBuildList
{
    public const int Max = 50;
    readonly List<PcBuild> _items;

    PcBuildList(List<PcBuild> items) => _items = items;

    public IReadOnlyList<PcBuild> Items => _items;
    public string Problem { get; private set; } = "";

    public static PcBuildList Load()
    {
        var (items, problem) = SetAsideFile.Load<PcBuild>("pcs");
        return new(items.Where(b => !string.IsNullOrEmpty(b.Id) && b.Name is not null && b.Cpu is not null && b.Gpu is not null).Take(Max).ToList())
        { Problem = problem };
    }

    /// <summary>Adds a PC, or replaces the one with the same id. Null, with <see cref="Problem"/>, when it cannot be saved.</summary>
    public PcBuild? Save(PcBuild build)
    {
        Problem = "";
        double? ram = build.RamGb > 0 ? build.RamGb : null, vram = build.VramGb > 0 ? build.VramGb : null;
        if (ram is < 0.25 or > 2048) return Refuse("Memory is out of range.");
        if (vram is < 0.0625 or > 256) return Refuse("Video memory is out of range.");
        var clean = build with { Cpu = SetAsideFile.Clean(build.Cpu, 120), Gpu = SetAsideFile.Clean(build.Gpu, 120), RamGb = ram, VramGb = vram };
        if (clean.Cpu.Length == 0 && clean.Gpu.Length == 0 && ram is null && vram is null)
            return Refuse("Set at least one part. Blank parts use this PC's.");

        var at = _items.FindIndex(b => b.Id == build.Id);
        if (at < 0 && _items.Count >= Max) return Refuse("You can save up to " + Max.ToString(CultureInfo.InvariantCulture) + " PCs.");
        var name = SetAsideFile.Clean(build.Name, 60);
        clean = clean with { Id = at < 0 ? SetAsideFile.NewId() : build.Id, Name = name.Length > 0 ? name : "Saved PC" };
        if (at < 0) _items.Add(clean);
        else _items[at] = clean;
        SetAsideFile.Save("pcs", _items);
        return clean;
    }

    PcBuild? Refuse(string why)
    {
        Problem = why;
        return null;
    }

    /// <summary>
    /// A typed amount of memory: "32", "32 GB" or "1,5". Comma and point both mean decimals, so the answer
    /// does not depend on the regional format. Blank is allowed and gives no amount.
    /// </summary>
    public static bool TryGb(string? text, out double? gb)
    {
        gb = null;
        var s = (text ?? "").Trim();
        if (s.EndsWith("GB", StringComparison.OrdinalIgnoreCase)) s = s[..^2].TrimEnd();
        if (s.Length == 0) return true;
        if (!double.TryParse(s.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return false;
        gb = value;
        return true;
    }

    public bool Remove(string id)
    {
        if (_items.RemoveAll(b => b.Id == id) == 0) return false;
        SetAsideFile.Save("pcs", _items);
        return true;
    }
}
