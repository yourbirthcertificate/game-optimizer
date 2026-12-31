using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using OptiGame.Core.Library;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

/// <summary>Whether this PC can run each game, as a mark in the list, and starting it.</summary>
public sealed partial class GameRow
{
    Badge? _badge;
    bool? _canPlay;

    public Badge? Badge
    {
        get => _badge;
        set
        {
            if (!Set(ref _badge, value)) return;
            foreach (var n in new[] { nameof(HasBadge), nameof(BadgeGlyph), nameof(BadgeTone), nameof(BadgeText) }) Raise(n);
        }
    }

    public bool HasBadge => Badge is not null;
    public AnswerTone BadgeTone => Badge?.Tone ?? AnswerTone.Unsure;
    // A shape as well as a colour, so the colour is not the only signal.
    public string BadgeGlyph => BadgeTone switch
    {
        AnswerTone.Great => "\uE73E",
        AnswerTone.Minimum or AnswerTone.Close => "\uE7BA",
        AnswerTone.No => "\uE711",
        _ => "\uE9CE",
    };
    public string BadgeText => Badge is { } b ? $"{b.Headline}. {b.Line}" : "";

    public bool CanPlay => _canPlay ??= GameLauncher.Command(Game) is not null;

    /// <summary>Starts the game through its launcher. Says what was asked, not that it started.</summary>
    public void Play()
    {
        if (GameLauncher.Command(Game) is not { } command) { Live.Message = $"{Name}: no known way to start this copy."; return; }
        try
        {
            using var _ = Process.Start(command);
            Live.Message = $"{Name}: asked {Game.Store} to start it.";
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Live.Message = $"{Name} could not be started: {e.Message}";
        }
    }
}

public sealed partial class MainViewModel
{
    BadgeStore? _badges;
    bool _checking, _onlyCantRun;
    string _checkStatus = "";
    int _checkRun;

    public bool IsChecking { get => _checking; private set { if (Set(ref _checking, value)) Raise(nameof(CheckAllText)); } }
    public string CheckAllText => IsChecking ? "Stop" : "Check all";
    public string CheckStatus { get => _checkStatus; private set { if (Set(ref _checkStatus, value)) Raise(nameof(HasCheckStatus)); } }
    public bool HasCheckStatus => CheckStatus.Length > 0;

    public bool OnlyCantRun
    {
        get => _onlyCantRun;
        set
        {
            if (!Set(ref _onlyCantRun, value)) return;
            // A game that cannot run is often one that cannot be changed either, so look at all of them.
            if (value) FilterIndex = 2;
            if (value && !Games.Any(r => r.HasBadge)) CheckStatus = "No game has been checked yet. Choose Check all.";
            Raise(nameof(FiltersLabel));
            FilterChanged?.Invoke();
        }
    }

    /// <summary>Shows the answers kept from before, when they were for the hardware that is in this PC now.</summary>
    async Task LoadBadgesAsync(OptiGame.Core.Optimize.OptimizerSession session)
    {
        _checkRun++;
        IsChecking = false;
        CheckStatus = "";
        _badges = null;
        try
        {
            var store = await Task.Run(() => BadgeStore.Load(LocalSpecs.From(session.Hw).Key));
            if (Session != session) return;
            _badges = store;
            foreach (var row in Games) row.Badge = store.Get(row.Game.Id) ?? row.Badge;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Keeps an answer for the list. Losing this cache costs one more check, so a failed write is silent.</summary>
    public void KeepBadge(GameRow row, Answer answer, bool save = true)
    {
        if (_badges is null) return;
        row.Badge = _badges.Set(row.Game.Id, answer);
        if (save) SaveBadges();
    }

    void SaveBadges()
    {
        try { _badges?.Save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>One game at a time, so a long list does not flood Steam. A second click stops it.</summary>
    public async Task CheckAllAsync()
    {
        if (IsChecking)
        {
            _checkRun++;
            IsChecking = false;
            CheckStatus = "Stopped.";
            SaveBadges();
            return;
        }
        if (Session is not { } session || _badges is null) return;

        var run = ++_checkRun;
        var rows = Games.ToList();
        IsChecking = true;
        try
        {
            var pc = await Task.Run(() => LocalSpecs.From(session.Hw));
            for (int i = 0; i < rows.Count; i++)
            {
                if (run != _checkRun) return;
                var row = rows[i];
                CheckStatus = string.Create(CultureInfo.InvariantCulture, $"Checking {i + 1} of {rows.Count}");
                var appId = session.AppIdFor(row.Game);
                CheckResult? result = null;
                try { result = await Task.Run(() => GameCheck.ForGameAsync(appId, row.Game.Name, pc, installed: true)); }
                catch (Exception) { }
                if (run != _checkRun) return;
                if (result?.Report is { } report) KeepBadge(row, Answer.From(report), save: i % 10 == 9);
                if (_onlyCantRun) FilterChanged?.Invoke();
            }
            var cannot = rows.Count(r => r.Badge?.Tone == AnswerTone.No);
            var cannotTell = rows.Count(r => r.Badge is null || r.Badge.Tone == AnswerTone.Unsure);
            CheckStatus = string.Create(CultureInfo.InvariantCulture, $"Checked {rows.Count} games. Can't run: {cannot}. Can't tell: {cannotTell}.");
        }
        catch (Exception e)
        {
            if (run == _checkRun) CheckStatus = "The check did not finish: " + e.Message;
        }
        finally
        {
            SaveBadges();
            if (run == _checkRun) IsChecking = false;
        }
    }
}
