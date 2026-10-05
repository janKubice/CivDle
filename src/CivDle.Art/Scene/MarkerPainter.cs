using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Značky, které na hráče čekají a hýbou se, takže se kreslí každý snímek:
/// zvláštní místa pro výpravy (MonoGame <c>PoiRenderer</c>) a nálezy na zemi
/// (<c>DiscoveryRenderer</c>).
///
/// <para>Zvláštní místo má kresbu podle druhu (zasypaná ruina, meteorit…)
/// a kolem ní pulzuje obecná značka; cíl běžící výpravy zůstane vidět.
/// Zastavěné místo se nekreslí.</para>
/// </summary>
public sealed class MarkerPainter
{
    private const int TileSize = 16;
    private const string AnomalyId = "fx.anomaly";
    private const string GoldenId = "fx.golden";

    private static readonly Rgba Idle = new(214, 178, 255);
    private static readonly Rgba Target = new(255, 226, 150);
    private static readonly Rgba DiscoveryTint = new(120, 220, 255);

    private readonly SpriteCatalog _sprites;
    private readonly string?[] _poiSprites;
    private readonly List<PointOfInterest> _visible = new();

    public MarkerPainter(GameContent content, SpriteCatalog sprites)
    {
        _sprites = sprites;
        var kinds = content.PointsOfInterest.Kinds;
        _poiSprites = new string?[kinds.Count];
        for (int i = 0; i < kinds.Count; i++)
        {
            string id = $"poi.{kinds[i].Id}";
            _poiSprites[i] = sprites.Get(id) is null ? null : id;
        }
    }

    /// <summary>Zvláštní místa ve výřezu dlaždic; <paramref name="time"/> pohání pulz.</summary>
    public void PaintPointsOfInterest(Simulation simulation, int minTileX, int minTileY, int maxTileX, int maxTileY, float time, IQuadSink sink)
    {
        simulation.PointsOfInterest.InRange(minTileX, minTileY, maxTileX, maxTileY, _visible);
        if (_visible.Count == 0 && !simulation.ExpeditionRunning)
        {
            return;
        }

        float glow = 0.55f + (0.45f * MathF.Sin(time * 2.4f));
        for (int i = 0; i < _visible.Count; i++)
        {
            var poi = _visible[i];
            if (simulation.IsOccupied(poi.X, poi.Y) || simulation.HasRoadAt(poi.X, poi.Y))
            {
                continue;
            }

            Mark(poi.X, poi.Y, Idle * (glow * 0.5f), sink);
            if (poi.KindIndex >= 0 && poi.KindIndex < _poiSprites.Length && _poiSprites[poi.KindIndex] is { } kind)
            {
                const int size = TileSize * 2;
                sink.Sprite(kind, poi.X * TileSize + TileSize / 2 - size / 2, poi.Y * TileSize + TileSize - size, size, size, Rgba.White);
            }
        }

        if (simulation.ExpeditionRunning)
        {
            var target = simulation.ExpeditionTarget;
            Mark(target.X, target.Y, Target, sink);
        }
    }

    /// <summary>Nálezy (zlaté jiskry) ve výřezu, které se pohupují.</summary>
    public void PaintDiscoveries(Simulation simulation, int minTileX, int minTileY, int maxTileX, int maxTileY, float time, IQuadSink sink)
    {
        var sprite = _sprites.Get(GoldenId);
        if (sprite is null)
        {
            return;
        }

        float bob = MathF.Sin(time * 3f) * 3f;
        const float size = TileSize * 1.15f;
        float height = sprite.Height * (size / sprite.Width);
        for (int y = minTileY; y <= maxTileY; y++)
        {
            for (int x = minTileX; x <= maxTileX; x++)
            {
                if (!simulation.IsDiscoveryTile(x, y) || simulation.IsDiscoveryClaimed(x, y))
                {
                    continue;
                }

                float centerX = (x + 0.5f) * TileSize;
                float centerY = (y + 0.5f) * TileSize + bob;
                sink.Sprite(GoldenId, centerX - size * 0.5f, centerY - height * 0.5f, size, height, DiscoveryTint);
            }
        }
    }

    /// <summary>Kreslí se nálezy při tomhle přiblížení?</summary>
    public static bool ShowsDiscoveries(float zoom) => zoom >= DetailLevel.Creatures;

    private void Mark(int tileX, int tileY, Rgba color, IQuadSink sink)
    {
        var bounds = new RectI(tileX * TileSize, tileY * TileSize, TileSize, TileSize);
        if (_sprites.Get(AnomalyId) is not null)
        {
            sink.Sprite(AnomalyId, bounds.X, bounds.Y, bounds.Width, bounds.Height, color);
            return;
        }

        sink.Fill(bounds, color);
    }
}
