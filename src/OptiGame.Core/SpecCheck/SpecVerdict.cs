using System.Globalization;
using System.Text.RegularExpressions;
using OptiGame.Core.Recommend;

namespace OptiGame.Core.SpecCheck;

public enum RowStatus { Pass, Close, Fail, Warn, Unknown }
/// <summary>NotListed: the listing does not name it. Unreadable: named, not matched. LocalUnknown: this PC's value is not known.</summary>
public enum UnknownReason { None, NotListed, Unreadable, LocalUnknown }
public enum LevelVerdict { Pass, Close, Fail, Partial, Unknown }

public sealed record SpecRow(string Key, string Label, string Required, string Yours)
{
    public RowStatus Status { get; init; } = RowStatus.Unknown;
    public UnknownReason Why { get; init; }
    public double? Ratio { get; init; }
    public string Note { get; init; } = "";
    public string Evidence { get; init; } = "";
    public string Target { get; init; } = "";
    public string TargetKind { get; init; } = "";
    public string Need { get; init; } = "";
    /// <summary>Memory rows only: the amounts behind <see cref="Ratio"/>, in GB.</summary>
    public double? NeedValue { get; init; }
    public double? HaveValue { get; init; }
}

public sealed record LevelResult(IReadOnlyList<SpecRow> Rows, LevelVerdict Verdict, IReadOnlyList<string> NotChecked)
{
    public IEnumerable<SpecRow> Core => Rows.Where(r => r.Key != "storage");
    public List<string> Unchecked => Core.Where(r => r.Status == RowStatus.Unknown && r.Why != UnknownReason.NotListed).Select(r => r.Label).ToList();
    public List<string> Missing => Core.Where(r => r.Why == UnknownReason.NotListed && SpecVerdict.Decisive(r.Key)).Select(r => r.Label).ToList();
}

public sealed record SpecSummary(string Headline, string Detail, IReadOnlyList<string> Issues, string IssuesTitle = "", string StorageNote = "");

/// <summary>
/// Can this PC run it? Port of Game Spec Check's compare.py. A definite failure always wins; a published
/// requirement that could not be checked turns a pass or a near miss into "partly checked".
/// </summary>
public static class SpecVerdict
{
    // Scores are approximate: within 5% counts as meeting the bar, within 20% is close.
    const double PassRatio = 0.95, CloseRatio = 0.80;
    // Memory: up to about a quarter short usually still starts.
    const double MemCloseRatio = 0.74;

    static readonly (string Pattern, string Label)[] Mentions =
    {
        (@"\bavx\s*-?\s*512\b", "AVX-512 instructions"), (@"\bavx\s*2\b", "AVX2 instructions"),
        (@"\bavx\b(?!\s*-?\s*(2|512))", "AVX instructions"), (@"\bsse\s*4(\.[12])?\b", "SSE4 instructions"),
        (@"\bssd\b|solid[- ]state", "an SSD"), (@"ray[- ]?tracing|\bdxr\b", "ray tracing support"), (@"\btpm\b", "TPM"),
        (@"secure boot", "Secure Boot"), (@"\bvulkan\b", "Vulkan support"), (@"opengl\s*\d", "an OpenGL version"),
        (@"shader model\s*\d", "a shader model"), (@"\bfps\b|frames per second", "a frame rate target"),
        (@"\b(720|1080|1440|2160)p\b|\b4k\b", "a screen resolution target"), (@"\bvr\b|virtual reality|headset", "VR hardware"),
    };

    internal static bool Decisive(string key) => key is "cpu" or "gpu" or "ram";

    internal static string Gb(double? v) => v is not { } x ? "?"
        : x < 1 ? string.Create(CultureInfo.InvariantCulture, $"{Math.Round(x * 1024)} MB")
        : string.Create(CultureInfo.InvariantCulture, $"{x:0.#} GB");

    static RowStatus Status(double ratio, double close) => ratio >= PassRatio ? RowStatus.Pass : ratio >= close ? RowStatus.Close : RowStatus.Fail;

    static SpecRow Unknown(SpecRow row, UnknownReason why, string note) => row with { Status = RowStatus.Unknown, Why = why, Note = note };

    static SpecRow Part(string key, string label, string? text, (string Name, int Score, string Kind)? target, string yours, int? mine)
    {
        var part = key == "cpu" ? "processor" : "graphics card";
        var row = new SpecRow(key, label, text ?? "Not specified", yours.Length > 0 ? yours : "Not detected");
        if (string.IsNullOrEmpty(text)) return Unknown(row, UnknownReason.NotListed, $"The listing does not name a {part}.");
        if (target is not { } t) return Unknown(row, UnknownReason.Unreadable, $"Could not match this requirement to a known {part}, so it was not checked.");
        row = row with { Target = t.Name, TargetKind = t.Kind };
        if (mine is not > 0) return Unknown(row, UnknownReason.LocalUnknown, $"This PC's {part} is not in the speed table, so it was not checked.");
        double ratio = mine.Value / (double)t.Score;
        var (note, evidence) = t.Kind switch
        {
            "generic" => ($"No exact model listed; compared against a typical {t.Name}.", $"No exact model in the listing, so a typical {t.Name} is used."),
            "estimate" => ($"{t.Name} is not in the score table; its score is estimated.", $"{t.Name} is not in the speed table; its score is estimated from its generation and tier."),
            "variant" => ("", $"Matched {t.Name}, scored as a variant of the listed model."),
            _ => ("", $"Matched {t.Name} in the speed table."),
        };
        return row with { Status = Status(ratio, CloseRatio), Ratio = Math.Round(ratio, 2), Note = note, Evidence = evidence };
    }

    static SpecRow Memory(string key, string label, double? need, double? have, string? text, string yours, string? haveNote = null)
    {
        var row = new SpecRow(key, label, text ?? (need is null ? "Not specified" : Gb(need)), yours);
        if (need is not > 0)
            return text is not null ? Unknown(row, UnknownReason.Unreadable, "Could not read an amount from this requirement.")
                : Unknown(row, UnknownReason.NotListed, $"The listing does not say how much {label.ToLowerInvariant()} it needs.");
        row = row with { Need = Gb(need) };
        if (have is not > 0) return Unknown(row, UnknownReason.LocalUnknown, haveNote ?? $"This PC's {label.ToLowerInvariant()} is not known.");
        double ratio = have.Value / need.Value;
        return row with { Status = Status(ratio, MemCloseRatio), Ratio = Math.Round(ratio, 2), NeedValue = need, HaveValue = have, Evidence = $"{Gb(need)} asked for, {Gb(have)} here." };
    }

    /// <summary>Rows and a verdict for one level. An installed game gets no free-space row.</summary>
    public static LevelResult Compare(LocalSpecs pc, RequirementLevel req, bool installed = false)
    {
        var cpu = CpuMatcher.PickRequirement(req.Cpus, pc.Cpu?.Vendor);
        var gpu = GpuMatcher.PickRequirement(req.Gpus, pc.Gpu?.Vendor);
        var rows = new List<SpecRow>
        {
            Part("cpu", "Processor", req.Field("cpu"), cpu is null ? null : (cpu.Name, cpu.Score, cpu.Kind), pc.CpuName, pc.Cpu?.Score),
            Part("gpu", "Graphics", req.Field("gpu"), gpu is null ? null : (gpu.Name, gpu.Score, gpu.Kind), pc.GpuName, pc.Gpu?.Score),
            Memory("ram", "Memory", req.RamGb, pc.RamGb, req.Field("ram"), pc.RamGb is null ? "Unknown" : Gb(pc.RamGb) + " RAM"),
        };

        if (req.VramGb is > 0)
        {
            // Integrated graphics borrow system memory; Windows lets them use up to about half of it.
            double? have = pc.Integrated ? pc.RamGb / 2 : pc.VramGb;
            var row = Memory("vram", "Video memory", req.VramGb, have, req.Field("vram") ?? Gb(req.VramGb) + " video memory",
                have is null ? "Unknown" : pc.Integrated ? $"Up to {Gb(have)} shared" : Gb(have) + " VRAM",
                pc.Integrated ? "Integrated graphics use system memory, and how much is not known." : "The amount of video memory on this graphics card is not known.");
            if (pc.Integrated && row.Status != RowStatus.Unknown)
                row = row with { Note = $"Integrated graphics share system memory; counted as up to {Gb(have)}." };
            rows.Add(row);
        }

        var os = req.Field("os") ?? "";
        var osRow = new SpecRow("os", "Operating system", os.Length > 0 ? os : "Not specified", pc.OsName);
        if (req.OsVersion is null && os.Length == 0) osRow = Unknown(osRow, UnknownReason.NotListed, "");
        else if (pc.OsVersion is null) osRow = Unknown(osRow, UnknownReason.LocalUnknown, "The Windows version of this PC is not known.");
        else if (req.OsVersion is null && !os.Contains("win", StringComparison.OrdinalIgnoreCase))
            osRow = Unknown(osRow, UnknownReason.Unreadable, "Could not read a Windows version from this requirement.");
        else
        {
            bool newEnough = req.OsVersion is null || pc.OsVersion >= req.OsVersion;
            bool bits = !req.Needs64Bit || pc.Is64Bit;
            osRow = osRow with
            {
                Status = newEnough && bits ? RowStatus.Pass : RowStatus.Fail,
                Note = !newEnough ? string.Create(CultureInfo.InvariantCulture, $"Needs Windows {req.OsVersion:0.#} or newer.") : !bits ? "Needs 64-bit Windows." : "",
            };
        }
        rows.Add(osRow);

        if (req.DirectX is { } dx)
        {
            var text = "DirectX " + dx.ToString(CultureInfo.InvariantCulture);
            var row = new SpecRow("directx", "DirectX", req.Field("directx") ?? text, "Unknown") { Need = text };
            if (pc.DirectX is not { } have) row = Unknown(row, UnknownReason.LocalUnknown, "Could not tell which DirectX version this graphics card supports.");
            else row = row with
            {
                Yours = "DirectX " + have.ToString(CultureInfo.InvariantCulture),
                Status = have >= dx ? RowStatus.Pass : RowStatus.Fail,
                Note = pc.DirectXTested ? "" : "Estimated from the card model.",
                Evidence = pc.DirectXTested ? "Direct3D on this PC reports this." : "Estimated from the graphics card model, not tested on this PC.",
            };
            rows.Add(row);
        }

        // Storage: a shortfall is fixable, so it warns instead of failing.
        if (!installed && !pc.Saved && (req.StorageGb is > 0 || req.Field("storage") is not null))
        {
            var yours = pc.BestDrive is { } b ? $"{Gb(b.FreeGb)} free on {b.Id}" : "Unknown";
            var row = new SpecRow("storage", "Storage", req.Field("storage") ?? "Not specified", yours);
            if (req.StorageGb is { } need && need > 0 && pc.BestDrive is { } drive)
                row = row with
                {
                    Ratio = Math.Round(drive.FreeGb / need, 2),
                    Status = drive.FreeGb >= need ? RowStatus.Pass : RowStatus.Warn,
                    Note = drive.FreeGb >= need ? "" : $"Free up {Gb(need - drive.FreeGb)} to install.",
                };
            rows.Add(row);
        }

        var core = rows.Where(r => r.Key != "storage").ToList();
        var known = core.Where(r => r.Status != RowStatus.Unknown).ToList();
        var verdict =
            known.Any(r => r.Status == RowStatus.Fail) ? LevelVerdict.Fail
            : !known.Any(r => Decisive(r.Key)) ? LevelVerdict.Unknown
            : core.Any(r => r.Status == RowStatus.Unknown && r.Why != UnknownReason.NotListed) ? LevelVerdict.Partial
            : known.Any(r => r.Status == RowStatus.Close) ? LevelVerdict.Close
            : LevelVerdict.Pass;

        var whole = string.Join(" ", req.Fields.Values.Prepend(req.Raw));
        var mentioned = Mentions.Where(m => Regex.IsMatch(whole, m.Pattern, RegexOptions.IgnoreCase)).Select(m => m.Label).Distinct().ToList();
        return new LevelResult(rows, verdict, mentioned);
    }

    // ------------------------------------------------------------------ in words

    /// <summary>The sentences here are written about this PC; for a saved one they are turned around.</summary>
    internal static string Say(bool saved, string text) => !saved ? text
        : text.Replace("This PC", "That PC").Replace("this PC", "that PC").Replace("Your ", "Its ");

    static string Explain(SpecRow r)
    {
        if (r.Status == RowStatus.Unknown) return $"{r.Label}: {(r.Note.Length > 0 ? r.Note : "not checked.")}";
        if (r.Key is "cpu" or "gpu")
        {
            var part = r.Key == "cpu" ? "processor" : "graphics card";
            var target = (r.TargetKind == "generic" ? "a " : "the ") + r.Target;
            var pct = Math.Round((r.Ratio ?? 0) * 100).ToString(CultureInfo.InvariantCulture);
            return r.Status == RowStatus.Close
                ? $"Your {part} is a little slower than {target} it asks for (about {pct}% as fast)."
                : $"Your {part} is too slow: about {pct}% as fast as {target} it asks for.";
        }
        return r.Key switch
        {
            "ram" => $"It asks for {r.Need} of memory and this PC has {r.Yours.Replace(" RAM", "")}.",
            "vram" => $"It asks for {r.Need} of video memory and this graphics card has {r.Yours.Replace(" VRAM", "")}.",
            "directx" => $"It needs {r.Need}, and this graphics card supports {r.Yours}.",
            _ => r.Note.Length > 0 ? r.Note : "It needs a newer version of Windows.",
        };
    }

    static List<string> Issues(LevelResult level, bool includeUnknown = false)
    {
        var rows = level.Rows.Where(r => r.Status is RowStatus.Fail or RowStatus.Close).OrderBy(r => r.Status != RowStatus.Fail).ToList();
        if (includeUnknown)
            rows.AddRange(level.Core.Where(r => r.Status == RowStatus.Unknown && r.Why != UnknownReason.NotListed));
        return rows.Select(Explain).ToList();
    }

    static string Join(IEnumerable<string> labels)
    {
        var l = labels.Select(x => x.ToLowerInvariant()).ToList();
        return l.Count <= 1 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1];
    }

    /// <summary>The answer in words, limited to what was actually checked.</summary>
    public static SpecSummary Summarize(LevelResult? min, LevelResult? rec)
    {
        var basis = min ?? rec;
        if (basis is null)
            return new("No PC specs published", "This source has not published Windows requirements for this game.", Array.Empty<string>());
        var which = min is not null ? "minimum" : "recommended";
        var missing = basis.Missing;
        var missingNote = missing.Count > 0 ? $" The listing does not name a {Join(missing)}, so that was not checked." : "";
        SpecSummary result;
        switch (basis.Verdict)
        {
            case LevelVerdict.Fail:
                result = new($"Below the {which} specs", $"This PC falls short of the {which} specs." +
                    (min is not null ? "" : " Only recommended specs are published, so it may still run at lower settings, but that cannot be checked."),
                    Issues(basis), "Where it falls short");
                break;
            case LevelVerdict.Partial:
                var state = basis.Rows.Any(r => r.Status == RowStatus.Close) ? $"are at or near the {which} specs" : $"meet the {which} specs";
                result = new("Only partly checked", $"The parts that could be checked {state}, but the {Join(basis.Unchecked)} requirement could not be checked.",
                    Issues(basis, true), "What could not be checked");
                break;
            case LevelVerdict.Unknown:
                result = new("Can't tell from the listing", "The published specs could not be matched to this PC's processor, graphics card or memory.",
                    Issues(basis, true), "What could not be checked");
                break;
            case LevelVerdict.Close:
                result = new($"Close to the {which} specs", $"This PC is at the edge of the {which} specs. Expect to lower settings, and it may not run smoothly." + missingNote,
                    Issues(basis), "Where it falls short");
                break;
            default:
                if (min is not null && rec?.Verdict == LevelVerdict.Pass)
                    result = new("Meets the recommended specs", "Every part that was checked meets the recommended specs." + missingNote, Array.Empty<string>());
                else if (min is null)
                    result = new("Meets the recommended specs", "Only recommended specs are published, and every part that was checked meets them." + missingNote, Array.Empty<string>());
                else if (rec is null)
                {
                    var margins = basis.Rows.Where(r => r.Key is "cpu" or "gpu" && r.Ratio is not null).Select(r => r.Ratio!.Value).ToList();
                    result = margins.Count == 2 && margins.Min() >= 1.5
                        ? new("Well above the minimum specs", "Only minimum specs are published, and this PC's processor and graphics card are at least 1.5 times as fast as the ones listed.", Array.Empty<string>())
                        : new("Meets the minimum specs", "This PC meets the minimum specs, the only ones published for this game." + missingNote, Array.Empty<string>());
                }
                else if (rec.Verdict is LevelVerdict.Close or LevelVerdict.Fail)
                    result = new("Meets the minimum specs", "It meets the minimum specs. You may need lower settings than the recommended specs aim for." + missingNote,
                        Issues(rec), "What it would take to reach recommended");
                else if (rec.Verdict == LevelVerdict.Partial)
                    result = new("Meets the minimum specs", $"It meets the minimum specs. The recommended specs could only be partly checked ({Join(rec.Unchecked)})." + missingNote,
                        Issues(rec, true), "Recommended specs");
                else
                    result = new("Meets the minimum specs", "It meets the minimum specs. The recommended specs are too vague to check automatically." + missingNote, Array.Empty<string>());
                break;
        }
        var storage = basis.Rows.FirstOrDefault(r => r.Key == "storage" && r.Status == RowStatus.Warn);
        return storage is null ? result : result with { StorageNote = "You will need to clear some space first. " + storage.Note };
    }
}
