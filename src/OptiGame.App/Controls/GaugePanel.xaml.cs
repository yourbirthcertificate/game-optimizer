using System.Windows.Controls;

namespace OptiGame.App.Controls;

public partial class GaugePanel : UserControl
{
    public GaugePanel()
    {
        InitializeComponent();
        // Two gauges side by side once each has room for its part name and result.
        Tag = 1;
        SizeChanged += (_, e) => Tag = e.NewSize.Width >= 500 ? 2 : 1;
    }
}
