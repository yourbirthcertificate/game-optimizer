using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OptiGame.App.Controls;
using OptiGame.App.ViewModels;

namespace OptiGame.App.Pages;

public partial class RunPage : UserControl
{
    readonly RunViewModel _vm;

    public RunPage(MainViewModel vm)
    {
        _vm = new RunViewModel(vm);
        DataContext = _vm;
        InitializeComponent();
        IsVisibleChanged += (_, _) => { if (IsVisible) Dispatcher.BeginInvoke(() => Search.Focus()); };
    }

    void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (!_vm.HasResults) return;
        if (e.Key == Key.Enter) { Pick(_vm.Results[0]); e.Handled = true; }
        else if (e.Key == Key.Down)
        {
            Hits.SelectedIndex = 0;
            ((ListBoxItem?)Hits.ItemContainerGenerator.ContainerFromIndex(0))?.Focus();
            e.Handled = true;
        }
    }

    void Hits_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Hits.SelectedItem is HitView hit) { Pick(hit); e.Handled = true; }
    }

    void Hits_Click(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Hits, (DependencyObject)e.OriginalSource) is ListBoxItem { DataContext: HitView hit }) Pick(hit);
    }

    async void Pick(HitView hit) => await _vm.PickAsync(hit);

    static WantedRow? RowOf(object sender) => (sender as FrameworkElement)?.DataContext as WantedRow;

    async void Wanted_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) await _vm.OpenWantedAsync(row);
    }

    void RemoveWanted_Click(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is { } row) _vm.RemoveWanted(row);
    }

    void ReadPaste_Click(object sender, RoutedEventArgs e) => _vm.ReadPaste();

    async void ComparePaste_Click(object sender, RoutedEventArgs e)
    {
        await _vm.ComparePasteAsync();
        if (_vm.ShowResult) Result.BringIntoView();
    }

    void SaveWanted_Click(object sender, RoutedEventArgs e) => _vm.SaveWanted();

    void SaveImage_Click(object sender, RoutedEventArgs e) => ReportImage.SaveAs(Window.GetWindow(this)!, _vm.Verdict, _vm.Name, _vm.Art);

    static PcRow? PcOf(object sender) => (sender as FrameworkElement)?.DataContext as PcRow;

    void NewPc_Click(object sender, RoutedEventArgs e) => _vm.NewPc();

    void EditPc_Click(object sender, RoutedEventArgs e)
    {
        if (PcOf(sender) is { } row) _vm.Edit(row.Build);
    }

    void DeletePc_Click(object sender, RoutedEventArgs e)
    {
        if (PcOf(sender) is { } row && Ui.Confirm(Window.GetWindow(this)!, $"Delete the saved PC \"{row.Name}\"?", "OptiGame+"))
            _vm.DeletePc(row);
    }

    void SavePc_Click(object sender, RoutedEventArgs e) => _vm.SavePc();

    void CancelPc_Click(object sender, RoutedEventArgs e) => _vm.CancelEdit();

    async void Compare_Click(object sender, RoutedEventArgs e) => await _vm.CompareAsync();

    void StopPlan_Click(object sender, RoutedEventArgs e) => _vm.StopPlan();

    void Store_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.StoreUrl is not { } url || !url.StartsWith("https://", StringComparison.Ordinal)) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
    }
}
