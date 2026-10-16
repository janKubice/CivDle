using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Návštěva UFO (převod MonoGame <c>UfoRenderer</c>): talíř se pohupuje nad
/// cílovou dlaždicí, paprsek ke světlu míří dolů, světla po obvodu blikají.
/// Kdy a kam letí, rozhoduje simulace (<c>Simulation.IsUfoVisible</c>);
/// tady je jen kresba.
///
/// <para><b>Paprsek</b> je světlo — MonoGame ho kreslil nepředvynásobenou
/// barvou, takže se k obrazu ve skutečnosti přičítal. Tady jde rovnou do
/// aditivní vrstvy (<paramref name="glow"/> v <see cref="Paint"/>).</para>
/// </summary>
public static class UfoPainter
{
    /// <summary>Jak vysoko nad zemí talíř visí (dlaždice).</summary>
    public const float HoverTiles = 2.2f;

    private static readonly Rgba HullColor = new(150, 160, 185);
    private static readonly Rgba DomeColor = new(120, 235, 255);
    private static readonly Rgba BeamColor = new(120, 235, 255);
    private static readonly Rgba LightColor = new(255, 120, 90);

    private const float TileSize = BuildingGeometry.TileSize;

    /// <summary>Talíř do <paramref name="sink"/>, paprsek do <paramref name="glow"/> (aditivní).</summary>
    /// <param name="time">Čas pohupování a blikání (s).</param>
    /// <returns>Je UFO vidět?</returns>
    public static bool Paint(Simulation simulation, float time, IQuadSink sink, IQuadSink glow)
    {
        if (!simulation.IsUfoVisible)
        {
            return false;
        }

        var (tileX, tileY) = simulation.UfoTarget;
        float centerX = (tileX + 0.5f) * TileSize;
        float groundY = (tileY + 0.5f) * TileSize;

        // Pohupování: talíř nikdy nestojí, jinak vypadá jako nalepený sprite.
        float centerY = groundY - HoverTiles * TileSize + MathF.Sin(time * 2.1f) * TileSize * 0.18f;

        // Paprsek: kužel z obdélníků, nejsvětlejší nahoře. Aditivní příjemce
        // přičte rgb × a, proto odmocnina — přičte se barva × doznění jako v MonoGame.
        const int beamSteps = 6;
        float stepHeight = (groundY - centerY) / beamSteps + 1f;
        for (int i = 0; i < beamSteps; i++)
        {
            float t = i / (float)beamSteps;
            float width = TileSize * (0.6f + t * 1.4f);
            float y = centerY + (groundY - centerY) * t;
            glow.Fill(new RectI((int)(centerX - width / 2f), (int)y, (int)width, (int)stepHeight), BeamColor * MathF.Sqrt(1f - t * 0.6f));
        }

        // Trup: dvě zploštělá tělesa nad sebou.
        float hullWidth = TileSize * 2.2f;
        float hullHeight = TileSize * 0.45f;
        sink.Fill(new RectI((int)(centerX - hullWidth / 2f), (int)(centerY - hullHeight / 2f), (int)hullWidth, (int)hullHeight), HullColor);
        sink.Fill(new RectI((int)(centerX - hullWidth * 0.32f), (int)(centerY - hullHeight * 1.4f), (int)(hullWidth * 0.64f), (int)hullHeight), DomeColor);

        // Blikající světla po obvodu — pulz odlišuje talíř od kusu terénu.
        float blink = 0.5f + 0.5f * MathF.Sin(time * 6f);
        int lightSize = Math.Max(2, (int)(TileSize * 0.16f));
        for (int i = -1; i <= 1; i++)
        {
            sink.Fill(
                new RectI((int)(centerX + i * hullWidth * 0.3f - lightSize / 2f), (int)(centerY + hullHeight * 0.1f), lightSize, lightSize),
                Rgba.Lerp(LightColor, Rgba.White, blink));
        }

        return true;
    }
}

/// <summary>
/// Klády plující po řece od splavu (převod MonoGame <c>RaftRenderer</c>).
/// Kde jsou, drží simulace (<c>Simulation.Rafts</c>); čte se po slotech bez
/// alokace. Jen zblízka.
/// </summary>
public static class RaftPainter
{
    private static readonly Rgba LogColor = new(146, 112, 68);

    private const int TileSize = BuildingGeometry.TileSize;

    /// <returns>Kolik klád se nakreslilo.</returns>
    public static int Paint(Simulation simulation, RectI view, float zoom, bool hasSprite, IQuadSink sink)
    {
        var rafts = simulation.Rafts;
        if (zoom < DetailLevel.Creatures)
        {
            return 0;
        }

        int painted = 0;
        for (int slot = 0; slot < rafts.SlotCount; slot++)
        {
            if (!rafts.TryLogAt(slot, out int x, out int y))
            {
                continue;
            }

            var bounds = new RectI(x * TileSize, y * TileSize, TileSize, TileSize);
            if (bounds.Right < view.Left || bounds.Left > view.Right || bounds.Bottom < view.Top || bounds.Top > view.Bottom)
            {
                continue;
            }

            if (hasSprite)
            {
                sink.Sprite("fx.log", bounds.X, bounds.Y, TileSize, TileSize, Rgba.White);
            }
            else
            {
                sink.Fill(bounds, LogColor);
            }

            painted++;
        }

        return painted;
    }
}
