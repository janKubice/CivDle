using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Zóny jako průsvitná plocha s obrysem na zemi, pod budovami (převod MonoGame
/// <c>ZoneRenderer</c>). Náhled tažené zóny je sytější, ať je vidět, kam padne.
/// </summary>
public sealed class ZonePainter
{
    private const int TileSize = 16;
    private const float FillAlpha = 0.18f;
    private const int Border = 2;

    private readonly GameContent _content;

    public ZonePainter(GameContent content) => _content = content;

    /// <summary>Zóny simulace v pixelovém výřezu.</summary>
    public void Paint(Simulation simulation, RectI view, IQuadSink sink)
    {
        var zones = simulation.Zones;
        for (int i = 0; i < zones.Count; i++)
        {
            var zone = zones[i];
            PaintRect(zone.X, zone.Y, zone.Width, zone.Height, _content.ZoneTypes[zone.TypeIndex].MapColor.ToRgba(), view, preview: false, sink);
        }
    }

    /// <summary>Náhled zóny, kterou hráč táhne.</summary>
    public void PaintPreview(int typeIndex, int x, int y, int width, int height, RectI view, IQuadSink sink)
    {
        if (typeIndex < 0 || typeIndex >= _content.ZoneTypes.Count || width <= 0 || height <= 0)
        {
            return;
        }

        PaintRect(x, y, width, height, _content.ZoneTypes[typeIndex].MapColor.ToRgba(), view, preview: true, sink);
    }

    private static void PaintRect(int tileX, int tileY, int width, int height, Rgba color, RectI view, bool preview, IQuadSink sink)
    {
        var rect = new RectI(tileX * TileSize, tileY * TileSize, width * TileSize, height * TileSize);
        if (!rect.Intersects(view))
        {
            return;
        }

        sink.Fill(rect, color * (preview ? FillAlpha * 1.6f : FillAlpha));
        OverlayEdges.Frame(rect, Border, color * (preview ? 1.0f : 0.75f), sink);
    }
}

/// <summary>Obrys obdélníku čtyřmi pruhy — společné pro překryvy.</summary>
internal static class OverlayEdges
{
    public static void Frame(RectI rect, int border, Rgba color, IQuadSink sink)
    {
        sink.Fill(new RectI(rect.X, rect.Y, rect.Width, border), color);
        sink.Fill(new RectI(rect.X, rect.Bottom - border, rect.Width, border), color);
        sink.Fill(new RectI(rect.X, rect.Y, border, rect.Height), color);
        sink.Fill(new RectI(rect.Right - border, rect.Y, border, rect.Height), color);
    }
}
