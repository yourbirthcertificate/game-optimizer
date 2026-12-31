namespace OptiGame.Core.SpecCheck;

public enum AnswerTone { Great, Minimum, Close, No, Unsure }

/// <summary>The big answer: a few words, and one line saying what holds this PC back.</summary>
public sealed record Answer(AnswerTone Tone, string Headline, string Line)
{
    static Answer Unsure(string line) => new(AnswerTone.Unsure, "Can't fully tell", line);

    public static Answer From(SpecReport report)
    {
        var answer = About(report);
        return answer with { Line = SpecVerdict.Say(report.Saved, answer.Line) };
    }

    static Answer About(SpecReport report)
    {
        var (min, rec) = (report.Minimum, report.Recommended);
        var basis = min ?? rec;
        if (basis is null) return Unsure("Windows requirements are not published for this game.");

        switch (basis.Verdict)
        {
            case LevelVerdict.Fail when min is null:
                return Unsure("Only recommended specs are published, and this PC is below them.");
            case LevelVerdict.Fail:
                var (failed, failedMany) = Parts(min, RowStatus.Fail);
                return new(AnswerTone.No, "No", $"Your {failed} {(failedMany ? "are" : "is")} below the minimum.");
            case LevelVerdict.Partial:
            case LevelVerdict.Unknown:
                return Unsure(report.Summary.Detail);
            case LevelVerdict.Close:
                var (edge, edgeMany) = Parts(basis, RowStatus.Close);
                return new(AnswerTone.Close, "Only just", $"Your {edge} {(edgeMany ? "are" : "is")} at the edge of what it asks for." + Missing(basis));
        }

        if (min is null)
            return new(AnswerTone.Great, "Runs great", "Only recommended specs are published, and this PC meets them." + Missing(basis));
        if (rec is null && FarAbove(min))
            return Runs("No recommended specs are published." + Missing(basis));
        if (rec is null)
            return new(AnswerTone.Minimum, "Yes, at minimum", "Only minimum specs are published, and this PC meets them." + Missing(basis));
        if (rec.Verdict == LevelVerdict.Pass)
            return new(AnswerTone.Great, "Runs great", "Every part that was checked meets the recommended specs." + Missing(basis));

        var (held, many) = Parts(rec, RowStatus.Fail, RowStatus.Close);
        if (held.Length == 0 && FarAbove(min))
            return Runs("The recommended specs could not be checked." + Missing(basis));
        return new(AnswerTone.Minimum, "Yes, at minimum", held.Length > 0
            ? $"Your {held} {(many ? "hold" : "holds")} it back from recommended."
            : report.Summary.Detail);
    }

    static Answer Runs(string why) => new(AnswerTone.Great, "Yes, it runs", "Well above the minimum. " + why);

    /// <summary>Graphics at least half again as fast as the minimum, and the processor too when one is listed.</summary>
    static bool FarAbove(LevelResult min) =>
        min.Core.Any(r => r.Key == "gpu" && r.Ratio >= 1.5) && !min.Core.Any(r => r.Key == "cpu" && r.Ratio < 1.5);

    static string Missing(LevelResult level) => level.Missing.Count == 0 ? ""
        : $" The listing does not name a {Join(level.Missing.Select(l => l.ToLowerInvariant()).ToList())}.";

    static (string Names, bool Many) Parts(LevelResult level, params RowStatus[] states)
    {
        var names = level.Core.Where(r => states.Contains(r.Status)).Select(r => r.Key switch
        {
            "cpu" => "processor",
            "gpu" => "graphics card",
            "ram" => "memory",
            "vram" => "video memory",
            "os" => "Windows version",
            _ => "DirectX support",
        }).ToList();
        return (Join(names), names.Count > 1);
    }

    static string Join(List<string> l) => l.Count <= 1 ? string.Concat(l) : string.Join(", ", l.Take(l.Count - 1)) + " and " + l[^1];
}
