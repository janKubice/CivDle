using CivDle.Logic.Primitives;

namespace CivDle.Art;

/// <summary>
/// Měkká skvrna pro kontaktní stíny budov a stromů — bílá s průhledností,
/// která ke kraji kvadraticky slábne (stejný průběh jako MonoGame
/// <c>SoftShadow</c>).
///
/// <para>Uložená <b>předvynásobeně</b> (<c>Color.White * alpha</c>) jako
/// všechny sprity kresby; na přímou alfu pro Unity ji převede až atlas,
/// stejně jako všechno ostatní. Barvu a sílu stínu dává barva rendereru.</para>
/// </summary>
public static class SoftShadowImage
{
    /// <summary>Rozlišení skvrny (dost na hladký přechod i u velkých budov).</summary>
    public const int Size = 64;

    /// <summary>ID v knihovně spritů / atlasu.</summary>
    public const string Id = "fx.soft_shadow";

    public static SpriteImage Build()
    {
        var pixels = new Rgba[Size * Size];
        const float radius = Size * 0.5f;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float dx = (x + 0.5f - radius) / radius;
                float dy = (y + 0.5f - radius) / radius;
                float alpha = Math.Clamp(1f - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
                alpha *= alpha;
                int a = (int)(255 * alpha);
                pixels[y * Size + x] = new Rgba(a, a, a, a);
            }
        }

        return new SpriteImage(Size, Size, pixels, Array.Empty<RectI>(), isFlat: true);
    }
}
