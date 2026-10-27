using System.Numerics;
using CivDle.Art.Capture;
using CivDle.Core.Content;
using CivDle.Logic.Capture;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Trailer bez enginu (F7, převod MonoGame <c>TrailerCanvas</c>,
/// <c>SpriteParadeShot</c>, <c>CityShowcaseShot</c>): plátno míchá barvy
/// jako předvynásobené kreslení, přehlídka napočítá čísla a stmívá se na
/// krajích, přelet nad městečkem se drží středu a s titulkem oddálí.
/// </summary>
public sealed class TrailerTests
{
    [Fact]
    public void TheCanvasBlendsFillsFadesAndDarkensItsEdges()
    {
        var canvas = new TrailerCanvas(192, 108);
        Assert.Equal(0.1f, canvas.Scale, 3);

        canvas.Clear(new Rgba(200, 100, 50));
        canvas.Fill(0, 0, 960, 1080, new Rgba(0, 0, 0), 0.5f);
        Assert.Equal(new Rgba(100, 50, 25, 255), canvas.Pixels[(50 * 192) + 10]);
        Assert.Equal(new Rgba(200, 100, 50, 255), canvas.Pixels[(50 * 192) + 150]);

        canvas.Clear(new Rgba(200, 200, 200));
        canvas.Vignette(0.5f);
        Assert.True(canvas.Pixels[0].R < canvas.Pixels[(54 * 192) + 96].R, "roh tmavší než střed");
        Assert.Equal(200, canvas.Pixels[(54 * 192) + 96].R);

        canvas.FadeToBlack(1f);
        Assert.All(canvas.Pixels, pixel => Assert.Equal(0, pixel.R));
    }

    [Fact]
    public void TextIsScaledToTheFontAndTinted()
    {
        var canvas = new TrailerCanvas(1920, 1080);
        canvas.Clear(Rgba.Black);

        // Bílý čtverec 10×10 „vykreslený" v písmu 34 px: v měřítku 1 (17 px) má poloviční velikost.
        var white = Enumerable.Repeat(new Rgba(255, 255, 255, 255), 100).ToArray();
        var stamp = new TextStamp(10, 10, white, ReferencePixels: 34f);
        Assert.Equal(5f, canvas.MeasureWidth(stamp, 1f), 3);

        canvas.DrawText(stamp, 100, 200, 1f, new Rgba(255, 226, 150));
        Assert.Equal(new Rgba(255, 226, 150, 255), canvas.Pixels[(202 * 1920) + 102]);
        Assert.Equal(Rgba.Black, canvas.Pixels[(202 * 1920) + 106]);

        // Zarovnání doprava končí na x.
        canvas.Clear(Rgba.Black);
        canvas.DrawText(stamp, 100, 200, 1f, Rgba.White, rightAligned: true);
        Assert.Equal(255, canvas.Pixels[(202 * 1920) + 97].R);
        Assert.Equal(0, canvas.Pixels[(202 * 1920) + 101].R);
    }

    [Fact]
    public void TheParadeCountsUpAndFadesAtItsEdges()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
        var parade = new SpriteParade(sprites, content);
        Assert.True(parade.BuildingCount > 50);
        Assert.Equal(VideoTiming.FrameCount(SpriteParade.DurationSeconds), parade.FrameCount);

        Assert.Equal(1, SpriteParade.Counting(300, 0f));
        Assert.Equal(300, SpriteParade.Counting(300, 5f));
        Assert.InRange(SpriteParade.Counting(300, 1.2f), 2, 299);

        var stamps = new BoxStamps();
        var canvas = new TrailerCanvas(480, 270);
        parade.DrawFrame(0, canvas, stamps);
        Assert.All(canvas.Pixels, pixel => Assert.True(pixel.R < 3, "první snímek je černý"));

        parade.DrawFrame(parade.FrameCount / 2, canvas, stamps);
        Assert.Contains(canvas.Pixels, pixel => pixel.R > 120);
        Assert.Contains(SpriteParade.Middle, stamps.Asked);
        Assert.Contains("1", stamps.Asked);
    }

    [Fact]
    public void TheFlyoverDriftsGentlyAndPullsBackForTheCaption()
    {
        var center = new Vector2(1000f, 2000f);
        var plain = new CityShowcase(3, center, caption: null);
        var titled = new CityShowcase(2, center, TrailerPreset.CityCaption);

        var start = plain.CameraAt(0);
        var end = plain.CameraAt(plain.FrameCount - 1);
        Assert.True(end.Zoom > start.Zoom, "kamera se pomalu přibližuje");
        Assert.True(Vector2.Distance(start.Position, end.Position) < 4f * 16f, "kamera se sotva hýbe");
        Assert.True(titled.CameraAt(0).Zoom < start.Zoom, "s titulkem víc oddáleno");

        var canvas = new TrailerCanvas(192, 108);
        canvas.Clear(new Rgba(100, 150, 100));
        plain.DrawOverlay(plain.FrameCount / 2, canvas, new BoxStamps());
        Assert.Equal(100, canvas.Pixels[(54 * 192) + 96].R);
    }

    [Fact]
    public void SnapshotsDrawIndividualsEvenFromAfar()
    {
        Assert.False(CivDle.Logic.Scene.WorldLod.ShowsIndividuals(0.3f));
        using (CivDle.Logic.Scene.WorldLod.Individuals())
        {
            Assert.True(CivDle.Logic.Scene.WorldLod.ShowsIndividuals(0.3f));
        }

        Assert.False(CivDle.Logic.Scene.WorldLod.ShowsIndividuals(0.3f), "rozsah se po skončení vrátí");
    }

    /// <summary>Každý nápis je bílý obdélník 6×10 na znak (písmo 20 px).</summary>
    private sealed class BoxStamps : ITextStamps
    {
        public List<string> Asked { get; } = new();

        public TextStamp? Get(string text)
        {
            Asked.Add(text);
            int width = 6 * text.Length;
            return new TextStamp(width, 10, Enumerable.Repeat(Rgba.White, width * 10).ToArray(), 20f);
        }
    }
}
