using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

public sealed partial class GameRow
{
    // ------------------------------------------------------------------ can this PC run it (when the game is selected)

    string? _verdictFor;
    int _verdictRequest;

    public VerdictModel Verdict { get; } = new();

    /// <summary>After a settings change: a newly linked app id is looked up for the game on screen.</summary>
    void RefreshVerdict()
    {
        if (ReferenceEquals(_vm.Selected, this)) _ = CheckSpecsAsync();
    }

    public async Task CheckSpecsAsync()
    {
        if (_vm.Session is not { } session) return;
        var appId = session.AppIdFor(Game);
        var asked = appId ?? Game.Name;
        if (_verdictFor == asked) return;
        _verdictFor = asked;
        var request = ++_verdictRequest;
        Verdict.Busy();

        // A short wait, so arrowing through the list does not queue a lookup for every game passed.
        await Task.Delay(350);
        if (request != _verdictRequest) return;
        if (!ReferenceEquals(_vm.Selected, this))
        {
            _verdictFor = null;
            Verdict.Clear();
            return;
        }

        try
        {
            var pc = await Task.Run(() => LocalSpecs.From(session.Hw));
            var result = await Task.Run(() => GameCheck.ForGameAsync(appId, Game.Name, pc, installed: true));
            if (request != _verdictRequest) return;
            Verdict.Show(result);
            if (result.Report is { } report) _vm.KeepBadge(this, Answer.From(report));
            if (result.Report is null) _verdictFor = null;   // try again the next time it is selected
            else await Verdict.CompareSourcesAsync(result, pc, installed: true, () => request == _verdictRequest);
        }
        catch (Exception e)
        {
            if (request != _verdictRequest) return;
            _verdictFor = null;
            Verdict.Fail("The check did not finish: " + e.Message);
        }
    }
}
