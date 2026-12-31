using OptiGame.Core;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

/// <summary>One gauge as the view draws it. A missing mark is NaN.</summary>
public sealed record GaugeView(string Label, string Yours, string Short, double Value, double MinMark, double RecMark, GaugeState State, string Tip)
{
    public string Glyph => State switch { GaugeState.Good => "\uE73E", GaugeState.Short => "\uE7BA", _ => "\uE711" };
}

public sealed record LevelText(string Title, IReadOnlyList<string> Lines);

/// <summary>"Can I run it" for one game, ready to draw: the badge and the gauges under it.</summary>
public sealed class VerdictModel : Observable
{
    bool _shown, _hasReport;
    AnswerTone _tone = AnswerTone.Unsure;
    string _headline = "", _line = "", _storage = "", _source = "";
    IReadOnlyList<GaugeView> _gauges = Array.Empty<GaugeView>();
    IReadOnlyList<string> _others = Array.Empty<string>();
    IReadOnlyList<LevelText> _levels = Array.Empty<LevelText>();

    string _note = "";
    IReadOnlyList<string> _differences = Array.Empty<string>();

    /// <summary>Why the requirements come from somewhere unexpected.</summary>
    public string Note { get => _note; private set { if (Set(ref _note, value)) Raise(nameof(HasNote)); } }
    public bool HasNote => Note.Length > 0;
    /// <summary>Where PCGamingWiki differs from Steam. It arrives after the answer.</summary>
    public IReadOnlyList<string> Differences { get => _differences; set { if (Set(ref _differences, value)) Raise(nameof(HasDifferences)); } }
    public bool HasDifferences => Differences.Count > 0;

    string _checkedFor = "";
    /// <summary>Empty for this PC; otherwise which saved PC the answer is for. It goes on screen and on the saved picture.</summary>
    public string CheckedFor { get => _checkedFor; set { if (Set(ref _checkedFor, value)) Raise(nameof(HasCheckedFor)); } }
    public bool HasCheckedFor => CheckedFor.Length > 0;

    public bool IsShown { get => _shown; private set => Set(ref _shown, value); }
    public bool HasReport { get => _hasReport; private set => Set(ref _hasReport, value); }
    public AnswerTone Tone { get => _tone; private set { if (Set(ref _tone, value)) Raise(nameof(Glyph)); } }
    public string Glyph => Tone switch
    {
        AnswerTone.Great => "\uE73E",
        AnswerTone.Minimum or AnswerTone.Close => "\uE7BA",
        AnswerTone.No => "\uE711",
        _ => "\uE9CE",
    };
    public string Headline { get => _headline; private set => Set(ref _headline, value); }
    public string Line { get => _line; private set => Set(ref _line, value); }
    public string StorageNote { get => _storage; private set { if (Set(ref _storage, value)) Raise(nameof(HasStorageNote)); } }
    public bool HasStorageNote => StorageNote.Length > 0;
    public string Source { get => _source; private set => Set(ref _source, value); }
    public IReadOnlyList<GaugeView> Gauges { get => _gauges; private set { if (Set(ref _gauges, value)) Raise(nameof(HasGauges)); } }
    public bool HasGauges => Gauges.Count > 0;
    public IReadOnlyList<string> Others { get => _others; private set => Set(ref _others, value); }
    public IReadOnlyList<LevelText> Levels { get => _levels; private set => Set(ref _levels, value); }

    /// <summary>Adds where PCGamingWiki differs. The answer is already on screen, so a failure here is silent.</summary>
    public async Task CompareSourcesAsync(CheckResult result, LocalSpecs pc, bool installed, Func<bool> stillWanted)
    {
        try
        {
            var differences = await Task.Run(() => GameCheck.DifferencesAsync(result, pc, installed));
            if (stillWanted()) Differences = differences;
        }
        catch (Exception) { }
    }

    public void Clear()
    {
        IsShown = HasReport = false;
        Gauges = Array.Empty<GaugeView>();
        Others = Array.Empty<string>();
        Levels = Array.Empty<LevelText>();
        Headline = Line = StorageNote = Source = Note = CheckedFor = "";
        Differences = Array.Empty<string>();
        Tone = AnswerTone.Unsure;
    }

    public void Busy()
    {
        Clear();
        Headline = "Checking…";
        IsShown = true;
    }

    public void Fail(string problem)
    {
        Clear();
        Headline = "Can't fully tell";
        Line = problem;
        IsShown = true;
    }

    public void Show(CheckResult result)
    {
        if (result.Report is not { } report) { Fail(result.Problem); return; }
        Note = result.Note;
        Differences = Array.Empty<string>();
        var answer = Answer.From(report);
        Tone = answer.Tone;
        Headline = answer.Headline;
        Line = answer.Line;
        Gauges = OptiGame.Core.SpecCheck.Gauges.From(report).Select(g => new GaugeView(g.Label, g.Yours, g.Short, g.Bar,
            g.MinMark ?? double.NaN, g.RecMark ?? double.NaN, g.State,
            $"Minimum: {g.MinimumText ?? "not listed"}\nRecommended: {g.RecommendedText ?? "not listed"}")).ToList();
        Others = OptiGame.Core.SpecCheck.Gauges.Others(report);
        StorageNote = report.Summary.StorageNote;
        Levels = new[] { ("Minimum", report.Minimum), ("Recommended", report.Recommended) }
            .Where(l => l.Item2 is not null)
            .Select(l =>
            {
                var lines = l.Item2!.Rows.Where(r => r.Why != UnknownReason.NotListed).Select(r => $"{r.Label}: {r.Required}").ToList();
                if (l.Item2.NotChecked.Count > 0) lines.Add("Also mentions, not checked: " + string.Join(", ", l.Item2.NotChecked));
                return new LevelText(l.Item1, lines);
            }).ToList();
        Source = $"Requirements from {result.SourceName}. Part speeds are estimates, so this says whether the listed parts are met, not how the game will play.";
        HasReport = true;
        IsShown = true;
    }
}
