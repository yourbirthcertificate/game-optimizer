using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using OptiGame.App.Controls;
using OptiGame.App.ViewModels;
using OptiGame.Core.Art;
using OptiGame.Core.Library;
using OptiGame.Core.Hardware;
using OptiGame.Core.Optimize;
using OptiGame.Core.Safety;
using OptiGame.Core.SpecCheck;

namespace OptiGame.App.Pages;

/// <summary>
/// The one shared game list: recommended quality step, preview, apply and undo (the optimizer side) next to Boost,
/// "Use RTX GPU" and "Can this PC run it?" (the live side).
/// </summary>
public partial class GamesPage : UserControl
{
    readonly MainViewModel _vm;
    readonly DispatcherTimer _replanTimer;
    ICollectionView? _view;
    int _planVersion;
    OptimizerSession? S => _vm.Session;
    Window Owner => Window.GetWindow(this)!;

    public MainViewModel Vm => _vm;

    public GamesPage(MainViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        DataContext = vm;
        _replanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _replanTimer.Tick += async (_, _) => { _replanTimer.Stop(); await ReplanAllAsync(); };
        _vm.GlobalChanged += () => { _replanTimer.Stop(); _replanTimer.Start(); };
        _vm.RowChangedEvent += async row => await ReplanRowsAsync(new[] { row });
        _vm.FilterChanged += RefreshView;
        _vm.RecommendationNeededEvent += async row => await RecommendAsync(new[] { row });
        GlobalSlider.SizeChanged += (_, _) => LayoutTicks();
        // Display changes (a monitor plugged in, a new refresh rate) refresh what the app shows. Nothing is changed in Windows.
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        Unloaded += (_, _) => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
    }

    void OnDisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(async () =>
    {
        if (S is null) return;
        S.RefreshDisplays();
        _vm.RebuildChoices();
        foreach (var r in _vm.Games) r.SyncStep();
        _vm.Status = "Display settings changed; active modes and automatic caps updated.";
        await ReplanAllAsync();
    });

    public async Task LoadAsync()
    {
        _vm.Busy = true;
        _vm.Status = "Reading hardware and scanning games...";
        var session = await Task.Run(() => OptimizerSession.Load());
        _vm.Load(session);
        _view = CollectionViewSource.GetDefaultView(_vm.Games);
        _view.Filter = o => o is GameRow r && _vm.Matches(r);
        LayoutTicks();
        await ReplanAllAsync();
        _vm.Busy = false;
        _ = _vm.RefreshRunsAsync();
        _ = LoadArtLaterAsync();
        var supported = _vm.Games.Where(r => r.IsSupported).ToList();
        await RecommendAsync(supported);
        if (session.Notes.Count > 0) _vm.Status += "  " + string.Join("  ", session.Notes);
    }

    /// <summary>Art waits a moment so each game's executables (found in the background) can supply an icon as the last resort.</summary>
    async Task LoadArtLaterAsync()
    {
        await Task.Delay(1500);
        await _vm.LoadAllArtAsync();
    }

    async Task RecommendAsync(IReadOnlyList<GameRow> rows)
    {
        if (S is null || rows.Count == 0) return;
        var games = rows.Select(r => r.Game).ToList();
        var progress = new Progress<(int done, int total)>(p => _vm.Status = $"Reading published requirements {p.done}/{p.total}...");
        var session = S;
        await Task.Run(() => session.LoadRecommendationsAsync(games, progress));
        foreach (var r in rows) if (session.Recs.TryGetValue(r.Game.Id, out var rec)) r.SetRecommendation(rec);
        await ReplanRowsAsync(rows);
    }

    Task ReplanAllAsync() => ReplanRowsAsync(_vm.Games.ToList(), all: true);

    async Task ReplanRowsAsync(IReadOnlyList<GameRow> rows, bool all = false)
    {
        if (S is null) return;
        int version = all ? ++_planVersion : _planVersion;
        var work = rows.Select(r => (r.Game, Temp: r.TempExcluded.Count > 0 ? r.TempExcluded.ToList() : null)).ToList();
        var session = S;
        var plans = await Task.Run(() =>
        {
            var images = ProcessGuard.RunningImages();
            return work.Select(w => session.PlanFor(w.Game, w.Temp, null, images)).ToList();
        });
        if (version != _planVersion) return;
        for (int i = 0; i < rows.Count; i++) rows[i].Plan = plans[i];
        _vm.CountsChanged();
        RefreshView();
        int ready = _vm.Games.Count(g => g.CanOptimize);
        if (!_vm.Busy) _vm.Status = ready == 0 ? "Every supported game is already set for its choices." : $"{ready} game(s) have changes waiting.";
    }

    void RefreshView()
    {
        _view?.Refresh();
        var visible = _view?.Cast<GameRow>().ToList() ?? new List<GameRow>();
        ShownText.Text = $"Showing {visible.Count} of {_vm.Games.Count}";
        if (_vm.Selected is null || !visible.Contains(_vm.Selected)) _vm.Selected = visible.FirstOrDefault();
    }

    static readonly string[] OffsetTicks = { "Fastest", "-2", "-1", "Recommended", "+1", "+2", "Best looking" };

    void LayoutTicks()
    {
        GlobalTicks.Children.Clear();
        double w = GlobalSlider.ActualWidth;
        if (w <= 0) return;
        const double thumbHalf = 5.5;
        for (int i = 0; i < OffsetTicks.Length; i++)
        {
            bool mid = i == 3;
            var tb = new TextBlock { Text = OffsetTicks[i], FontSize = 12, FontWeight = mid ? FontWeights.SemiBold : FontWeights.Normal };
            tb.SetResourceReference(TextBlock.ForegroundProperty, mid ? "AccentTextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
            tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double x = thumbHalf + i * (w - 2 * thumbHalf) / (OffsetTicks.Length - 1);
            Canvas.SetLeft(tb, Math.Clamp(x - tb.DesiredSize.Width / 2, -8, w - tb.DesiredSize.Width + 8));
            GlobalTicks.Children.Add(tb);
        }
    }

    static GameRow? RowOf(object sender) => (sender as FrameworkElement)?.Tag as GameRow ?? (sender as FrameworkElement)?.DataContext as GameRow;

    void UseRecommended_Click(object sender, RoutedEventArgs e) => _vm.GlobalOffset = 0;
    void ResetRow_Click(object sender, RoutedEventArgs e) => RowOf(sender)?.ResetStep();
    void ClearKept_Click(object sender, RoutedEventArgs e) => RowOf(sender)?.ClearExclusions();
    void ResetChoices_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } r && Ui.Confirm(Owner, $"Remove every choice made for {r.Name} (step, profile, frame cap, display, kept settings, linked app id)?", "Reset choices"))
            r.ResetAllChoices();
    }

    void SelectShown_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _view?.Cast<GameRow>().ToList() ?? new List<GameRow>()) r.IsSelected = true;
    }
    void ClearSelection_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _vm.Games) r.IsSelected = false;
    }

    void Link_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string url && url.StartsWith("https://", StringComparison.Ordinal)) Open(url);
    }

    void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { Ui.Info(Owner, "Could not open it: " + ex.Message); }
    }

    void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender)?.Plan?.SettingsFolder is { } f && Directory.Exists(f)) Open(f);
    }

    async void AddRule_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } r || S is null) return;
        var dlg = new RuleWizardWindow(S, r.Game, Owner);
        dlg.ShowDialog();
        if (dlg.Saved) await LoadAsync();
    }

    void Launch_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { Game.SteamAppId: { } id } r) return;
        Open($"steam://rungameid/{id}");
        Ui.Info(Owner, $"Steam is starting {r.Name}. Let it reach the main menu, close it, then press F5 (Rescan).", "Launch once");
    }

    // ------------------------------------------------------------------ detail panel extras

    void Page_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control && _vm.Selected is { CanApply: true } r)
        {
            ApplyRow_Click(new FrameworkElement { Tag = r }, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    /// <summary>Opens a button's context menu under the button, with its right edge on the button's when <paramref name="alignRight"/> (the More button sits at the window's right edge).</summary>
    static void OpenMenu(object sender, bool alignRight)
    {
        if (sender is not Button { ContextMenu: { } m } b) return;
        m.PlacementTarget = b;
        if (alignRight)
        {
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.Custom;
            m.CustomPopupPlacementCallback = (popup, target, _) => new[]
            {
                new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(target.Width - popup.Width, target.Height), System.Windows.Controls.Primitives.PopupPrimaryAxis.None),
            };
        }
        else m.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        m.IsOpen = true;
    }

    void More_Click(object sender, RoutedEventArgs e) => OpenMenu(sender, alignRight: true);

    void ClearFilters_Click(object sender, RoutedEventArgs e)
    {
        _vm.Search = ""; _vm.StoreFilter = "All stores"; _vm.EngineFilter = "All engines"; _vm.OnlyCustom = false; _vm.OnlyPending = false; _vm.OnlyCantRun = false; _vm.FilterIndex = 0;
    }

    void SaveImage_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } r) ReportImage.SaveAs(Owner, r.Verdict, r.Name, r.Banner);
    }

    void ChangeArt_Click(object sender, RoutedEventArgs e) => OpenMenu(sender, alignRight: false);

    void ArtChoose_Click(object sender, RoutedEventArgs e) => ChooseGameImage(ArtSlot.Cover);

    void IconChoose_Click(object sender, RoutedEventArgs e) => ChooseGameImage(ArtSlot.SmallIcon);

    void ChooseGameImage(ArtSlot slot)
    {
        if (_vm.Selected is not { } r) return;
        var label = slot == ArtSlot.SmallIcon ? "Choose small icon" : "Choose cover";
        var formats = slot == ArtSlot.SmallIcon ? "*.png;*.ico;*.jpg;*.jpeg;*.webp" : "*.jpg;*.jpeg;*.png;*.webp";
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = label + " for " + r.Name,
            Filter = "Images (" + formats + ")|" + formats,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(Owner) != true) return;
        if (!r.ChooseArt(dialog.FileName, slot))
            Ui.Info(Owner, "Use a supported image that Windows can open, up to 8 MB.", label);
    }

    void IconReset_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is { } row && !row.ResetSmallIcon())
            Ui.Info(Owner, "The saved icon could not be removed.", "Reset small icon");
    }

    async void ArtRefetch_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { } r) return;
        ArtService.Reset(r.Game);
        await r.LoadArtAsync(_vm.Live.Settings.FetchArt, _vm.Live.Store.Data.SteamGridDbKey);
    }

    void AlwaysKeep_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ChangeItem item && _vm.Selected is { } r) r.AlwaysKeep(item);
    }

    async void FindLocations_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is { } r) await r.FindLocationsAsync();
    }

    void ChooseSnapshot(Action<GameRow, string> set)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Choose a snapshot", Filter = "Snapshot (*.json)|*.json", CheckFileExists = true };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true && _vm.Selected is { } r) set(r, dlg.FileName);
    }
    void ChooseBefore_Click(object sender, RoutedEventArgs e) => ChooseSnapshot((r, f) => r.DraftBefore = f);
    void ChooseAfter_Click(object sender, RoutedEventArgs e) => ChooseSnapshot((r, f) => r.DraftAfter = f);
    async void PreviewDraft_Click(object sender, RoutedEventArgs e) { if (_vm.Selected is { } r) await r.PreviewDraftAsync(); }
    async void SaveDraft_Click(object sender, RoutedEventArgs e) { if (_vm.Selected is { } r) await r.SaveDraftAsync(); }

    void OpenEvidence_Click(object sender, RoutedEventArgs e)
    {
        // Only https links from the evidence list are opened, in the default browser.
        if ((sender as FrameworkElement)?.DataContext is EvidenceLine { HasUrl: true } line)
            try { Process.Start(new ProcessStartInfo(line.Url!) { UseShellExecute = true }); } catch (Win32Exception) { }
    }

    void Undo_Click(object sender, RoutedEventArgs e) => History_Click(sender, null);

    // ------------------------------------------------------------------ live actions

    async void BoostRow_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } r) await r.Live.BoostOrRestoreAsync();
    }

    void UseGpu_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } r) return;
        r.Live.FixGpu(r.GpuPaths, r.Name);
        r.RefreshLive();
    }

    void Play_Click(object sender, RoutedEventArgs e) => RowOf(sender)?.Play();

    async void CheckAll_Click(object sender, RoutedEventArgs e) => await _vm.CheckAllAsync();

    // ------------------------------------------------------------------ previews and applying

    async void PreviewRow_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } r) await PreviewAndMaybeApply(new[] { r }, r.Name);
    }

    async void ApplyRow_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } r || S is null) return;
        await ReplanRowsAsync(new[] { r });
        if (r.Plan is { Status: PlanStatus.Ready } plan) await ApplyAsync(new[] { plan }, $"{r.Name}: {plan.Step.Label()}");
        else Ui.Info(Owner, r.StatusText, r.Name);
    }

    async void PreviewSelected_Click(object sender, RoutedEventArgs e) => await SelectedAction();
    async void ApplySelected_Click(object sender, RoutedEventArgs e) => await SelectedAction();

    async Task SelectedAction()
    {
        var rows = _vm.Games.Where(g => g.IsSelected).ToList();
        if (rows.Count == 0) { Ui.Info(Owner, "Tick the games you want first (the box at the left of each row, or Select shown)."); return; }
        await PreviewAndMaybeApply(rows, $"{rows.Count} selected game(s)");
    }

    async void OptimizeAll_Click(object sender, RoutedEventArgs e)
    {
        var rows = _vm.Games.Where(g => g.IsSupported).ToList();
        await PreviewAndMaybeApply(rows, $"all {rows.Count} supported games");
    }

    async Task PreviewAndMaybeApply(IReadOnlyList<GameRow> rows, string scope)
    {
        if (S is null) return;
        _vm.Busy = true;
        _vm.Status = "Checking " + scope + "...";
        await ReplanRowsAsync(rows);
        _vm.Busy = false;
        var plans = rows.Select(r => r.Plan).OfType<GamePlan>().Where(p => p.Status != PlanStatus.Skipped).ToList();
        if (plans.Count == 0) { Ui.Info(Owner, $"Nothing in {scope} can be changed.", "Preview"); return; }
        var dlg = new PreviewWindow(S, plans, scope, Owner);
        if (dlg.ShowDialog() == true && dlg.FinalPlans.Count > 0)
            await ApplyAsync(dlg.FinalPlans, plans.Count == 1 ? $"{plans[0].Game.Name}: {plans[0].Step.Label()}" : $"Optimize {scope}");
        await ReplanRowsAsync(rows);
    }

    async Task ApplyAsync(IReadOnlyList<GamePlan> plans, string summary)
    {
        if (plans.Count == 0) return;
        _vm.Busy = true;
        _vm.Status = "Backing up and writing settings...";
        var res = await Task.Run(() => Applier.Apply(plans, summary));
        _vm.Busy = false;
        var lines = new List<string>();
        lines.AddRange(res.Applied.Select(a => "Done: " + a));
        lines.AddRange(res.Refused.Select(r => "Not changed: " + r));
        lines.AddRange(res.Errors.Select(x => "Problem: " + x));
        if (res.RunId is not null) lines.Add($"\nBackups are in run {res.RunId}. Settings > History and restore can undo it.");
        MessageBox.Show(Owner, string.Join("\n", lines), "Optimize", MessageBoxButton.OK, res.Errors.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
        await ReplanAllAsync();
    }

    // ------------------------------------------------------------------ library and tools (also reached from Settings)

    public async void Rescan_Click(object? sender, RoutedEventArgs? e) => await LoadAsync();

    async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (S is null) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a game's install folder" };
        if (dlg.ShowDialog(Owner) != true) return;
        var path = dlg.FolderName;
        if (S.Prefs.ManualGames.Any(m => Core.Library.LibraryScanner.NormalizeDir(m.Path) == Core.Library.LibraryScanner.NormalizeDir(path)))
        { Ui.Info(Owner, "That folder is already in the list."); return; }
        S.Prefs.ManualGames.Add(new ManualGame { Path = path });
        S.Prefs.Save();
        await LoadAsync();
    }

    /// <summary>Installed programs and Start menu shortcuts that look like games. The person picks what to add.</summary>
    async void FindOther_Click(object sender, RoutedEventArgs e)
    {
        if (S is null) return;
        _vm.Status = "Looking through installed programs and the Start menu…";
        var library = S.Scan.Games.ToList();
        IReadOnlyList<Core.Library.Suggestion> found;
        try { found = await Task.Run(() => Core.Library.Suggestions.Find(new Core.Library.WindowsScanEnv(), library)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _vm.Status = "The search did not finish: " + ex.Message; return; }
        _vm.Status = "";
        if (found.Count == 0) { Ui.Info(Owner, "No other installed programs or shortcuts look like games."); return; }
        var dialog = new FoundGamesWindow(found, Owner);
        if (dialog.ShowDialog() != true || S is null) return;
        foreach (var s in dialog.Chosen)
            if (!S.Prefs.ManualGames.Any(m => Core.Library.LibraryScanner.NormalizeDir(m.Path) == Core.Library.LibraryScanner.NormalizeDir(s.Folder)))
                S.Prefs.ManualGames.Add(new ManualGame { Path = s.Folder, Name = s.Name });
        S.Prefs.Save();
        await LoadAsync();
    }

    async void ManageFolders_Click(object sender, RoutedEventArgs e)
    {
        if (S is null) return;
        if (new FoldersWindow(S.Prefs, Owner).ShowDialog() == true) await LoadAsync();
    }

    public async void History_Click(object? sender, RoutedEventArgs? e)
    {
        new HistoryWindow(Owner).ShowDialog();
        await ReplanAllAsync();
    }

    public async void Benchmarks_Click(object? sender, RoutedEventArgs? e)
    {
        if (S is null) return;
        new BenchmarksWindow(S, Owner).ShowDialog();
        await RecommendAsync(_vm.Games.Where(r => r.IsSupported).ToList());
    }

    public async void Wizard_Click(object? sender, RoutedEventArgs? e)
    {
        if (S is null) return;
        var dlg = new RuleWizardWindow(S, null, Owner);
        dlg.ShowDialog();
        if (dlg.Saved) await LoadAsync();
    }

    public void ValidateRules_Click(object? sender, RoutedEventArgs? e)
    {
        var errors = new List<string>();
        var rules = RuleSet.Load(errors);
        var text = $"{rules.Count} rule(s) loaded: {string.Join(", ", rules.Select(r => r.Id))}.\nYour rules folder: {RuleSet.UserRulesDir}";
        if (errors.Count > 0) text += "\n\nProblems:\n" + string.Join("\n", errors);
        Ui.Info(Owner, text, "Rule files");
    }

    public async void Profiles_Click(object? sender, RoutedEventArgs? e)
    {
        if (S is null) return;
        new ProfilesWindow(S, Owner).ShowDialog();
        _vm.RebuildChoices();
        foreach (var r in _vm.Games) r.SyncStep();
        await ReplanAllAsync();
    }

    public void Export_Click(object? sender, RoutedEventArgs? e)
    {
        if (S is null) return;
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "gameoptimizer-preferences.json", Filter = "JSON|*.json" };
        if (dlg.ShowDialog(Owner) != true) return;
        File.WriteAllText(dlg.FileName, PrefsTransfer.Export(S.Prefs));
        Ui.Info(Owner, "Exported profiles, choices, kept settings and your rules. Game saves, backups and benchmarks are not included.", "Export");
    }

    public async void Import_Click(object? sender, RoutedEventArgs? e)
    {
        if (S is null) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "JSON|*.json" };
        if (dlg.ShowDialog(Owner) != true) return;
        if (new ImportWindow(S, File.ReadAllText(dlg.FileName), Owner).ShowDialog() == true) await LoadAsync();
    }
}
