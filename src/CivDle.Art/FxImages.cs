using CivDle.Logic.Primitives;

namespace CivDle.Art;

/// <summary>
/// Obrázky efektů, které nejsou pixel art: měkká skvrna mlhy a příčný
/// přechod slunečního paprsku. Unity je nahrává jako samostatné textury
/// s <b>bilineárním</b> vzorkováním (<see cref="Smooth"/>) — atlas spritů
/// vzorkuje bodově a skvrna natažená na desítky pixelů by z něj vyšla
/// schodovitá.
///
/// <para>Pixely jsou předvynásobené jako všechno v kresbě (bílá s krytím).
/// MonoGame tyhle textury nepředvynásoboval, takže kreslil i průhledné
/// okraje plnou barvou — viz poznámky u <c>ValleyMistPainter</c>
/// a <c>GodRayPainter</c>.</para>
/// </summary>
public static class FxImages
{
    /// <summary>Bílý pixel pro barevné obdélníky (atlas ho má vždy).</summary>
    public const string PixelId = "__pixel";

    /// <summary>Měkká kulatá skvrna mlhy (MonoGame <c>ValleyMistRenderer.BuildBlob</c>).</summary>
    public const string MistId = "fx.mist";

    /// <summary>Příčný přechod paprsku (MonoGame <c>GodRayRenderer.BuildBeam</c>).</summary>
    public const string BeamId = "fx.beam";

    /// <summary>
    /// Kruh světla pro aditivní vrstvy (záře budov, lampy) — široký měkký
    /// náběh místo úzkého jádra mlhy (<see cref="LightPool"/>).
    /// </summary>
    public const string LightId = "fx.light";

    /// <summary>Hrana kruhu světla v pixelech.</summary>
    public const int LightSize = 64;

    /// <summary>
    /// Měkký prstenec (vlna „lupnutí" při dostavbě a výrobě). Dřív se skládal
    /// ze čtyř obdélníků — při hromadné dostavbě z nich byla mřížka čtverců.
    /// </summary>
    public const string RingId = "fx.ring";

    /// <summary>Hrana prstence v pixelech.</summary>
    public const int RingSize = 64;

    /// <summary>Hrana skvrny mlhy v pixelech.</summary>
    public const int MistSize = 32;

    /// <summary>Výška přechodu paprsku. Čím víc, tím měkčí okraj.</summary>
    public const int BeamHeight = 64;

    /// <summary>
    /// Barva pro aditivní vrstvy (záře, paprsky, polární záře): složky
    /// ztlumené na jas, krytí plné. Aditivní materiál přičítá „barva × krytí"
    /// (jako MonoGame <c>BlendState.Additive</c> nad předvynásobenými daty),
    /// takže <c>barva * síla</c> by ztlumila i krytí a jas by se umocnil na
    /// druhou — polární záře se silou 0,1 přičítala setinu a nebyla vidět.
    /// </summary>
    public static Rgba Additive(Rgba color, float strength)
    {
        strength = Math.Clamp(strength, 0f, 1f);
        return new Rgba((int)(color.R * strength), (int)(color.G * strength), (int)(color.B * strength), 255);
    }

    /// <summary>Obrázky, které se vzorkují bilineárně (ID, obrázek).</summary>
    public static IEnumerable<(string Id, SpriteImage Image)> Smooth()
    {
        yield return (MistId, MistBlob());
        yield return (BeamId, Beam());
        yield return (LightId, LightPool());
        yield return (RingId, SoftRing());
    }

    /// <summary>
    /// Kulatá skvrna: krytí (1 − vzdálenost)². Kraj je přesně nula, jinak by
    /// se ze skvrn složil viditelný čtvercový rastr.
    /// </summary>
    public static SpriteImage MistBlob()
    {
        var pixels = new Rgba[MistSize * MistSize];
        float radius = MistSize * 0.5f;
        for (int y = 0; y < MistSize; y++)
        {
            for (int x = 0; x < MistSize; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float falloff = Math.Clamp(1f - MathF.Sqrt(dx * dx + dy * dy) / radius, 0f, 1f);
                pixels[y * MistSize + x] = White(falloff * falloff);
            }
        }

        return new SpriteImage(MistSize, MistSize, pixels, Array.Empty<RectI>(), isFlat: true);
    }

    /// <summary>
    /// Jeden sloupec: průhledný, uprostřed bílý, zase průhledný (kosinové okno
    /// na druhou — bez zlomu na okraji). Natažený do délky je z něj paprsek.
    /// </summary>
    public static SpriteImage Beam()
    {
        var pixels = new Rgba[BeamHeight];
        for (int i = 0; i < BeamHeight; i++)
        {
            float t = i / (BeamHeight - 1f);
            float falloff = 0.5f - 0.5f * MathF.Cos(t * (MathF.PI * 2f));
            pixels[i] = White(falloff * falloff);
        }

        return new SpriteImage(1, BeamHeight, pixels, Array.Empty<RectI>(), isFlat: true);
    }

    /// <summary>
    /// Kruh světla: krytí s^0,85, kde s je hladký schod (1 uprostřed, 0 na
    /// kraji, bez zlomu). Aditivní shader přičítá barvu × krytí textury
    /// (a sRGB textura se ještě převede do lineárního prostoru), takže světlo
    /// ubývá zhruba jako s v gama prostoru — louže světla je široká a měkká.
    /// Mlha (falloff²) by v téže cestě dala jen ostrý bod uprostřed.
    /// </summary>
    public static SpriteImage LightPool()
    {
        var pixels = new Rgba[LightSize * LightSize];
        float radius = LightSize * 0.5f;
        for (int y = 0; y < LightSize; y++)
        {
            for (int x = 0; x < LightSize; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float t = Math.Clamp(1f - MathF.Sqrt(dx * dx + dy * dy) / radius, 0f, 1f);
                float smooth = t * t * (3f - 2f * t);
                pixels[y * LightSize + x] = White(MathF.Pow(smooth, 0.85f));
            }
        }

        return new SpriteImage(LightSize, LightSize, pixels, Array.Empty<RectI>(), isFlat: true);
    }

    /// <summary>
    /// Prstenec: krytí jako gaussovský pruh kolem 80 % poloměru, uvnitř
    /// i venku nula — při roztažení na desítky pixelů zůstane kulatý a měkký.
    /// </summary>
    public static SpriteImage SoftRing()
    {
        var pixels = new Rgba[RingSize * RingSize];
        float radius = RingSize * 0.5f;
        for (int y = 0; y < RingSize; y++)
        {
            for (int x = 0; x < RingSize; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float r = MathF.Sqrt(dx * dx + dy * dy) / radius;
                float band = (r - 0.8f) / 0.1f;
                float alpha = r >= 1f ? 0f : MathF.Exp(-band * band);
                pixels[y * RingSize + x] = White(alpha);
            }
        }

        return new SpriteImage(RingSize, RingSize, pixels, Array.Empty<RectI>(), isFlat: true);
    }

    private static Rgba White(float alpha)
    {
        int a = (int)MathF.Round(Math.Clamp(alpha, 0f, 1f) * 255f);
        return new Rgba(a, a, a, a);
    }
}
