using System.IO;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Terrain;
using NUnit.Framework;
using UnityEngine;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Základy Unity strany světa: převod souřadnic, nahrání pixelů a terén po
    /// chuncích (docs/unity/04-roadmapa.md, F1).
    /// </summary>
    public sealed class WorldBasicsTests
    {
        [Test]
        public void TilesMapToUnityWithYFlipped()
        {
            // Dlaždice (3, 5) zabírá [3, 4] × [−6, −5].
            Assert.AreEqual(new Vector3(3f, -5f, 0f), TileSpace.TileCorner(3, 5));
            Assert.AreEqual(new Vector3(3.5f, -5.5f, 0f), TileSpace.TileCenter(3, 5));

            var pixels = new System.Numerics.Vector2(3.5f * TileSpace.PixelsPerTile, 5.5f * TileSpace.PixelsPerTile);
            Assert.AreEqual(TileSpace.TileCenter(3, 5), TileSpace.FromWorldPixels(pixels));
            Assert.AreEqual(new Vector2Int(3, 5), TileSpace.TileAtWorldPixels(pixels));
        }

        [Test]
        public void UploadFlipsRowsSoTheTopOfTheImageStaysOnTop()
        {
            // Obrázek 1×2: nahoře červená, dole modrá (kresba má řádky shora).
            var pixels = new[] { new Rgba(255, 0, 0), new Rgba(0, 0, 255) };
            var texture = RuntimeTextures.Create(1, 2, "test");
            try
            {
                RuntimeTextures.Upload(texture, pixels, 1, 2, new Color32[2]);

                // Unity ukládá řádky zdola: index 1 je horní řádek, index 0 spodní.
                var stored = texture.GetPixels32();
                Assert.AreEqual(new Color32(255, 0, 0, 255), stored[1]);
                Assert.AreEqual(new Color32(0, 0, 255, 255), stored[0]);
                Assert.AreEqual(FilterMode.Point, texture.filterMode);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void TerrainChunksCoverTheVisibleAreaAndStayWithinTheCap()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
            var terrain = new ProceduralTerrain(content.Biomes, preset, 42);
            var root = new GameObject("Terrain test").transform;
            var sync = new TerrainChunkSync(content.Biomes, 42, root, "Default");
            try
            {
                // 100×60 dlaždic → 4×2 až 5×3 chunky podle zarovnání.
                sync.Present(terrain, null, 0, SeasonGround.None, new RectInt(-10, -10, 100, 60));
                Assert.That(sync.ChunkCount, Is.InRange(8, 15));
                Assert.AreEqual(sync.ChunkCount, sync.BakeCount + sync.CoarseBakeCount, "každý nový chunk je hned vidět (naplno, nebo hrubě)");
                Assert.AreEqual(TerrainChunkSync.FullBakesPerFrame, sync.BakeCount, "naplno jen pár za snímek, zbytek hrubě");

                // Hrubé náhledy se během pár snímků dopečou naplno…
                for (int frame = 0; frame < 4; frame++)
                {
                    sync.Present(terrain, null, 0, SeasonGround.None, new RectInt(-10, -10, 100, 60));
                }

                Assert.AreEqual(sync.ChunkCount, sync.BakeCount, "všechny chunky nakonec naplno");

                // …a tentýž výřez pak už nic nepeče.
                int baked = sync.BakeCount;
                sync.Present(terrain, null, 0, SeasonGround.None, new RectInt(-10, -10, 100, 60));
                Assert.AreEqual(baked, sync.BakeCount);

                // Dva velké výřezy daleko od sebe: dohromady přes strop, takže
                // po druhém zůstane v paměti jen to, co je vidět teď.
                var first = new RectInt(0, 0, 32 * 18, 32 * 13);
                var second = new RectInt(5000, 5000, 32 * 18, 32 * 13);
                sync.Present(terrain, null, 0, SeasonGround.None, first);
                sync.Present(terrain, null, 0, SeasonGround.None, second);
                Assert.AreEqual(ChunksIn(second), sync.ChunkCount);
                Assert.That(ChunksIn(first) + ChunksIn(second), Is.GreaterThan(TerrainChunkSync.MaxChunks), "test musí přes strop opravdu přejít");
            }
            finally
            {
                sync.Dispose();
                Object.DestroyImmediate(root.gameObject);
            }
        }

        [Test]
        public void TheBakedChunkMatchesTheBakerPixelForPixel()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
            var terrain = new ProceduralTerrain(content.Biomes, preset, 7);
            var expected = new Rgba[TerrainChunkBaker.ChunkTiles * TerrainChunkBaker.ChunkTiles];
            new TerrainChunkBaker(content.Biomes, 7).Bake(terrain, null, 0, 0, SeasonGround.None, expected);

            var texture = RuntimeTextures.Create(TerrainChunkBaker.ChunkTiles, TerrainChunkBaker.ChunkTiles, "test");
            try
            {
                RuntimeTextures.Upload(texture, expected, TerrainChunkBaker.ChunkTiles, TerrainChunkBaker.ChunkTiles, new Color32[expected.Length]);
                var actual = texture.GetPixels32();
                int size = TerrainChunkBaker.ChunkTiles;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        var want = expected[y * size + x];
                        var got = actual[(size - 1 - y) * size + x];
                        Assert.AreEqual(new Color32(want.R, want.G, want.B, want.A), got, $"dlaždice ({x}, {y})");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        /// <summary>Kolik chunků výřez zasahuje (stejné zaokrouhlení jako synchronizace).</summary>
        private static int ChunksIn(RectInt tiles)
        {
            int size = TerrainChunkBaker.ChunkTiles;
            int columns = Mathf.FloorToInt(tiles.xMax / (float)size) - Mathf.FloorToInt(tiles.xMin / (float)size) + 1;
            int rows = Mathf.FloorToInt(tiles.yMax / (float)size) - Mathf.FloorToInt(tiles.yMin / (float)size) + 1;
            return columns * rows;
        }

        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
    }
}
