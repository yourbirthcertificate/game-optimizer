using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OptiGame.Core;
using OptiGame.Core.Art;
using OptiGame.Core.Recommend;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.ViewModels;

public sealed record HitView(SearchHit Hit)
{
    public string Name => Hit.Name;
    public string From => Hit.Source == "steam" ? "Steam" : "PCGamingWiki";
}

/// <summary>The "Can I Run It?" page: search for any game, installed or not, and compare it with this PC.</summary>
public sealed partial class RunViewModel : Observable
{
    readonly MainViewModel _vm;
    string _query = "", _status = "", _name = "";
    IReadOnlyList<HitView> _results = Array.Empty<HitView>();
    ImageSource? _art;
    string? _storeUrl;
    int _search, _pick;

    public RunViewModel(MainViewModel vm)
    {
        _vm = vm;
        vm.Live.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppVm.Profile)) Raise(nameof(PcText)); };
        LoadWanted();
        LoadPcs();
    }

    public VerdictModel Verdict { get; } = new();

    // ------------------------------------------------------------------ tabs: 0 check, 1 wanted, 2 paste, 3 upgrades

    int _tab, _resultTab;

    public int Tab
    {
        get => _tab;
        set
        {
            if (value < 0 || !Set(ref _tab, value)) return;
            Raise(nameof(IsSearchTab));
            Raise(nameof(IsWantedTab));
            Raise(nameof(IsPasteTab));
            Raise(nameof(IsUpgradeTab));
            Raise(nameof(ShowPicker));
            Raise(nameof(IsSimulated));
            Raise(nameof(PcText));
            Raise(nameof(ShowResult));
            if (value == 1) _ = CheckWantedAsync();
        }
    }

    public bool IsSearchTab => Tab == 0;
    public bool IsWantedTab => Tab == 1;
    public bool IsPasteTab => Tab == 2;
    public bool IsUpgradeTab => Tab == 3;
    /// <summary>The result stays with the tab that asked for it.</summary>
    public bool ShowResult => Verdict.IsShown && Tab == _resultTab;

    void ResultFor(int tab)
    {
        _resultTab = tab;
        Raise(nameof(ShowResult));
    }

    public string PcText
    {
        get
        {
            var hw = _vm.Session?.Hw ?? _vm.Live.Profile;
            var here = string.Create(CultureInfo.InvariantCulture, $"{hw.Cpu} · {hw.Gpu} · {Math.Ceiling(hw.RamGb - 0.05):0} GB memory");
            if (Tab == 3) return "This PC: " + here;
            return Choice.Build is { } build ? $"Checking a saved PC, not this one: {PcRow.PartsOf(build)}" : "Checking this PC: " + here;
        }
    }

    public string Query
    {
        get => _query;
        set { if (Set(ref _query, value)) _ = SearchAsync(value.Trim()); }
    }

    public IReadOnlyList<HitView> Results { get => _results; private set { if (Set(ref _results, value)) Raise(nameof(HasResults)); } }
    public bool HasResults => Results.Count > 0;
    public string Status { get => _status; private set { if (Set(ref _status, value)) Raise(nameof(HasStatus)); } }
    public bool HasStatus => Status.Length > 0;
    public string Name { get => _name; private set => Set(ref _name, value); }
    public ImageSource? Art { get => _art; private set { if (Set(ref _art, value)) Raise(nameof(HasNoArt)); } }
    public bool HasNoArt => Art is null;
    public string? StoreUrl { get => _storeUrl; private set { if (Set(ref _storeUrl, value)) Raise(nameof(HasStoreUrl)); } }
    public bool HasStoreUrl => StoreUrl is not null;

    async Task SearchAsync(string term)
    {
        var request = ++_search;
        Status = "";
        if (term.Length < 3)
        {
            Results = Array.Empty<HitView>();
            return;
        }
        await Task.Delay(500);
        if (request != _search) return;
        Status = "Searching…";
        try
        {
            var hits = await Task.Run(() => RequirementSource.SearchAsync(term));
            if (request != _search) return;
            Results = (hits ?? Array.Empty<SearchHit>()).Select(h => new HitView(h)).ToList();
            Status = hits is null ? "Steam and PCGamingWiki could not be reached. Try again when you are online."
                : hits.Count == 0 ? "No game found by that name." : "";
        }
        catch (Exception e)
        {
            if (request == _search) Status = "The search did not finish: " + e.Message;
        }
    }

    public async Task PickAsync(HitView picked)
    {
        var request = ++_pick;
        var choice = Choice;
        _again = () => PickAsync(picked);
        ++_search;   // a slower search must not reopen the list
        CannotSave();
        ResultFor(0);
        Results = Array.Empty<HitView>();
        Status = "";
        Name = picked.Name;
        Art = null;
        StoreUrl = null;
        Verdict.Busy();
        Raise(nameof(ShowResult));
        try
        {
            var pc = await PcAsync(choice.Build);
            var result = await Task.Run(() => GameCheck.ForHitAsync(picked.Hit, pc, installed: false));
            if (request != _pick) return;
            Name = result.Name;
            Verdict.Show(result);
            Verdict.CheckedFor = CheckedFor(choice);
            if (result.Report is not null) CanSave(picked.Hit with { Name = result.Name });
            StoreUrl = result.SteamAppId is { } id ? $"https://store.steampowered.com/app/{id}/"
                : "https://www.pcgamingwiki.com/wiki/" + Uri.EscapeDataString(picked.Hit.Id.Replace(' ', '_'));
            if (result.SteamAppId is not { } appId) return;
            var network = _vm.Live.Settings.FetchArt;
            var comparing = Verdict.CompareSourcesAsync(result, pc, installed: false, () => request == _pick);
            var file = await Task.Run(() => ArtService.BannerAsync(appId, network));
            if (request == _pick && file is not null) Art = Load(file);
            await comparing;
        }
        catch (Exception e)
        {
            if (request == _pick) Verdict.Fail("The check did not finish: " + e.Message);
        }
    }

    static ImageSource? Load(string file)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(file);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or System.IO.FileFormatException) { return null; }
    }
}
