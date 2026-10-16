using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Přírodní landmarky — vrak lodi, monolit, prastarý strom (převod MonoGame
/// <c>LandmarkRenderer</c>). Sprite z dat, jinak barevný čtverec; sbíratelný
/// landmark má teplý nádech nebo světlý prstenec („klikni na mě").
///
/// <para>Sprite je vycentrovaný <b>na</b> dlaždici, ne od jejího rohu — landmark
/// je v simulaci na jedné dlaždici a dvoupolní kresba od rohu seděla vedle
/// místa, na které se dá kliknout.</para>
/// </summary>
public sealed class LandmarkPainter
{
    /// <summary>Pod tímhle přiblížením (× detail) se landmarky nekreslí.</summary>
    public const float MinZoom = 0.75f;

    private const int TileSize = 16;
    private const string ShadowId = "fx.shadow";

    private static readonly Rgba Halo = new(255, 245, 200);
    private static readonly Rgba Warm = new(255, 245, 210);

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;

    // Klíč spritu podle indexu landmarku. LandmarkDef.SpriteKey skládá řetězec
    // při každém čtení — chunk se tak přepékal s alokací za každý landmark.
    private readonly string?[] _spriteKeys;

    public LandmarkPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
        _spriteKeys = new string?[content.Landmarks.Count];
        for (int i = 0; i < _spriteKeys.Length; i++)
        {
            _spriteKeys[i] = content.Landmarks[i].SpriteKey;
        }
    }

    /// <summary>Má svět vůbec landmarky?</summary>
    public bool HasAny => _content.Landmarks.Count > 0;

    /// <summary>Landmarky ve čtverci dlaždic.</summary>
    public void Paint(Simulation simulation, int minTileX, int minTileY, int tiles, IQuadSink sink)
    {
        for (int tileY = minTileY; tileY < minTileY + tiles; tileY++)
        {
            for (int tileX = minTileX; tileX < minTileX + tiles; tileX++)
            {
                int index = simulation.LandmarkAt(tileX, tileY);
                if (index < 0)
                {
                    continue;
                }

                var def = _content.Landmarks[index];
                if (_spriteKeys[index] is { } key && _sprites.Get(key) is not null)
                {
                    PaintSprite(key, def, tileX, tileY, sink);
                    continue;
                }

                int size = Math.Min(def.Size, TileSize);
                int offset = (TileSize - size) / 2;
                int x = tileX * TileSize + offset;
                int y = tileY * TileSize + offset;
                if (def.IsHarvestable)
                {
                    sink.Fill(new RectI(x - 2, y - 2, size + 4, size + 4), Halo * 0.35f);
                }

                sink.Fill(new RectI(x, y, size, size), def.MapColor.ToRgba());
            }
        }
    }

    private void PaintSprite(string key, LandmarkDef def, int tileX, int tileY, IQuadSink sink)
    {
        int span = def.Footprint * TileSize;
        int offset = (span - TileSize) / 2;
        var bounds = new RectI(tileX * TileSize - offset, tileY * TileSize - offset, span, span);

        if (_sprites.Get(ShadowId) is not null)
        {
            float width = span * 0.7f;
            float height = span * 0.24f;
            float centerX = bounds.X + span * 0.5f;
            float centerY = bounds.Bottom - span * 0.12f;
            sink.Sprite(ShadowId, centerX - width * 0.5f, centerY - height * 0.5f, width, height, Rgba.White * 0.6f);
        }

        sink.Sprite(key, bounds.X, bounds.Y, bounds.Width, bounds.Height, def.IsHarvestable ? Warm : Rgba.White);
    }
}
