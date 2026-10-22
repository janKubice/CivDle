using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Capture;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Rozměry a měřítko fotky a videa a texty karty (převod MonoGame
/// <c>CaptureFormatTests</c>): při vyšším rozlišení se nezmění <b>záběr</b>
/// (jen přibudou pixely), proužek roste s obrázkem a dá se vypnout.
/// </summary>
public sealed class CaptureFormatTests
{
    [Fact]
    public void EveryResolutionIsSixteenByNineAndHigherStepsAreBigger()
    {
        foreach (var resolution in Enum.GetValues<CaptureResolution>())
        {
            var (width, height) = ShareCardOptions.SizeOf(resolution);
            Assert.Equal(16.0 / 9.0, width / (double)height, 3);
        }

        Assert.True(ShareCardOptions.SizeOf(CaptureResolution.Hd1080).Width < ShareCardOptions.SizeOf(CaptureResolution.Qhd1440).Width);
        Assert.True(ShareCardOptions.SizeOf(CaptureResolution.Qhd1440).Width < ShareCardOptions.SizeOf(CaptureResolution.Uhd4K).Width);
    }

    [Fact]
    public void TheStripGrowsWithTheImageAndCanBeLeftOut()
    {
        var hd = ShareCardOptions.For(CaptureResolution.Hd1080, withStrip: true, fullDetail: false);
        var uhd = ShareCardOptions.For(CaptureResolution.Uhd4K, withStrip: true, fullDetail: false);
        Assert.True(uhd.StripHeight > hd.StripHeight);
        Assert.Equal(hd.StripHeight / (double)hd.Height, uhd.StripHeight / (double)uhd.Height, 2);
        Assert.Equal(2160f / ShareCardOptions.ReferenceHeight, uhd.Scale, 4);

        var bare = ShareCardOptions.For(CaptureResolution.Uhd4K, withStrip: false, fullDetail: false);
        Assert.Equal(0, bare.StripHeight);
        Assert.Equal(bare.Height, bare.SceneHeight);
    }

    [Fact]
    public void MorePixelsMeansTheSameFramingNotMoreWorld()
    {
        const float sourceZoom = 2f;
        const int windowHeight = 1080;
        var hd = ShareCardOptions.For(CaptureResolution.Hd1080, withStrip: false, fullDetail: false);
        var uhd = ShareCardOptions.For(CaptureResolution.Uhd4K, withStrip: false, fullDetail: false);

        Assert.Equal(hd.SceneHeight / hd.ZoomFor(sourceZoom, windowHeight), uhd.SceneHeight / uhd.ZoomFor(sourceZoom, windowHeight), 3);
        Assert.Equal(1.75f, hd.ZoomFor(1.75f, 1080), 4); // ve velikosti okna beze změny
        Assert.True(hd.ZoomFor(1.5f, 0) > 0f); // minimalizované okno není pád
    }

    [Fact]
    public void TheStripNamesTheCityAndItsNumbers()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var loc = new Localization(content.Languages, "cs");
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));

        Assert.Equal(loc["share.unnamed"], ShareCardText.Headline(sim, loc));
        string numbers = ShareCardText.Numbers(sim, loc);
        Assert.DoesNotContain("~", numbers);
        Assert.DoesNotContain("{", numbers);
        Assert.Equal("civdle-20261022-090501.png", ShareCardText.FileName(new DateTime(2026, 10, 22, 9, 5, 1)));
    }
}
