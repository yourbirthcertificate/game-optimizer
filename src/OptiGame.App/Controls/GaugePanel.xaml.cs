using System.Windows.Controls;

namespace OptiGame.App.Controls;

public partial class GaugePanel : UserControl
{
    /// <summary>A saved picture lists the requirements itself, so the folded list is left out there.</summary>
    public bool ShowFullRequirements
    {
        set => Full.Visibility = value ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    public GaugePanel()
    {
        InitializeComponent();
        // Two gauges side by side once each has room for its part name and result.
        Tag = 1;
        SizeChanged += (_, e) => Tag = e.NewSize.Width >= 500 ? 2 : 1;
    }
}
