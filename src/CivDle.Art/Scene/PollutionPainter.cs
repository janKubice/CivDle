using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Závoj zamoření nad městem (převod MonoGame <c>PollutionRenderer</c>):
/// buňka dostane barvu nejhoršího druhu (vzduch šedý, voda zelenavá, půda
/// hnědá) a krytí podle závažnosti.
/// </summary>
public sealed class PollutionPainter
{
    private const int TileSize = 16;
    private const float MaxAlpha = 0.42f;
    private const float MinSeverity = 0.04f;

    /// <summary>Průměr skvrny oparu (× buňka) — přesah, aby se sousedé slili.</summary>
    private const float HazeSpread = 2.0f;

    /// <summary>
    /// Krytí středu skvrny proti dřívějšímu plnému čtverci: skvrna ubývá
    /// k okraji, takže střed musí být sytější, aby průměr zůstal podobný.
    /// </summary>
    private const float HazeBoost = 1.25f;

    private static readonly Rgba AirColor = new(70, 66, 62);
    private static readonly Rgba WaterColor = new(64, 96, 78);
    private static readonly Rgba SoilColor = new(104, 72, 44);

    private readonly GameContent _content;

    public PollutionPainter(GameContent content) => _content = content;

    /// <summary>Je co kreslit?</summary>
    public bool HasAny(Simulation simulation) =>
        _content.Gameplay.Pollution.IsEnabled && simulation.PollutionMap.DirtyCellCount > 0;

    public void Paint(Simulation simulation, RectI view, IQuadSink sink)
    {
        var config = _content.Gameplay.Pollution;
        const int cellPixels = PollutionGrid.CellTiles * TileSize;
        foreach (var (cellX, cellY, air, water, soil) in simulation.PollutionMap.Cells)
        {
            var rect = new RectI(cellX * cellPixels, cellY * cellPixels, cellPixels, cellPixels);
            if (!rect.Intersects(view))
            {
                continue;
            }

            var color = AirColor;
            double worst = air;
            if (water > worst)
            {
                worst = water;
                color = WaterColor;
            }

            if (soil > worst)
            {
                worst = soil;
                color = SoilColor;
            }

            float severity = (float)config.Severity(worst);
            if (severity >= MinSeverity)
            {
                // Měkká skvrna přes okraj buňky, ne čtverec: sousední buňky se
                // slijí do oparu. Plné čtverce dělaly nad velkoměstem a jeho
                // zálivem obdélník s ostrou hranou.
                float size = cellPixels * HazeSpread;
                float left = rect.X + cellPixels * 0.5f - size * 0.5f;
                float top = rect.Y + cellPixels * 0.5f - size * 0.5f;
                sink.Sprite(FxImages.LightId, left, top, size, size, color * Math.Min(1f, severity * MaxAlpha * HazeBoost));
            }
        }
    }
}
