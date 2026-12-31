using System.IO;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

/// <summary>One compared part: what the game asks for and what this PC has.</summary>
public sealed record VerdictLine(string Part, string Minimum, string Recommended, string Yours);

public sealed partial class GameRow
{
    // ------------------------------------------------------------------ can this PC run it (on demand)

    string _verdictHeadline = "", _verdictDetail = "", _verdictIssues = "";
    IReadOnlyList<VerdictLine> _verdictLines = Array.Empty<VerdictLine>();
    bool _checking;
    string? _checkedAppId;

    /// <summary>After a settings change: the button follows a linked app id, and an answer for another id is dropped.</summary>
    void RefreshVerdict()
    {
        Raise(nameof(CanCheck));
        Raise(nameof(CheckTip));
        if (_checkedAppId is null || _checkedAppId == _vm.Session?.AppIdFor(Game)) return;
        _checkedAppId = null;
        VerdictHeadline = VerdictDetail = VerdictIssues = "";
        VerdictLines = Array.Empty<VerdictLine>();
    }

    public string VerdictHeadline { get => _verdictHeadline; private set { if (Set(ref _verdictHeadline, value)) Raise(nameof(HasVerdict)); } }
    public string VerdictDetail { get => _verdictDetail; private set => Set(ref _verdictDetail, value); }
    public string VerdictIssues { get => _verdictIssues; private set { if (Set(ref _verdictIssues, value)) Raise(nameof(HasVerdictIssues)); } }
    public IReadOnlyList<VerdictLine> VerdictLines { get => _verdictLines; private set => Set(ref _verdictLines, value); }
    public bool HasVerdict => VerdictHeadline.Length > 0;
    public bool HasVerdictIssues => VerdictIssues.Length > 0;
    public bool CanCheck => !_checking && _vm.Session?.AppIdFor(Game) is not null;
    public string CheckTip => _vm.Session?.AppIdFor(Game) is null
        ? "This needs the game's Steam app id. You can link one in the game's Settings panel."
        : "Compare this PC with the requirements Steam lists. Only the app id is sent.";

    public async Task CheckSpecsAsync()
    {
        if (_vm.Session is not { } session || session.AppIdFor(Game) is not { } appId || _checking) return;
        _checking = true;
        _checkedAppId = appId;
        Raise(nameof(CanCheck));
        VerdictHeadline = "Checking…";
        VerdictDetail = VerdictIssues = "";
        VerdictLines = Array.Empty<VerdictLine>();
        try
        {
            var report = await Task.Run(() => SpecReport.ForSteamAppAsync(appId, LocalSpecs.From(session.Hw), installed: true));
            if (report is null)
            {
                VerdictHeadline = "No answer";
                VerdictDetail = "Steam's requirements could not be read and nothing is cached. Try again when you are online.";
                return;
            }
            VerdictHeadline = report.Summary.Headline;
            VerdictDetail = report.Summary.Detail;
            VerdictIssues = report.Summary.Issues.Count == 0 ? ""
                : string.Join(Environment.NewLine, report.Summary.Issues.Prepend(report.Summary.IssuesTitle + ":"));
            VerdictLines = Lines(report);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            VerdictHeadline = "No answer";
            VerdictDetail = "Could not read this PC's details: " + e.Message;
        }
        finally
        {
            _checking = false;
            Raise(nameof(CanCheck));
        }
    }

    static List<VerdictLine> Lines(SpecReport report)
    {
        var rows = (report.Minimum?.Rows ?? Array.Empty<SpecRow>()).Concat(report.Recommended?.Rows ?? Array.Empty<SpecRow>()).ToList();
        string Asked(LevelResult? level, string key) => level?.Rows.FirstOrDefault(r => r.Key == key) is { } r
            ? r.Status switch
            {
                OptiGame.Core.SpecCheck.RowStatus.Pass => "Met: ",
                OptiGame.Core.SpecCheck.RowStatus.Close => "Close: ",
                OptiGame.Core.SpecCheck.RowStatus.Fail => "Not met: ",
                _ => r.Why == UnknownReason.NotListed ? "" : "Not checked: ",
            } + r.Required
            : "Not specified";
        return rows.Select(r => r.Key).Distinct()
            .Select(key =>
            {
                var first = rows.First(r => r.Key == key);
                return new VerdictLine(first.Label, "Minimum. " + Asked(report.Minimum, key),
                    "Recommended. " + Asked(report.Recommended, key), "This PC: " + first.Yours);
            }).ToList();
    }
}
