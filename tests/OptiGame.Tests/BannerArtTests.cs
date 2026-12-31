using System.Net;
using OptiGame.Core.Art;

namespace OptiGame.Tests;

/// <summary>Key art for a game that is not installed: Steam's hero image, then its header.</summary>
[Collection("data dir")]
public sealed class BannerArtTests : IDisposable
{
    readonly string? _oldData = Environment.GetEnvironmentVariable("GAMEOPT_DATA_DIR");
    readonly string _root = Path.Combine(Path.GetTempPath(), "gameopt-tests", Guid.NewGuid().ToString("N"));

    public BannerArtTests() => Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _root);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("GAMEOPT_DATA_DIR", _oldData);
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    sealed class Images(Func<string, bool> has) : HttpMessageHandler
    {
        public List<string> Asked { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            Asked.Add(url);
            var jpeg = new byte[64];
            jpeg[0] = 0xFF; jpeg[1] = 0xD8;
            return Task.FromResult(has(url)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(jpeg) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    // An app id no real Steam library cache will hold.
    const string App = "999999937";

    [Fact]
    public async Task The_header_stands_in_when_there_is_no_hero_and_the_answer_is_kept()
    {
        var images = new Images(u => u.EndsWith("header.jpg", StringComparison.Ordinal));
        using var http = new HttpClient(images);

        var path = await ArtService.BannerAsync(App, network: true, http);

        Assert.True(File.Exists(path));
        Assert.Equal(2, images.Asked.Count);
        Assert.EndsWith("library_hero.jpg", images.Asked[0]);
        Assert.Equal(path, await ArtService.BannerAsync(App, network: true, http));
        Assert.Equal(2, images.Asked.Count);
    }

    [Fact]
    public async Task With_network_art_off_nothing_is_asked()
    {
        var images = new Images(_ => true);
        using var http = new HttpClient(images);
        Assert.Null(await ArtService.BannerAsync(App, network: false, http));
        Assert.Empty(images.Asked);
    }

    [Fact]
    public async Task An_id_that_is_not_a_number_is_refused()
    {
        var images = new Images(_ => true);
        using var http = new HttpClient(images);
        Assert.Null(await ArtService.BannerAsync("../1", network: true, http));
        Assert.Empty(images.Asked);
    }
}
