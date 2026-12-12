using CivDle.Core.Content;
using CivDle.Core.World;
using CivDle.Core.WorldGen;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Pečení terénu do textury chunku. Textura s prstencem
/// (<see cref="TerrainChunkBaker.BakePadded"/>) slouží shaderu terénu, který
/// se při kreslení dívá na sousední dlaždice — vnitřek musí být přesně ten
/// samý chunk a prstenec přesně okraj sousedů, jinak by na švech chunků byla
/// vidět mřížka.
/// </summary>
public sealed class TerrainChunkBakerTests
{
    private const int Size = TerrainChunkBaker.ChunkTiles;
    private const int Padded = TerrainChunkBaker.PaddedChunkTiles;

    private static readonly GameContent Content =
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));

    [Fact]
    public void ThePaddedChunkHasTheSameTilesInside()
    {
        var (terrain, baker) = Setup();
        var plain = new Rgba[Size * Size];
        var padded = new Rgba[Padded * Padded];

        baker.Bake(terrain, null, 3, -2, SeasonGround.None, plain);
        baker.BakePadded(terrain, null, 3, -2, SeasonGround.None, padded);

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Assert.Equal(Opaque(plain[y * Size + x]), Opaque(padded[(y + 1) * Padded + x + 1]));
            }
        }
    }

    [Fact]
    public void TheRingIsTheEdgeOfTheNeighbouringChunks()
    {
        var (terrain, baker) = Setup();
        var padded = new Rgba[Padded * Padded];
        var left = new Rgba[Size * Size];
        var above = new Rgba[Size * Size];

        baker.BakePadded(terrain, null, 0, 0, SeasonGround.None, padded);
        baker.Bake(terrain, null, -1, 0, SeasonGround.None, left);
        baker.Bake(terrain, null, 0, -1, SeasonGround.None, above);

        for (int i = 0; i < Size; i++)
        {
            Assert.Equal(Opaque(left[i * Size + Size - 1]), Opaque(padded[(i + 1) * Padded]));
            Assert.Equal(Opaque(above[(Size - 1) * Size + i]), Opaque(padded[i + 1]));
        }
    }

    [Fact]
    public void WaterTilesCarryTheWaterMarkAndLandStaysOpaque()
    {
        var (terrain, baker) = Setup();
        var padded = new Rgba[Padded * Padded];
        int water = 0;
        int land = 0;

        // Víc chunků, ať je v testu jistě voda i souš.
        for (int chunk = -4; chunk <= 4; chunk++)
        {
            baker.BakePadded(terrain, null, chunk, chunk, SeasonGround.None, padded);
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    int worldX = chunk * Size + x;
                    int worldY = chunk * Size + y;
                    bool isWater = Content.Biomes[terrain.BiomeAt(worldX, worldY)].IsWater;
                    byte alpha = padded[(y + 1) * Padded + x + 1].A;
                    Assert.Equal(isWater ? TerrainChunkBaker.WaterAlpha : (byte)255, alpha);
                    if (isWater)
                    {
                        water++;
                    }
                    else
                    {
                        land++;
                    }
                }
            }
        }

        Assert.True(water > 0 && land > 0, $"Testovací svět potřebuje vodu i souš (voda {water}, souš {land}).");
    }

    /// <summary>Barva bez alfy — značka vody v alfě patří jen textuře s prstencem.</summary>
    /// <summary>
    /// Hrubý náhled (rychlé oddálení) kreslí bloky jedné barvy podle vzorku
    /// terénu a označí vodu stejně jako plné pečení — shader terénu na něm
    /// pozná vodu i během pár snímků, než dorazí plné pečení.
    /// </summary>
    [Fact]
    public void TheCoarsePreviewPaintsBlocksAndMarksWater()
    {
        var (terrain, baker) = Setup();
        var coarse = new Rgba[Padded * Padded];
        const int step = TerrainChunkBaker.CoarseStep;
        int water = 0;
        for (int chunk = -4; chunk <= 4; chunk++)
        {
            baker.BakeCoarsePadded(terrain, null, chunk, chunk, SeasonGround.None, coarse);
            for (int by = 0; by < Padded; by += step)
            {
                for (int bx = 0; bx < Padded; bx += step)
                {
                    var first = coarse[by * Padded + bx];
                    int sampleX = chunk * Size - 1 + bx + step / 2;
                    int sampleY = chunk * Size - 1 + by + step / 2;
                    bool isWater = Content.Biomes[terrain.BiomeAt(sampleX, sampleY)].IsWater;
                    Assert.Equal(isWater, first.A == TerrainChunkBaker.WaterAlpha);
                    water += isWater ? 1 : 0;
                    for (int y = by; y < Math.Min(Padded, by + step); y++)
                    {
                        for (int x = bx; x < Math.Min(Padded, bx + step); x++)
                        {
                            Assert.Equal(first, coarse[y * Padded + x]);
                        }
                    }
                }
            }
        }

        Assert.True(water > 0, "v testu musí být i voda");
    }

    private static Rgba Opaque(Rgba color) => new(color, 255);

    private static (ITerrain Terrain, TerrainChunkBaker Baker) Setup()
    {
        var preset = Content.WorldGen.Presets[Content.WorldGen.DefaultPresetIndex];
        return (new ProceduralTerrain(Content.Biomes, preset, 777001), new TerrainChunkBaker(Content.Biomes, 777001));
    }
}
