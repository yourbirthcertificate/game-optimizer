using System.Windows.Controls;
using System.Windows.Media;
using OptiGame.App.ViewModels;

namespace OptiGame.App.Controls;

public sealed record ReportData(string Name, ImageSource? Art, VerdictModel Verdict, string Date)
{
    public bool HasArt => Art is not null;
}

public partial class ReportCard : UserControl
{
    public ReportCard()
    {
        InitializeComponent();
        Panel.ShowFullRequirements = false;
    }
}
