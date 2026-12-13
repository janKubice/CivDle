using System.Numerics;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Capture.Shorts;

/// <summary>
/// Kamera „jako hráč": kam se v daném snímku záběru dívat a jak blízko.
///
/// <para>Proč ne prostá interpolace: lineární jízda vypadá jako dron na
/// kolejích a divák pozná, že to nikdo nehraje. Hráč táhne myší s náběhem
/// a doběhem, přibližuje kolečkem po krocích (každý krok dojede) a obraz se
/// nikdy úplně nezastaví. Tady je to všechno deterministicky ze snímku, takže
/// stejný záběr vyjde vždy stejně.</para>
/// </summary>
public static class ShortCamera
{
    /// <summary>Jak moc se jízda zjemní na začátku a konci (0 = lineárně, 1 = smoothstep).</summary>
    public const float EaseAmount = 0.6f;

    /// <summary>
    /// Střed kamery (dlaždice) a přiblížení v daném snímku. Režie
    /// (<see cref="ShortContext.CameraTile"/>, <see cref="ShortContext.Zoom"/>) má přednost.
    /// </summary>
    public static (Vector2 CenterTiles, float Zoom) At(ShortSegment segment, ShortContext context)
    {
        float progress = (float)context.Progress;
        float eased = Ease(progress);
        float zoomProgress = segment.ZoomSteps > 1 ? Stepped(progress, segment.ZoomSteps) : eased;
        float zoom = context.Zoom ?? MathF.Exp(MathF.Log(segment.ZoomFrom) + (MathF.Log(segment.ZoomTo) - MathF.Log(segment.ZoomFrom)) * zoomProgress);

        var focus = new Vector2(context.FocusX + 0.5f, context.FocusY + 0.5f);
        var center = context.CameraTile ?? focus + segment.PanFrom + (segment.PanTo - segment.PanFrom) * eased;
        return (center + Drift(context.Seconds, segment.DriftPixels, zoom), zoom);
    }

    /// <summary>Náběh a doběh jízdy.</summary>
    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float smooth = t * t * (3f - 2f * t);
        return t + (smooth - t) * EaseAmount;
    }

    /// <summary>
    /// Přiblížení po krocích jako kolečkem: každý krok trvá kousek záběru
    /// a dojede (smoothstep), mezi kroky se obraz jen nepatrně hýbe.
    /// </summary>
    public static float Stepped(float t, int steps)
    {
        t = Math.Clamp(t, 0f, 1f);
        float scaled = t * steps;
        int step = Math.Min(steps - 1, (int)scaled);
        float local = scaled - step;

        // Krok jede první dvě třetiny svého času, pak obraz stojí (jen drift).
        float move = Math.Clamp(local / 0.66f, 0f, 1f);
        move = move * move * (3f - 2f * move);
        return (step + move) / steps;
    }

    /// <summary>
    /// Jemný drift ruky: součet pomalých sinusovek, v pixelech obrazovky
    /// (proto děleno přiblížením — z výšky stejně malý pohyb jako zblízka).
    /// </summary>
    public static Vector2 Drift(double seconds, float pixels, float zoom)
    {
        if (pixels <= 0f || zoom <= 0f)
        {
            return Vector2.Zero;
        }

        double t = seconds;
        float x = (float)(Math.Sin(2 * Math.PI * 0.071 * t + 1.3) * 0.6 + Math.Sin(2 * Math.PI * 0.173 * t + 0.4) * 0.4);
        float y = (float)(Math.Cos(2 * Math.PI * 0.059 * t + 2.1) * 0.6 + Math.Sin(2 * Math.PI * 0.149 * t + 3.3) * 0.4);
        float tiles = pixels / (zoom * BuildingGeometry.TileSize);
        return new Vector2(x, y) * tiles;
    }
}
