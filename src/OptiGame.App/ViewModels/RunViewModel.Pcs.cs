using System.Globalization;
using System.IO;
using OptiGame.Core;
using OptiGame.Core.Recommend;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

/// <summary>What the answers are checked against. No build means this PC.</summary>
public sealed record PcChoice(PcBuild? Build, string Name);

/// <summary>A saved PC in the list on the Upgrades tab.</summary>
public sealed class PcRow : Observable
{
    bool _compare;

    public PcRow(PcBuild build) => Build = build;

    public PcBuild Build { get; }
    public string Name => Build.Name;
    public string Parts => PartsOf(Build);
    public bool Compare { get => _compare; set => Set(ref _compare, value); }

    public static string PartsOf(PcBuild b) => string.Join(" · ", new[]
    {
        b.Cpu, b.Gpu,
        b.RamGb is { } r ? string.Create(CultureInfo.InvariantCulture, $"{r:0.#} GB memory") : "",
        b.VramGb is { } v ? string.Create(CultureInfo.InvariantCulture, $"{v:0.#} GB video memory") : "",
    }.Where(s => s.Length > 0));
}

/// <summary>One PC's answer for one game in a comparison.</summary>
public sealed record PlanLine(string Pc, AnswerTone Tone, string Headline, string Change);
public sealed record PlanGame(string Name, string From, IReadOnlyList<PlanLine> Lines);
public sealed record PlanTotal(string Pc, string Text);

public sealed partial class RunViewModel
{
    /// <summary>A comparison has room for this many saved PCs next to this one.</summary>
    const int MaxCompared = 5;

    PcBuildList? _pcs;
    static readonly PcChoice ThisPc = new(null, "This PC");
    PcChoice _choice = ThisPc;
    IReadOnlyList<PcChoice> _choices = new[] { ThisPc };
    IReadOnlyList<PcRow> _pcRows = Array.Empty<PcRow>();
    Func<Task>? _again;   // redoes the result on screen when the PC changes

    public IReadOnlyList<PcChoice> Choices { get => _choices; private set => Set(ref _choices, value); }
    public IReadOnlyList<PcRow> PcRows { get => _pcRows; private set { if (Set(ref _pcRows, value)) Raise(nameof(HasPcs)); } }
    public bool HasPcs => PcRows.Count > 0;
    public bool ShowPicker => HasPcs && Tab != 3;
    public bool IsSimulated => Choice.Build is not null && Tab != 3;

    public PcChoice Choice
    {
        get => _choice;
        set
        {
            if (value is null || !Set(ref _choice, value)) return;
            Raise(nameof(PcText));
            Raise(nameof(IsSimulated));
            Recheck();
        }
    }

    void Recheck()
    {
        // Saved games were answered for the PC that was picked before.
        _wantedCheck++;
        Wanted = Array.Empty<WantedRow>();
        ShowRows();
        if (Tab == 1) _ = CheckWantedAsync();
        if (Verdict.IsShown && _again is { } redo) _ = redo();
    }

    static string CheckedFor(PcChoice choice) => choice.Build is null ? ""
        : $"For the saved PC \"{choice.Name}\", not this one: {PcRow.PartsOf(choice.Build)}.";

    async Task<LocalSpecs> PcAsync(PcBuild? build)
    {
        var hw = _vm.Session?.Hw ?? _vm.Live.Profile;
        var pc = await Task.Run(() => LocalSpecs.From(hw));
        return build is null ? pc : pc.With(build);
    }

    void LoadPcs()
    {
        try
        {
            _pcs = PcBuildList.Load();
            PcStatus = _pcs.Problem;
            ShowPcs();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            PcStatus = "The saved PCs could not be opened: " + e.Message;
        }
    }

    void ShowPcs()
    {
        var picked = PcRows.Where(r => r.Compare).Select(r => r.Build.Id).ToHashSet();
        var builds = _pcs?.Items ?? Array.Empty<PcBuild>();
        PcRows = builds.Select(b => new PcRow(b) { Compare = picked.Contains(b.Id) }).ToList();
        Choices = new[] { ThisPc }.Concat(builds.Select(b => new PcChoice(b, b.Name))).ToList();
        Raise(nameof(ShowPicker));
        ClearPlan();   // the figures on screen were for the PCs as they were

        // Keep the same PC picked; if it changed or went away, the answers on screen follow.
        var was = _choice;
        var now = Choices.FirstOrDefault(c => c.Build?.Id == was.Build?.Id) ?? ThisPc;
        _choice = now;
        Raise(nameof(Choice));
        Raise(nameof(PcText));
        Raise(nameof(IsSimulated));
        if (was.Build != now.Build) Recheck();
    }

    // ------------------------------------------------------------------ the form

    string _editId = "", _formName = "", _formCpu = "", _formGpu = "", _formRam = "", _formVram = "", _pcStatus = "";
    bool _editing;

    public string PcStatus { get => _pcStatus; private set { if (Set(ref _pcStatus, value)) Raise(nameof(HasPcStatus)); } }
    public bool HasPcStatus => PcStatus.Length > 0;
    public bool IsEditing { get => _editing; private set => Set(ref _editing, value); }
    public string FormName { get => _formName; set => Set(ref _formName, value); }
    public string FormCpu { get => _formCpu; set { if (Set(ref _formCpu, value)) Raise(nameof(CpuRead)); } }
    public string FormGpu { get => _formGpu; set { if (Set(ref _formGpu, value)) Raise(nameof(GpuRead)); } }
    public string FormRam { get => _formRam; set => Set(ref _formRam, value); }
    public string FormVram { get => _formVram; set => Set(ref _formVram, value); }

    public string CpuRead => FormCpu.Trim().Length == 0 ? "This PC's."
        : CpuMatcher.Identify(FormCpu) is { } cpu ? $"Read as {cpu.Name}."
        : "Not in the speed table, so the processor will not be compared.";

    public string GpuRead => FormGpu.Trim().Length == 0 ? "This PC's."
        : GpuMatcher.Identify(FormGpu) is { } gpu ? $"Read as {gpu.Name}."
        : "Not in the speed table, so the graphics card will not be compared.";

    public void NewPc() => Edit(new PcBuild("", "", "", "", null, null));

    public void Edit(PcBuild b)
    {
        _editId = b.Id;
        FormName = b.Name;
        FormCpu = b.Cpu;
        FormGpu = b.Gpu;
        FormRam = b.RamGb?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        FormVram = b.VramGb?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        PcStatus = "";
        IsEditing = true;
    }

    public void CancelEdit()
    {
        IsEditing = false;
        PcStatus = "";
    }

    public void SavePc()
    {
        if (_pcs is null) return;
        if (!PcBuildList.TryGb(FormRam, out var ram)) { PcStatus = "Memory should be a number of GB, such as 32."; return; }
        if (!PcBuildList.TryGb(FormVram, out var vram)) { PcStatus = "Video memory should be a number of GB, such as 12."; return; }
        try
        {
            var saved = _pcs.Save(new(_editId, FormName, FormCpu, FormGpu, ram, vram));
            if (saved is null) { PcStatus = _pcs.Problem; return; }
            IsEditing = false;
            PcStatus = "";
            ShowPcs();
            if (PcRows.Count(r => r.Compare) < MaxCompared && PcRows.FirstOrDefault(r => r.Build.Id == saved.Id) is { } row) row.Compare = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { PcStatus = "Could not save: " + e.Message; }
    }

    public void DeletePc(PcRow row)
    {
        if (_pcs is null) return;
        try
        {
            _pcs.Remove(row.Build.Id);
            if (_editId == row.Build.Id) IsEditing = false;
            ShowPcs();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { PcStatus = "Could not save the list: " + e.Message; }
    }

    // ------------------------------------------------------------------ comparison

    IReadOnlyList<PlanGame> _plan = Array.Empty<PlanGame>();
    IReadOnlyList<PlanTotal> _totals = Array.Empty<PlanTotal>();
    string _planStatus = "";
    bool _planning;
    int _planRun;

    public IReadOnlyList<PlanGame> Plan { get => _plan; private set => Set(ref _plan, value); }
    public IReadOnlyList<PlanTotal> Totals { get => _totals; private set => Set(ref _totals, value); }
    public string PlanStatus { get => _planStatus; private set { if (Set(ref _planStatus, value)) Raise(nameof(HasPlanStatus)); } }
    public bool HasPlanStatus => PlanStatus.Length > 0;
    public bool IsPlanning { get => _planning; private set => Set(ref _planning, value); }

    void ClearPlan()
    {
        _planRun++;
        IsPlanning = false;
        Plan = Array.Empty<PlanGame>();
        Totals = Array.Empty<PlanTotal>();
        PlanStatus = "";
    }

    public void StopPlan()
    {
        _planRun++;
        IsPlanning = false;
        PlanStatus = string.Create(CultureInfo.InvariantCulture, $"Stopped after {Plan.Count} games.");
    }

    sealed record Target(string Name, string From, bool Installed, Func<Task<GameLevels>> Levels);

    /// <summary>Installed games first, then saved ones that are not installed.</summary>
    List<Target> Targets()
    {
        var targets = new List<Target>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_vm.Session is { } session)
            foreach (var row in _vm.Games)
            {
                var (appId, name) = (session.AppIdFor(row.Game), row.Game.Name);
                seen.Add(name);
                if (appId is not null) seen.Add(appId);
                targets.Add(new(name, "Installed", true, () => GameCheck.LevelsForGameAsync(appId, name)));
            }
        foreach (var w in _wanted?.Items ?? Array.Empty<WantedGame>())
        {
            if (seen.Contains(w.Title) || (w.Ref is not null && seen.Contains(w.Ref))) continue;
            targets.Add(w.Source != "pasted" && w.Ref is { } id
                ? new(w.Title, "Wanted", false, () => GameCheck.LevelsForHitAsync(new(w.Source, id, w.Title)))
                : new(w.Title, "Wanted", false, () => Task.FromResult(new GameLevels(w.Title, null, "your pasted text",
                    Pasted.Level(w.Minimum), Pasted.Level(w.Recommended)))));
        }
        return targets;
    }

    /// <summary>One game at a time, so a long list does not flood Steam.</summary>
    public async Task CompareAsync()
    {
        var picked = PcRows.Where(r => r.Compare).Select(r => r.Build).ToList();
        if (picked.Count == 0) { PlanStatus = "Tick at least one saved PC to compare."; return; }
        if (picked.Count > MaxCompared) { PlanStatus = "Tick at most five PCs."; return; }
        var targets = Targets();
        if (targets.Count == 0) { PlanStatus = "There are no games to compare yet. Installed games appear once the scan finishes, and saved ones from Wanted."; return; }

        ClearPlan();
        var run = _planRun;
        IsPlanning = true;
        var games = new List<PlanGame>();
        var counts = picked.Select(_ => new Dictionary<UpgradeChange, int>()).ToList();
        try
        {
            var here = await PcAsync(null);
            var others = picked.Select(here.With).ToList();
            for (int i = 0; i < targets.Count; i++)
            {
                if (run != _planRun) return;
                var target = targets[i];
                PlanStatus = string.Create(CultureInfo.InvariantCulture, $"Checking {i + 1} of {targets.Count}: {target.Name}");
                GameLevels levels;
                try { levels = await Task.Run(target.Levels); }
                catch (Exception e) { levels = new(target.Name, null, "", null, null) { Problem = "The check did not finish: " + e.Message }; }
                if (run != _planRun) return;

                var before = levels.Check(here, target.Installed);
                var lines = new List<PlanLine> { Line("This PC", before, "") };
                for (int p = 0; p < picked.Count; p++)
                {
                    var after = levels.Check(others[p], target.Installed);
                    var change = before.Report is { } was && after.Report is { } now ? Upgrade.Compare(was, now) : UpgradeChange.Incomplete;
                    counts[p][change] = counts[p].GetValueOrDefault(change) + 1;
                    lines.Add(Line(picked[p].Name, after, Upgrade.Words(change)));
                }
                games.Add(new(target.Name, target.From, lines));
                Plan = games.ToList();
                Totals = picked.Select((b, p) => new PlanTotal(b.Name, string.Join("  ·  ", counts[p].OrderBy(c => c.Key)
                    .Select(c => string.Create(CultureInfo.InvariantCulture, $"{Upgrade.Words(c.Key)}: {c.Value}"))))).ToList();
            }
            PlanStatus = string.Create(CultureInfo.InvariantCulture, $"Compared {targets.Count} games.");
        }
        catch (Exception e)
        {
            if (run == _planRun) PlanStatus = "The comparison did not finish: " + e.Message;
        }
        finally
        {
            if (run == _planRun) IsPlanning = false;
        }

        static PlanLine Line(string pc, CheckResult result, string change)
        {
            var answer = result.Report is { } report ? Answer.From(report) : new Answer(AnswerTone.Unsure, "Can't fully tell", result.Problem);
            return new(pc, answer.Tone, answer.Headline, change);
        }
    }
}
