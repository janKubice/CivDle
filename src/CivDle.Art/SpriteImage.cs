using CivDle.Logic.Primitives;

namespace CivDle.Art;

/// <summary>
/// Hotový sprite: pixely a to, co o kresbě ví render.
///
/// <para>Náhrada textury z MonoGame verze. Knihovna kresby nezná grafické
/// zařízení — Unity si obrázek nahraje do atlasu sama (převrácení řádků,
/// <c>Sprite.Create</c>). Pixely jsou po řádcích od <b>levého horního</b>
/// rohu, s přímou (nepředvynásobenou) alfou, stejně jako je kreslí
/// <see cref="PixelCanvas"/>.</para>
/// </summary>
public sealed class SpriteImage
{
    public SpriteImage(int width, int height, Rgba[] pixels, IReadOnlyList<RectI> windows, bool isFlat)
    {
        if (pixels.Length != width * height)
        {
            throw new ArgumentException($"Obrázek {width}×{height} potřebuje {width * height} pixelů, dostal {pixels.Length}.", nameof(pixels));
        }

        Width = width;
        Height = height;
        Pixels = pixels;
        Windows = windows;
        IsFlat = isFlat;
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Pixely po řádcích od levého horního rohu.</summary>
    public Rgba[] Pixels { get; }

    /// <summary>Okna v souřadnicích spritu — v noci se rozsvítí (viz <see cref="PixelCanvas.Window"/>).</summary>
    public IReadOnlyList<RectI> Windows { get; }

    /// <summary>Leží kresba na zemi (pole, plochy)? Pak na ni nepatří sněhová čepice.</summary>
    public bool IsFlat { get; }

    /// <summary>Barva pixelu; mimo obrázek průhledná.</summary>
    public Rgba At(int x, int y) =>
        x < 0 || x >= Width || y < 0 || y >= Height ? Rgba.Transparent : Pixels[y * Width + x];

    /// <summary>
    /// Otisk pixelů (FNV-1a nad RGBA). Testy shody s MonoGame verzí porovnávají
    /// otisky, ne celé obrázky — stejný otisk znamená stejný sprite.
    /// </summary>
    public ulong Fingerprint()
    {
        ulong hash = 14695981039346656037UL;
        foreach (var pixel in Pixels)
        {
            hash = (hash ^ pixel.R) * 1099511628211UL;
            hash = (hash ^ pixel.G) * 1099511628211UL;
            hash = (hash ^ pixel.B) * 1099511628211UL;
            hash = (hash ^ pixel.A) * 1099511628211UL;
        }

        return hash;
    }
}
