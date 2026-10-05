using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Biomové dekorace — kytky, keře, drobnosti (převod MonoGame
/// <c>DecorationRenderer</c>, living-map.md: anti-repetice).
///
/// <para>Nic se neukládá: výskyt, pozice, barva i velikost jdou z hashe
/// dlaždice a seedu, takže stejný svět vypadá vždy stejně. Příroda roste
/// v trsech — hustotu násobí plynulé „oko shluků" na hrubší mřížce.</para>
///
/// <para>Na zastavěné dlaždici, silnici ani v cizím městě neroste nic.</para>
///
/// <para>Kymácení ve větru (<see cref="AmbientWind"/>) přijde s animacemi
/// porostu (F4); do té doby se rostliny kreslí rovně.</para>
/// </summary>
public sealed class DecorationPainter
{
    private const int TileSize = 16;

    /// <summary>Jak velká jsou oka shluků v dlaždicích.</summary>
    private const int ClumpCell = 7;

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;
    private readonly long _seed;

    /// <summary>Předpočítané indexy dekorací pro každý biom — vnitřní smyčka jen prochází pole.</summary>
    private readonly int[][] _decorationsByBiome;

    public DecorationPainter(GameContent content, long seed, SpriteCatalog sprites)
    {
        _content = content;
        _seed = seed;
        _sprites = sprites;

        _decorationsByBiome = new int[content.Biomes.Count][];
        for (int biome = 0; biome < content.Biomes.Count; biome++)
        {
            var list = new List<int>();
            for (int i = 0; i < content.Decorations.Count; i++)
            {
                if (content.Decorations[i].BiomeMask[biome])
                {
                    list.Add(i);
                }
            }

            _decorationsByBiome[biome] = list.ToArray();
        }
    }

    /// <summary>Kreslí se dekorace při tomhle přiblížení? Z dálky jsou pod pixel.</summary>
    public bool IsVisible(float zoom) => zoom >= DetailLevel.Decorations && _content.Decorations.Count > 0;

    /// <summary>Dekorace ve čtverci dlaždic.</summary>
    /// <param name="occupancy">Co na dlaždicích stojí; <c>null</c> = nic (náhled krajiny).</param>
    public void Paint(ITerrain terrain, Simulation? occupancy, int minTileX, int minTileY, int tiles, IQuadSink sink)
    {
        for (int y = minTileY; y < minTileY + tiles; y++)
        {
            for (int x = minTileX; x < minTileX + tiles; x++)
            {
                if (occupancy is not null
                    && (occupancy.IsOccupied(x, y) || occupancy.HasRoadAt(x, y) || occupancy.IsNpcOccupied(x, y)))
                {
                    continue;
                }

                var defs = _decorationsByBiome[terrain.BiomeAt(x, y)];
                for (int d = 0; d < defs.Length; d++)
                {
                    PaintOne(x, y, defs[d], sink);
                }
            }
        }
    }

    private void PaintOne(int x, int y, int defIndex, IQuadSink sink)
    {
        var def = _content.Decorations[defIndex];
        ulong hash = Hash(x, y, defIndex);

        // Spodních 24 bitů rozhoduje o výskytu, zbytek o vzhledu.
        if ((hash & 0xFFFFFF) / (float)0x1000000 >= def.Density * Clump(x, y, defIndex))
        {
            return;
        }

        int size = def.MinSize + (int)((hash >> 24) % (ulong)(def.MaxSize - def.MinSize + 1));
        var color = def.Colors[(int)((hash >> 32) % (ulong)def.Colors.Count)];
        int offsetX = (int)((hash >> 40) % (ulong)Math.Max(1, TileSize - size));
        int offsetY = (int)((hash >> 50) % (ulong)Math.Max(1, TileSize - size));

        // Obrázek, pokud ho data mají; čtvereček je záloha.
        if (def.HasSprite && _sprites.Get(def.Sprite!) is { } sprite)
        {
            // Sprite sedí patou na místě z hashe, zvětšení je z dat.
            int drawn = size * def.Scale;
            int targetX = x * TileSize + offsetX - drawn / 3;
            int targetY = y * TileSize + offsetY - drawn + size;
            var tint = SpriteTint(color);

            if (def.SwaysInWind)
            {
                // MonoGame kreslil kymácivý porost od paty se stejnoměrným
                // měřítkem (šířka cíle / šířka spritu); bez úhlu je to tenhle obdélník.
                float scale = drawn / (float)sprite.Width;
                float height = sprite.Height * scale;
                sink.Sprite(def.Sprite!, targetX, targetY + drawn - height, drawn, height, tint);
                return;
            }

            sink.Sprite(def.Sprite!, targetX, targetY, drawn, drawn, tint);
            return;
        }

        sink.Fill(new RectI(x * TileSize + offsetX, y * TileSize + offsetY, size, size), color.ToRgba());
    }

    /// <summary>Jak moc se na tomhle místě drobnostem daří (0 = holo, ~1,8 = houští).</summary>
    private float Clump(int x, int y, int decoration)
    {
        int cx = (int)MathF.Floor(x / (float)ClumpCell);
        int cy = (int)MathF.Floor(y / (float)ClumpCell);
        float fx = Smooth((x - cx * ClumpCell) / (float)ClumpCell);
        float fy = Smooth((y - cy * ClumpCell) / (float)ClumpCell);

        float a = Corner(cx, cy, decoration);
        float b = Corner(cx + 1, cy, decoration);
        float c = Corner(cx, cy + 1, decoration);
        float d = Corner(cx + 1, cy + 1, decoration);

        float value = MathUtil.Lerp(MathUtil.Lerp(a, b, fx), MathUtil.Lerp(c, d, fx), fy);
        return value * 1.8f;
    }

    private float Corner(int cx, int cy, int decoration) =>
        (Hash(cx * 7919, cy * 104729, decoration) & 0xFFFF) / 65535f;

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    /// <summary>
    /// Barva z dat jako nádech spritu: odstín z dat, jas spritu. Tint se
    /// násobí a barvy v datech jsou tmavé (výsledná barva čtverečku), takže
    /// se roztáhnou tak, aby nejsilnější složka byla na maximu.
    /// </summary>
    public static Rgba SpriteTint(RgbColor rgb)
    {
        int peak = Math.Max(rgb.R, Math.Max(rgb.G, rgb.B));
        if (peak == 0)
        {
            return Rgba.White; // černá v datech není přání, aby sprite zmizel
        }

        float boost = 255f / peak;
        return new Rgba(
            (int)MathF.Min(255f, rgb.R * boost),
            (int)MathF.Min(255f, rgb.G * boost),
            (int)MathF.Min(255f, rgb.B * boost));
    }

    private ulong Hash(int x, int y, int defIndex)
    {
        ulong h = unchecked((ulong)_seed);
        h ^= (uint)x * 0x9E3779B97F4A7C15UL;
        h ^= (uint)y * 0xBF58476D1CE4E5B9UL;
        h ^= ((ulong)defIndex + 1) * 0x94D049BB133111EBUL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        return h ^ (h >> 31);
    }
}
