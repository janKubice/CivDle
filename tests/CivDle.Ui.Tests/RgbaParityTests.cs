using CivDle.Logic.Primitives;
using Microsoft.Xna.Framework;
using Xunit;

namespace CivDle.Ui.Tests;

/// <summary>
/// <see cref="Rgba"/> počítá bit po bitu stejně jako MonoGame <see cref="Color"/>.
///
/// <para>Na tom stojí převod procedurální kresby do Unity
/// (docs/unity/04-roadmapa.md, F1): přenesení malíři mají dát identický
/// obrázek. Kdyby se Rgba lišil třeba jen zaokrouhlením, rozešel by se každý
/// poloprůhledný pixel. Testuje se proti skutečnému typu z MonoGame na
/// tisících náhodných vstupů, včetně hodnot mimo rozsah.</para>
/// </summary>
public sealed class RgbaParityTests
{
    private const int Samples = 20_000;

    [Fact]
    public void IntegerConstructorsClampLikeMonoGame()
    {
        var random = new Random(1);
        for (int i = 0; i < Samples; i++)
        {
            int r = random.Next(-300, 600), g = random.Next(-300, 600), b = random.Next(-300, 600), a = random.Next(-300, 600);
            Assert.Equal(new Color(r, g, b).PackedValue, new Rgba(r, g, b).PackedValue);
            Assert.Equal(new Color(r, g, b, a).PackedValue, new Rgba(r, g, b, a).PackedValue);
        }
    }

    [Fact]
    public void FloatConstructorsTruncateLikeMonoGame()
    {
        var random = new Random(2);
        for (int i = 0; i < Samples; i++)
        {
            float r = NextFloat(random), g = NextFloat(random), b = NextFloat(random), a = NextFloat(random);
            Assert.Equal(new Color(r, g, b).PackedValue, new Rgba(r, g, b).PackedValue);
            Assert.Equal(new Color(r, g, b, a).PackedValue, new Rgba(r, g, b, a).PackedValue);
        }
    }

    [Fact]
    public void ScalingAndAlphaMatchMonoGame()
    {
        var random = new Random(3);
        for (int i = 0; i < Samples; i++)
        {
            var (xna, own) = RandomPair(random);
            float scale = NextFloat(random) * 2f;
            Assert.Equal((xna * scale).PackedValue, (own * scale).PackedValue);

            int alpha = random.Next(-50, 400);
            Assert.Equal(new Color(xna, alpha).PackedValue, new Rgba(own, alpha).PackedValue);

            float alphaF = NextFloat(random);
            Assert.Equal(new Color(xna, alphaF).PackedValue, new Rgba(own, alphaF).PackedValue);
        }
    }

    [Fact]
    public void LerpMatchesMonoGame()
    {
        var random = new Random(4);
        for (int i = 0; i < Samples; i++)
        {
            var (xna1, own1) = RandomPair(random);
            var (xna2, own2) = RandomPair(random);
            float amount = NextFloat(random);
            Assert.Equal(Color.Lerp(xna1, xna2, amount).PackedValue, Rgba.Lerp(own1, own2, amount).PackedValue);
            Assert.Equal(MathHelper.Lerp(xna1.R, xna2.R, amount), MathUtil.Lerp(own1.R, own2.R, amount));
        }
    }

    [Fact]
    public void NonPremultipliedMatchesMonoGame()
    {
        var random = new Random(5);
        for (int i = 0; i < Samples; i++)
        {
            int r = random.Next(0, 256), g = random.Next(0, 256), b = random.Next(0, 256), a = random.Next(0, 256);
            Assert.Equal(Color.FromNonPremultiplied(r, g, b, a).PackedValue, Rgba.FromNonPremultiplied(r, g, b, a).PackedValue);
        }
    }

    [Fact]
    public void NamedColorsMatchMonoGame()
    {
        Assert.Equal(Color.White.PackedValue, Rgba.White.PackedValue);
        Assert.Equal(Color.Black.PackedValue, Rgba.Black.PackedValue);
        Assert.Equal(Color.Transparent.PackedValue, Rgba.Transparent.PackedValue);
    }

    [Fact]
    public void RectanglesBehaveLikeMonoGame()
    {
        var random = new Random(6);
        for (int i = 0; i < Samples; i++)
        {
            int x = random.Next(-20, 20), y = random.Next(-20, 20), w = random.Next(0, 15), h = random.Next(0, 15);
            var xna = new Rectangle(x, y, w, h);
            var own = new RectI(x, y, w, h);
            int px = random.Next(-25, 40), py = random.Next(-25, 40);
            Assert.Equal(xna.Contains(px, py), own.Contains(px, py));
            Assert.Equal((xna.Right, xna.Bottom), (own.Right, own.Bottom));

            var other = new Rectangle(random.Next(-20, 20), random.Next(-20, 20), random.Next(0, 15), random.Next(0, 15));
            Assert.Equal(xna.Intersects(other), own.Intersects(new RectI(other.X, other.Y, other.Width, other.Height)));
        }
    }

    private static float NextFloat(Random random) => (float)(random.NextDouble() * 2.0 - 0.5);

    private static (Color Xna, Rgba Own) RandomPair(Random random)
    {
        int r = random.Next(256), g = random.Next(256), b = random.Next(256), a = random.Next(256);
        return (new Color(r, g, b, a), new Rgba(r, g, b, a));
    }
}
