using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OptiGame.App.ViewModels;

namespace OptiGame.App.Controls;

/// <summary>Draws one answer to a PNG on this PC.</summary>
public static class ReportImage
{
    public static byte[] Png(VerdictModel verdict, string name, ImageSource? art)
    {
        var date = "Checked on " + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " with OptiGame+.";
        var card = new ReportCard { DataContext = new ReportData(name, art, verdict, date) };
        // Twice: the gauges pick their columns from the width of the first pass.
        for (int pass = 0; pass < 2; pass++)
        {
            card.Measure(new Size(900, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            card.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
        }
        var bitmap = new RenderTargetBitmap(900 * 3 / 2, (int)Math.Ceiling(card.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        bitmap.Render(card);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        png.Save(stream);
        return stream.ToArray();
    }

    /// <summary>Asks where to put the picture and writes it there.</summary>
    public static void SaveAs(Window owner, VerdictModel verdict, string name, ImageSource? art)
    {
        if (!verdict.HasReport) return;
        var safe = string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = (safe.Length > 0 ? safe : "game") + " - can I run it.png",
            Filter = "PNG image|*.png",
        };
        if (dialog.ShowDialog(owner) != true) return;
        try { File.WriteAllBytes(dialog.FileName, Png(verdict, name, art)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Ui.Info(owner, "Could not save the picture: " + e.Message); }
    }
}
