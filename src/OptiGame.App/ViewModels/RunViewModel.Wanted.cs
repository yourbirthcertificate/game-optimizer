using System.IO;
using OptiGame.Core;
using OptiGame.Core.Recommend;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

/// <summary>One saved game in the list, with its answer once it has been checked.</summary>
public sealed class WantedRow : Observable
{
    string _headline = "Not checked yet", _line = "";
    AnswerTone _tone = AnswerTone.Unsure;

    public WantedRow(WantedGame game) => Game = game;

    public WantedGame Game { get; }
    public string Name => Game.Title;
    public string From => Game.Source switch { "steam" => "Steam", "pcgw" => "PCGamingWiki", _ => "Pasted" };
    public string Headline { get => _headline; set => Set(ref _headline, value); }
    public string Line { get => _line; set => Set(ref _line, value); }
    public AnswerTone Tone { get => _tone; set => Set(ref _tone, value); }
}

public sealed partial class RunViewModel
{
    WantedList? _wanted;
    IReadOnlyList<WantedRow> _wantedRows = Array.Empty<WantedRow>();
    string _wantedStatus = "";
    int _wantedCheck;

    // What "Save to wanted" would save: the game on screen.
    SearchHit? _saveHit;
    (string Title, PastedLevel? Minimum, PastedLevel? Recommended)? _savePasted;
    bool _canSave;
    string _saveText = "Save to wanted";

    public IReadOnlyList<WantedRow> Wanted { get => _wantedRows; private set { if (Set(ref _wantedRows, value)) { Raise(nameof(HasWanted)); Raise(nameof(WantedTab)); } } }
    public bool HasWanted => Wanted.Count > 0;
    public string WantedTab => HasWanted ? $"Wanted ({Wanted.Count})" : "Wanted";
    public string WantedStatus { get => _wantedStatus; private set { if (Set(ref _wantedStatus, value)) Raise(nameof(HasWantedStatus)); } }
    public bool HasWantedStatus => WantedStatus.Length > 0;
    public bool CanSaveWanted { get => _canSave; private set => Set(ref _canSave, value); }
    public string SaveWantedText { get => _saveText; private set => Set(ref _saveText, value); }

    void LoadWanted()
    {
        try
        {
            _wanted = WantedList.Load();
            WantedStatus = _wanted.Problem;
            ShowRows();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            WantedStatus = "The saved list could not be opened: " + e.Message;
        }
    }

    /// <summary>Keeps the answers already worked out for games that are still in the list.</summary>
    void ShowRows()
    {
        var old = Wanted.ToDictionary(r => r.Game.Id);
        Wanted = (_wanted?.Items ?? Array.Empty<WantedGame>()).Select(g => old.GetValueOrDefault(g.Id) ?? new WantedRow(g)).ToList();
    }

    void CannotSave()
    {
        _saveHit = null;
        _savePasted = null;
        CanSaveWanted = false;
        SaveWantedText = "Save to wanted";
    }

    void CanSave(SearchHit hit)
    {
        var saved = _wanted?.Items.Any(w => w.Source == hit.Source && w.Ref == hit.Id) == true;
        _saveHit = hit;
        CanSaveWanted = _wanted is not null && !saved;
        SaveWantedText = saved ? "Saved in wanted" : "Save to wanted";
    }

    void CanSave(string title, PastedLevel? minimum, PastedLevel? recommended)
    {
        _savePasted = (title, minimum, recommended);
        CanSaveWanted = _wanted is not null;
        SaveWantedText = "Save to wanted";
    }

    public void SaveWanted()
    {
        if (_wanted is null || !CanSaveWanted) return;
        try
        {
            var saved = _saveHit is { } hit ? _wanted.Add(hit)
                : _savePasted is { } p ? _wanted.AddPasted(p.Title, p.Minimum, p.Recommended) : null;
            if (saved is null) { WantedStatus = _wanted.Problem; return; }
            CanSaveWanted = false;
            SaveWantedText = "Saved in wanted";
            ShowRows();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            SaveWantedText = "Could not save: " + e.Message;
        }
    }

    public void RemoveWanted(WantedRow row)
    {
        if (_wanted is null) return;
        try
        {
            _wanted.Remove(row.Game.Id);
            ShowRows();
            if (_saveHit is { } hit) CanSave(hit);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { WantedStatus = "Could not save the list: " + e.Message; }
    }

    async Task<CheckResult> CheckSavedAsync(WantedGame game, LocalSpecs pc)
    {
        if (game.Source != "pasted" && game.Ref is { } id)
            return await Task.Run(() => GameCheck.ForHitAsync(new(game.Source, id, game.Title), pc, installed: false));
        var report = SpecReport.FromLevels(pc, Pasted.Level(game.Minimum), Pasted.Level(game.Recommended), installed: false);
        return new(report, game.Title, null, "your pasted text");
    }

    /// <summary>One at a time, so a long list does not flood Steam. Stops when the tab is left.</summary>
    async Task CheckWantedAsync()
    {
        var request = ++_wantedCheck;
        try
        {
            var pc = await PcAsync(Choice.Build);
            foreach (var row in Wanted)
            {
                if (request != _wantedCheck || Tab != 1) return;
                row.Headline = "Checking…";
                var result = await CheckSavedAsync(row.Game, pc);
                if (request != _wantedCheck) return;
                var answer = result.Report is { } report ? Answer.From(report) : new Answer(AnswerTone.Unsure, "Can't fully tell", result.Problem);
                (row.Tone, row.Headline, row.Line) = (answer.Tone, answer.Headline, answer.Line);
            }
        }
        catch (Exception e)
        {
            if (request == _wantedCheck) WantedStatus = "The check did not finish: " + e.Message;
        }
    }

    /// <summary>Opens a saved game's full result on the first tab.</summary>
    public async Task OpenWantedAsync(WantedRow row)
    {
        var game = row.Game;
        Tab = 0;
        if (game.Source != "pasted" && game.Ref is { } id)
        {
            await PickAsync(new HitView(new SearchHit(game.Source, id, game.Title)));
            return;
        }
        await ShowSavedPasteAsync(game);
    }

    async Task ShowSavedPasteAsync(WantedGame game)
    {
        var request = ++_pick;
        var choice = Choice;
        _again = () => ShowSavedPasteAsync(game);
        try
        {
            var pc = await PcAsync(choice.Build);
            var result = await CheckSavedAsync(game, pc);
            if (request != _pick) return;
            ShowPasted(result, tab: 0);
            Verdict.CheckedFor = CheckedFor(choice);
            SaveWantedText = "Saved in wanted";
        }
        catch (Exception e)
        {
            if (request == _pick) Verdict.Fail("The check did not finish: " + e.Message);
        }
    }

    /// <summary>A result with no store page or art: requirements the person pasted.</summary>
    void ShowPasted(CheckResult result, int tab)
    {
        CannotSave();
        Name = result.Name;
        Art = null;
        StoreUrl = null;
        Verdict.Show(result);
        ResultFor(tab);
    }
}
