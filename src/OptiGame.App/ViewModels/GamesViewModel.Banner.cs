using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OptiGame.Core.Art;

namespace OptiGame.App.ViewModels;

public sealed partial class GameRow
{
    // ------------------------------------------------------------------ the wide art on top of the selected game

    ImageSource? _hero;

    /// <summary>
    /// Your own cover if you chose one. Otherwise Steam's wide art, which has no logo baked in, so the name on it
    /// stays readable. Otherwise the cover.
    /// </summary>
    public ImageSource? Banner => ArtSource == "your image" ? Art : _hero ?? Art;
    public bool HasBanner => Banner is not null;
    /// <summary>Wide art fills the banner and loses a sliver of height; icons and tall covers are shown whole.</summary>
    public Stretch BannerStretch => Banner is { Height: > 0 } a && !(IsIcon && ReferenceEquals(a, Art)) && a.Width / a.Height >= 1.6
        ? Stretch.UniformToFill : Stretch.Uniform;

    void RaiseBanner()
    {
        Raise(nameof(Banner));
        Raise(nameof(HasBanner));
        Raise(nameof(BannerStretch));
    }

    /// <summary>Only for the game on screen. Sends nothing but the Steam app id, and nothing with art fetching off.</summary>
    public async Task LoadHeroAsync()
    {
        if (_hero is not null || ArtSource == "your image" || _vm.Session?.AppIdFor(Game) is not { } appId) return;
        var file = await ArtService.BannerAsync(appId, _vm.Live.Settings.FetchArt);
        if (file is null) return;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(file);
            image.EndInit();
            image.Freeze();
            _hero = image;
            RaiseBanner();
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException) { }
    }
}
