using CivDle.Logic.Primitives;

namespace CivDle.Art.Capture;

/// <summary>
/// Nápis vykreslený enginem jednou do bitmapy (bílý, předvynásobená alfa,
/// řádek 0 nahoře) ve velikosti písma <see cref="ReferencePixels"/>. Plátno
/// ho zmenší na velikost záběru a obarví — písmo tak nemusí umět jádro.
/// </summary>
public sealed record TextStamp(int Width, int Height, Rgba[] Pixels, float ReferencePixels);

/// <summary>Nápisy připravené enginem; <c>null</c>, když nápis připravený není.</summary>
public interface ITextStamps
{
    TextStamp? Get(string text);
}

/// <summary>
/// Plátno snímku traileru (převod MonoGame <c>TrailerCanvas</c>) nad polem
/// pixelů: souřadnice v návrhovém rozlišení 1920×1080 se přepočtou na
/// skutečné (náhled má poloviční), plochy, přechod, vinětace, stmívání,
/// sprity a nápisy. Bez enginu — snímek je pole pixelů, které engine jen
/// uloží; dá se tak ověřit testem.
///
/// <para>Barvy se míchají „přes" (barva × alfa + pod tím × (1 − alfa)),
/// stejně jako předvynásobené kreslení v MonoGame.</para>
/// </summary>
public sealed class TrailerCanvas
{
    /// <summary>Návrhová šířka — všechny souřadnice záběrů jsou v ní.</summary>
    public const float DesignWidth = 1920f;

    /// <summary>Návrhová výška.</summary>
    public const float DesignHeight = 1080f;

    /// <summary>Velikost písma při měřítku nápisu 1 (návrhové pixely) — výchozí písmo MonoGame.</summary>
    public const float BaseFontPixels = 17f;

    private readonly Rgba[] _pixels;

    public TrailerCanvas(int width, int height)
    {
        Width = width;
        Height = height;
        Scale = height / DesignHeight;
        _pixels = new Rgba[width * height];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Návrhové pixely → skutečné.</summary>
    public float Scale { get; }

    /// <summary>Pixely snímku (řádek 0 nahoře).</summary>
    public Rgba[] Pixels => _pixels;

    public float Px(float design) => design * Scale;

    /// <summary>Celý snímek jednou barvou.</summary>
    public void Clear(Rgba color) => Array.Fill(_pixels, new Rgba(color.R, color.G, color.B, (byte)255));

    /// <summary>Snímek z jiného obrazu stejné velikosti (vykreslený svět).</summary>
    public void CopyFrom(Rgba[] image) => Array.Copy(image, _pixels, Math.Min(image.Length, _pixels.Length));

    /// <summary>Obdélník barvou s průhledností (návrhové souřadnice).</summary>
    public void Fill(float x, float y, float width, float height, Rgba color, float alpha = 1f)
    {
        float a = Math.Clamp(alpha * color.A / 255f, 0f, 1f);
        if (a <= 0f)
        {
            return;
        }

        int left = Math.Max(0, (int)MathF.Round(Px(x)));
        int top = Math.Max(0, (int)MathF.Round(Px(y)));
        int right = Math.Min(Width, left + Math.Max(1, (int)MathF.Round(Px(width))));
        int bottom = Math.Min(Height, top + Math.Max(1, (int)MathF.Round(Px(height))));
        for (int py = top; py < bottom; py++)
        {
            int row = py * Width;
            for (int px = left; px < right; px++)
            {
                _pixels[row + px] = Over(_pixels[row + px], color.R, color.G, color.B, a);
            }
        }
    }

    /// <summary>Svislý přechod přes celý snímek (pozadí přehlídky).</summary>
    public void VerticalGradient(Rgba top, Rgba bottom)
    {
        for (int py = 0; py < Height; py++)
        {
            var color = Rgba.Lerp(top, bottom, py / (float)Math.Max(1, Height - 1));
            Array.Fill(_pixels, new Rgba(color.R, color.G, color.B, (byte)255), py * Width, Width);
        }
    }

    /// <summary>Ztmavení k okrajům (čtvrtina výšky od každé hrany, kvadraticky).</summary>
    public void Vignette(float strength)
    {
        float thickness = Px(DesignHeight / 4f);
        for (int py = 0; py < Height; py++)
        {
            float edgeY = Math.Min(py, Height - 1 - py);
            int row = py * Width;
            for (int px = 0; px < Width; px++)
            {
                float edge = Math.Min(edgeY, Math.Min(px, Width - 1 - px));
                if (edge >= thickness)
                {
                    continue;
                }

                // Síla pásu u nejbližší hrany (v rozích se MonoGame pásy překrývaly — rozdíl je neznatelný).
                float t = 1f - (edge / thickness);
                _pixels[row + px] = Over(_pixels[row + px], 6, 8, 12, Math.Min(1f, strength * t * t));
            }
        }
    }

    /// <summary>Stmívání do černé (0 = nic, 1 = černá).</summary>
    public void FadeToBlack(float amount)
    {
        float a = Math.Clamp(amount, 0f, 1f);
        if (a <= 0.001f)
        {
            return;
        }

        for (int i = 0; i < _pixels.Length; i++)
        {
            _pixels[i] = Over(_pixels[i], 0, 0, 0, a);
        }
    }

    /// <summary>Šířka nápisu v návrhových pixelech při daném měřítku písma.</summary>
    public float MeasureWidth(TextStamp stamp, float fontScale) =>
        stamp.Width * (BaseFontPixels * fontScale / stamp.ReferencePixels);

    /// <summary>Měřítko písma, aby se nápis vešel do šířky (nejvýš <paramref name="preferred"/>).</summary>
    public float FitScale(float naturalWidthAtScaleOne, float maxWidth, float preferred) =>
        naturalWidthAtScaleOne <= 0 ? preferred : Math.Min(preferred, maxWidth / naturalWidthAtScaleOne);

    /// <summary>
    /// Nápis obarvený a zmenšený na velikost písma (návrhové souřadnice levého
    /// horního rohu; s <paramref name="rightAligned"/> pravého).
    /// </summary>
    public void DrawText(TextStamp stamp, float x, float y, float fontScale, Rgba color, float alpha = 1f, bool rightAligned = false)
    {
        float width = MeasureWidth(stamp, fontScale);
        float left = rightAligned ? x - width : x;
        float ratio = BaseFontPixels * fontScale * Scale / stamp.ReferencePixels;
        DrawScaled(stamp.Pixels, stamp.Width, stamp.Height, Px(left), Px(y), ratio, color, alpha, premultiplied: true);
    }

    /// <summary>Sprite (přímá alfa) vystředěný na bod, čtverec o straně <paramref name="size"/>, s tónem.</summary>
    public void DrawSprite(SpriteImage sprite, float centerX, float centerY, float size, Rgba tint, float alpha = 1f)
    {
        float side = Px(size);
        float ratio = side / Math.Max(sprite.Width, sprite.Height);
        float left = Px(centerX) - sprite.Width * ratio / 2f;
        float top = Px(centerY) - sprite.Height * ratio / 2f;
        DrawScaled(sprite.Pixels, sprite.Width, sprite.Height, left, top, ratio, tint, alpha, premultiplied: false);
    }

    /// <summary>
    /// Obraz zmenšený nebo zvětšený poměrem: zvětšení po pixelech (pixel art
    /// zůstane ostrý), zmenšení průměrem plochy (písmo nezubatí).
    /// </summary>
    private void DrawScaled(Rgba[] source, int sourceWidth, int sourceHeight, float left, float top, float ratio, Rgba tint, float alpha, bool premultiplied)
    {
        if (ratio <= 0f || alpha <= 0f)
        {
            return;
        }

        int destWidth = Math.Max(1, (int)MathF.Round(sourceWidth * ratio));
        int destHeight = Math.Max(1, (int)MathF.Round(sourceHeight * ratio));
        int x0 = (int)MathF.Round(left);
        int y0 = (int)MathF.Round(top);
        float tintR = tint.R / 255f, tintG = tint.G / 255f, tintB = tint.B / 255f;
        for (int dy = 0; dy < destHeight; dy++)
        {
            int py = y0 + dy;
            if ((uint)py >= (uint)Height)
            {
                continue;
            }

            float sy0 = dy / ratio;
            float sy1 = (dy + 1) / ratio;
            for (int dx = 0; dx < destWidth; dx++)
            {
                int px = x0 + dx;
                if ((uint)px >= (uint)Width)
                {
                    continue;
                }

                Sample(source, sourceWidth, sourceHeight, dx / ratio, sy0, (dx + 1) / ratio, sy1, premultiplied,
                    out float r, out float g, out float b, out float a);
                a *= alpha;
                if (a <= 0.002f)
                {
                    continue;
                }

                // r, g, b jsou předvynásobené (× a před násobením alfou snímku).
                int index = py * Width + px;
                var under = _pixels[index];
                float keep = 1f - a;
                _pixels[index] = new Rgba(
                    (byte)Math.Min(255f, r * alpha * tintR * 255f + under.R * keep),
                    (byte)Math.Min(255f, g * alpha * tintG * 255f + under.G * keep),
                    (byte)Math.Min(255f, b * alpha * tintB * 255f + under.B * keep),
                    (byte)255);
            }
        }
    }

    /// <summary>Průměr předvynásobené barvy v obdélníku zdroje (u zvětšení jeden pixel).</summary>
    private static void Sample(Rgba[] source, int width, int height, float x0, float y0, float x1, float y1, bool premultiplied,
        out float r, out float g, out float b, out float a)
    {
        int left = Math.Clamp((int)x0, 0, width - 1);
        int top = Math.Clamp((int)y0, 0, height - 1);
        int right = Math.Clamp((int)MathF.Ceiling(x1), left + 1, width);
        int bottom = Math.Clamp((int)MathF.Ceiling(y1), top + 1, height);
        float sumR = 0f, sumG = 0f, sumB = 0f, sumA = 0f;
        int count = 0;
        for (int sy = top; sy < bottom; sy++)
        {
            for (int sx = left; sx < right; sx++)
            {
                var pixel = source[sy * width + sx];
                float pa = pixel.A / 255f;
                float m = premultiplied ? 1f : pa;
                sumR += pixel.R / 255f * m;
                sumG += pixel.G / 255f * m;
                sumB += pixel.B / 255f * m;
                sumA += pa;
                count++;
            }
        }

        r = sumR / count;
        g = sumG / count;
        b = sumB / count;
        a = sumA / count;
    }

    private static Rgba Over(Rgba under, int r, int g, int b, float a)
    {
        float keep = 1f - a;
        return new Rgba(
            (byte)(r * a + under.R * keep),
            (byte)(g * a + under.G * keep),
            (byte)(b * a + under.B * keep),
            (byte)255);
    }
}
