using CivDle.Art;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Měkká skvrna stínu a práh pohledu z výšky — drobnosti, na kterých se
/// musí MonoGame a Unity verze shodnout.
/// </summary>
public class SoftShadowImageTests
{
    [Fact]
    public void TheBlobIsSolidInTheMiddleAndGoneAtTheCorners()
    {
        var image = SoftShadowImage.Build();
        int middle = SoftShadowImage.Size / 2;

        Assert.True(image.At(middle, middle).A > 240);
        Assert.Equal(0, image.At(0, 0).A);
        Assert.Equal(0, image.At(SoftShadowImage.Size - 1, SoftShadowImage.Size - 1).A);
    }

    [Fact]
    public void ItIsStoredPremultipliedLikeEveryOtherSprite()
    {
        // Atlas převádí na přímou alfu všechno jednou cestou. Kdyby skvrna byla
        // uložená jinak než ostatní sprity, převod by ji zesvětlil.
        var image = SoftShadowImage.Build();
        for (int i = 0; i < image.Pixels.Length; i++)
        {
            var pixel = image.Pixels[i];
            Assert.True(pixel.R == pixel.A && pixel.G == pixel.A && pixel.B == pixel.A, $"pixel {i}: {pixel}");
        }
    }

    [Fact]
    public void TheFalloffMatchesTheMonoGameBlob()
    {
        // MonoGame SoftShadow: Color.White * (1 − vzdálenost)², vzdálenost od
        // středu pixelu v poloměrech.
        var image = SoftShadowImage.Build();
        const float radius = SoftShadowImage.Size * 0.5f;
        float dx = (10 + 0.5f - radius) / radius;
        float dy = (20 + 0.5f - radius) / radius;
        float alpha = Math.Clamp(1f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);

        Assert.Equal((int)(255 * alpha * alpha), image.At(10, 20).A);
    }

    [Fact]
    public void IndividualsDisappearBelowHalfZoom()
    {
        // Stejný práh jako MonoGame CityScaleRenderer.ThresholdZoom.
        Assert.True(WorldLod.ShowsIndividuals(0.5f));
        Assert.False(WorldLod.ShowsIndividuals(0.49f));
    }
}
