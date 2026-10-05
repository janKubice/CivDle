using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Tvář čtvrtí na zemi (převod kreslicí části MonoGame <c>DistrictRenderer</c>):
/// průsvitná plocha v barvě druhu čtvrti s obrysem a zblízka drobné rekvizity
/// (lavičky, lucerny…) na volných dlaždicích podle hashe. Z dálky je plocha
/// sytější, ať jsou čtvrti čitelné i nad agregátním pohledem.
///
/// <para>Popisky čtvrtí kreslí synchronizace popisků (obrazovka), ne tady.</para>
/// </summary>
public sealed class DistrictPainter
{
    /// <summary>Od tohohle přiblížení (× detail) se kreslí rekvizity.</summary>
    public const float MinPropZoom = 0.9f;

    /// <summary>Od tohohle přiblížení (× detail) se kreslí popisky čtvrtí.</summary>
    public const float MinLabelZoom = 0.5f;

    private const int TileSize = 16;
    private const float FillAlpha = 0.13f;
    private const float FarFillAlpha = 0.42f;
    private const int Border = 2;

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;

    public DistrictPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
    }

    /// <summary>Krytí plochy podle přiblížení: zblízka jemná, z dálky sytější.</summary>
    public static float FillFor(float zoom)
    {
        const float near = 1.0f;
        float t = Math.Clamp((near - zoom) / (near - WorldLod.AggregateZoom), 0f, 1f);
        return FillAlpha + (FarFillAlpha - FillAlpha) * t;
    }

    /// <summary>Obdélník čtvrti ve world pixelech.</summary>
    public static RectI PixelBounds(in District district) => new(
        district.MinX * TileSize,
        district.MinY * TileSize,
        (district.MaxX - district.MinX + 1) * TileSize,
        (district.MaxY - district.MinY + 1) * TileSize);

    public void Paint(Simulation simulation, RectI view, float zoom, IQuadSink sink)
    {
        var districts = simulation.Districts;
        float fill = FillFor(zoom);
        bool props = zoom >= DetailLevel.Scale(MinPropZoom);
        for (int i = 0; i < districts.Count; i++)
        {
            var district = districts[i];
            var bounds = PixelBounds(district);
            if (bounds.Right < view.X || bounds.X > view.Right || bounds.Bottom < view.Y || bounds.Y > view.Bottom)
            {
                continue;
            }

            var type = _content.Districts.Types[district.TypeIndex];
            var color = type.MapColor.ToRgba();
            sink.Fill(bounds, color * fill);
            OverlayEdges.Frame(bounds, Border, color * 0.5f, sink);
            if (props)
            {
                PaintProps(simulation, type, district, view, sink);
            }
        }
    }

    private void PaintProps(Simulation simulation, DistrictTypeDef type, District district, RectI view, IQuadSink sink)
    {
        if (!type.HasProps || _sprites.Get(type.Prop!) is null)
        {
            return;
        }

        int fromX = Math.Max(district.MinX, FloorDiv(view.X, TileSize));
        int toX = Math.Min(district.MaxX, FloorDiv(view.Right, TileSize));
        int fromY = Math.Max(district.MinY, FloorDiv(view.Y, TileSize));
        int toY = Math.Min(district.MaxY, FloorDiv(view.Bottom, TileSize));
        for (int ty = fromY; ty <= toY; ty++)
        {
            for (int tx = fromX; tx <= toX; tx++)
            {
                uint hash = Hash(tx, ty, district.TypeIndex);
                if ((hash & 0xFFFF) / 65535f >= type.PropDensity)
                {
                    continue;
                }

                if (simulation.IsOccupied(tx, ty) || simulation.HasRoadAt(tx, ty))
                {
                    continue;
                }

                const int size = TileSize - 2;
                int offsetX = (int)((hash >> 16) % 5) - 2;
                int offsetY = (int)((hash >> 20) % 5) - 2;
                sink.Sprite(type.Prop!, tx * TileSize + offsetX, ty * TileSize + offsetY, size, size, Rgba.White);
            }
        }
    }

    private static uint Hash(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
