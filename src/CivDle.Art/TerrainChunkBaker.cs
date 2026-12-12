using CivDle.Core.Content;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art;

/// <summary>
/// Upeče jeden chunk nekonečného terénu do pixelů: 1 pixel = 1 dlaždice,
/// <see cref="ChunkTiles"/>×<see cref="ChunkTiles"/> dlaždic.
///
/// <para>Logika pečení z MonoGame verze (<c>TerrainRenderer</c>) beze změny —
/// barva biomu, ditherovaná hranice, pěna a hloubka vody, stínování sklonu,
/// skála na srázech, vzhled období. Unity si výsledek nahraje do textury
/// chunku a o cache, poolování a vyhazování se stará samo
/// (docs/unity/02-architektura.md §7.2).</para>
///
/// <para>Pečení je vzácné (jednou za život chunku), ale při odhalování mapy
/// jich přijde naráz několik desítek — proto si baker drží pracovní buffery
/// a za pečení nealokuje.</para>
/// </summary>
public sealed class TerrainChunkBaker
{
    /// <summary>Velikost chunku v dlaždicích (a tím i v pixelech textury).</summary>
    public const int ChunkTiles = 32;

    /// <summary>
    /// Strana textury z <see cref="BakePadded"/>: chunk a k němu prstenec
    /// sousedních dlaždic. Shader terénu se při kreslení dívá na sousedy
    /// (organické hranice), takže je musí mít v textuře i na švu chunků.
    /// </summary>
    public const int PaddedChunkTiles = ChunkTiles + 2;

    /// <summary>
    /// Alfa vodní dlaždice v <see cref="BakePadded"/>. Shader terénu podle ní
    /// pozná vodu: hladinu (hloubkový gradient) vyhladí, souš a pobřeží kreslí
    /// organicky. Alfu dál nepoužívá — kreslí neprůhledně.
    /// </summary>
    public const byte WaterAlpha = 254;

    /// <summary>
    /// O kolik dlaždic za okraj chunku se sahá. Vzhled dlaždice závisí na okolí
    /// (hranice biomu, pěna u břehu, hloubka vody); bez přesahu by u švu mezi
    /// chunky byla vidět mřížka chunků. O jednu víc než okno vody — kvůli
    /// prstenci v <see cref="BakePadded"/>.
    /// </summary>
    private const int BakePad = TerrainPainter.WaterWindowRadius + 1;

    private const int PaddedTiles = ChunkTiles + 2 * BakePad;

    /// <summary>Viz <c>TerrainRenderer.SteepnessGain</c> v MonoGame verzi — skála jen na opravdu prudkém svahu.</summary>
    private const float SteepnessGain = 26f;

    /// <summary>
    /// Zesílení sklonu na jas. Sousední dlaždice se liší o tisíciny (medián
    /// 0,008); bez zesílení by stínování nebylo vidět.
    /// </summary>
    private const float SlopeGain = 60f;

    private readonly BiomeRegistry _biomes;
    private readonly TerrainPainter _painter;
    private readonly byte[] _biomeScratch = new byte[PaddedTiles * PaddedTiles];
    private readonly float[] _elevationScratch = new float[PaddedTiles * PaddedTiles];
    private readonly byte[] _ring = new byte[9];

    public TerrainChunkBaker(BiomeRegistry biomes, long seed)
    {
        _biomes = biomes;
        _painter = new TerrainPainter(biomes, seed);
    }

    /// <summary>
    /// Upeče chunk (<paramref name="chunkX"/>, <paramref name="chunkY"/>) do
    /// <paramref name="output"/> (<see cref="ChunkTiles"/>² pixelů, po řádcích
    /// od levého horního rohu = od nejmenšího Y dlaždice).
    /// </summary>
    /// <param name="overrides">Dlaždice přepsané simulací (terraformace); <c>null</c> = holý terén.</param>
    /// <param name="season">Vzhled země podle období; výchozí = léto.</param>
    public void Bake(
        ITerrain terrain,
        IReadOnlyDictionary<long, byte>? overrides,
        int chunkX,
        int chunkY,
        SeasonGround season,
        Rgba[] output)
    {
        if (output.Length != ChunkTiles * ChunkTiles)
        {
            throw new ArgumentException($"Chunk má {ChunkTiles * ChunkTiles} pixelů.", nameof(output));
        }

        BakeTiles(terrain, overrides, chunkX, chunkY, season, output, ring: 0, markWater: false);
    }

    /// <summary>
    /// Totéž co <see cref="Bake"/>, jen s prstencem jedné sousední dlaždice
    /// kolem: <paramref name="output"/> má <see cref="PaddedChunkTiles"/>²
    /// pixelů a chunk sám leží v jeho středu (od pixelu 1, 1).
    /// </summary>
    public void BakePadded(
        ITerrain terrain,
        IReadOnlyDictionary<long, byte>? overrides,
        int chunkX,
        int chunkY,
        SeasonGround season,
        Rgba[] output)
    {
        if (output.Length != PaddedChunkTiles * PaddedChunkTiles)
        {
            throw new ArgumentException($"Chunk s prstencem má {PaddedChunkTiles * PaddedChunkTiles} pixelů.", nameof(output));
        }

        BakeTiles(terrain, overrides, chunkX, chunkY, season, output, ring: 1, markWater: true);
    }

    /// <summary>Upeče dlaždice chunku a <paramref name="ring"/> dlaždic kolem něj.</summary>
    /// <param name="markWater">Vodní dlaždice dostanou alfu <see cref="WaterAlpha"/> (pro shader terénu).</param>
    /// <summary>Strana bloku hrubého pečení v dlaždicích (jeden vzorek na blok).</summary>
    public const int CoarseStep = 4;

    /// <summary>
    /// Hrubý náhled chunku s prstencem (stejný formát jako
    /// <see cref="BakePadded"/>): jeden vzorek terénu na blok
    /// <see cref="CoarseStep"/>×<see cref="CoarseStep"/>, bez svahů a pobřeží.
    ///
    /// <para>Proč: při rychlém oddálení se najednou objeví stovky nových
    /// chunků. Plné pečení každého (přes tisíc vzorků šumu a malíř na každou
    /// dlaždici) v jednom snímku hru na desetiny sekundy zasekne. Hrubý
    /// náhled je zhruba dvacetkrát levnější, v obraze nezůstane díra a plné
    /// pečení dorazí postupně (nejbližší napřed). Z dálky rozdíl skoro není
    /// vidět — dlaždice je tam pár pixelů.</para>
    /// </summary>
    public void BakeCoarsePadded(
        ITerrain terrain,
        IReadOnlyDictionary<long, byte>? overrides,
        int chunkX,
        int chunkY,
        SeasonGround season,
        Rgba[] output)
    {
        if (output.Length != PaddedChunkTiles * PaddedChunkTiles)
        {
            throw new ArgumentException($"Chunk s prstencem má {PaddedChunkTiles * PaddedChunkTiles} pixelů.", nameof(output));
        }

        int baseX = chunkX * ChunkTiles - 1;
        int baseY = chunkY * ChunkTiles - 1;
        const int side = PaddedChunkTiles;
        const int full = (2 * TerrainPainter.WaterWindowRadius + 1) * (2 * TerrainPainter.WaterWindowRadius + 1);
        for (int by = 0; by < side; by += CoarseStep)
        {
            for (int bx = 0; bx < side; bx += CoarseStep)
            {
                int sx = baseX + bx + CoarseStep / 2;
                int sy = baseY + by + CoarseStep / 2;
                byte biome = terrain.BiomeAt(sx, sy);
                if (overrides is not null && overrides.TryGetValue(TileKey.Pack(sx, sy), out byte overridden))
                {
                    biome = overridden;
                }

                for (int i = 0; i < _ring.Length; i++)
                {
                    _ring[i] = biome;
                }

                bool water = _biomes[biome].IsWater;
                var color = _painter.Tile(sx, sy, _ring, water ? full : 0, 0f, 0f, season);
                if (water)
                {
                    color = new Rgba(color, (int)WaterAlpha);
                }

                int maxY = Math.Min(side, by + CoarseStep);
                int maxX = Math.Min(side, bx + CoarseStep);
                for (int y = by; y < maxY; y++)
                {
                    for (int x = bx; x < maxX; x++)
                    {
                        output[y * side + x] = color;
                    }
                }
            }
        }
    }

    private void BakeTiles(
        ITerrain terrain,
        IReadOnlyDictionary<long, byte>? overrides,
        int chunkX,
        int chunkY,
        SeasonGround season,
        Rgba[] output,
        int ring,
        bool markWater)
    {
        int baseX = chunkX * ChunkTiles;
        int baseY = chunkY * ChunkTiles;
        int side = ChunkTiles + 2 * ring;

        // Nejdřív celé okolí i s přesahem: sáhnout na terén jednou za dlaždici
        // je levnější než pro každou dlaždici znovu na devět sousedů.
        SampleWithPadding(terrain, overrides, baseX, baseY);

        for (int oy = 0; oy < side; oy++)
        {
            for (int ox = 0; ox < side; ox++)
            {
                int tx = ox - ring;
                int ty = oy - ring;
                int px = tx + BakePad;
                int py = ty + BakePad;
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        _ring[(dy + 1) * 3 + dx + 1] = _biomeScratch[(py + dy) * PaddedTiles + px + dx];
                    }
                }

                var color = _painter.Tile(
                    baseX + tx, baseY + ty, _ring, CountWater(px, py),
                    SlopeShade(px, py), Steepness(px, py), season);
                if (markWater && _biomes[_ring[4]].IsWater)
                {
                    color = new Rgba(color, (int)WaterAlpha);
                }

                output[oy * side + ox] = color;
            }
        }
    }

    /// <summary>Přepis simulace má přednost před vygenerovaným terénem.</summary>
    private void SampleWithPadding(ITerrain terrain, IReadOnlyDictionary<long, byte>? overrides, int baseX, int baseY)
    {
        for (int y = 0; y < PaddedTiles; y++)
        {
            int worldY = baseY + y - BakePad;
            for (int x = 0; x < PaddedTiles; x++)
            {
                int worldX = baseX + x - BakePad;
                byte biomeIndex = terrain.BiomeAt(worldX, worldY);
                if (overrides is not null && overrides.TryGetValue(TileKey.Pack(worldX, worldY), out byte overridden))
                {
                    biomeIndex = overridden;
                }

                _biomeScratch[y * PaddedTiles + x] = biomeIndex;
                _elevationScratch[y * PaddedTiles + x] = terrain.ElevationAt(worldX, worldY);
            }
        }
    }

    /// <summary>Stínování sklonu ke slunci (−1 stín … +1 přisvícení); světlo zleva shora jako stíny budov.</summary>
    private float SlopeShade(int px, int py)
    {
        int row = py * PaddedTiles + px;
        float dzdx = (_elevationScratch[row + 1] - _elevationScratch[row - 1]) * 0.5f;
        float dzdy = (_elevationScratch[row + PaddedTiles] - _elevationScratch[row - PaddedTiles]) * 0.5f;
        float toward = -(dzdx * SceneLight.DirectionX + dzdy * SceneLight.DirectionY);
        return Math.Clamp(toward * SlopeGain, -1f, 1f);
    }

    /// <summary>Strmost bez ohledu na světovou stranu (0 rovina … 1 sráz) — rozhoduje o odkryté skále.</summary>
    private float Steepness(int px, int py)
    {
        int row = py * PaddedTiles + px;
        float dzdx = (_elevationScratch[row + 1] - _elevationScratch[row - 1]) * 0.5f;
        float dzdy = (_elevationScratch[row + PaddedTiles] - _elevationScratch[row - PaddedTiles]) * 0.5f;
        return Math.Clamp(MathF.Sqrt(dzdx * dzdx + dzdy * dzdy) * SteepnessGain, 0f, 1f);
    }

    /// <summary>Kolik vody je v okně kolem dlaždice — z toho hloubka (zátoka mělká, moře tmavé).</summary>
    private int CountWater(int px, int py)
    {
        const int radius = TerrainPainter.WaterWindowRadius;
        int count = 0;
        for (int dy = -radius; dy <= radius; dy++)
        {
            int row = (py + dy) * PaddedTiles;
            for (int dx = -radius; dx <= radius; dx++)
            {
                if (_biomes[_biomeScratch[row + px + dx]].IsWater)
                {
                    count++;
                }
            }
        }

        return count;
    }
}
