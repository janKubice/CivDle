using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Zpevněná zem pod městem — měkké skvrny dlažby podle hustoty zpevňující
/// zástavby (převod MonoGame <c>UrbanGroundRenderer</c>), ať zeleň zbude
/// jen v parcích a město nestojí na louce.
///
/// <para>Hustota se počítá po buňkách 4×4 dlaždice z <c>paving</c> budov
/// v datech; přepočet běží nejvýš jednou za <see cref="RebuildSeconds"/>
/// nebo při změně počtu budov. Skvrny přetékají přes okraj buňky, takže se
/// slijí do plochy bez šachovnice.</para>
/// </summary>
public sealed class UrbanGroundPainter
{
    /// <summary>Strana buňky v dlaždicích.</summary>
    public const int CellTiles = 4;

    /// <summary>Nejdelší pauza mezi přepočty hustoty.</summary>
    public const double RebuildSeconds = 2.0;

    private const int TileSize = 16;
    private const float FullCoverage = CellTiles * CellTiles * 0.3f;
    /// <summary>
    /// Nejvyšší krytí dlažby. Dřív 0,9: ve dne pak husté čtvrti stály
    /// v šedém oparu a ze snímku nebylo poznat, jestli je mlha, nebo smog.
    /// </summary>
    private const float MaxAlpha = 0.6f;
    private const float MinAlpha = 0.04f;
    private const string BlobId = SoftShadowImage.Id;

    /// <summary>Ušlapaná zem a dlažba — teplá hlína, ne šedý beton (ten by z výšky vypadal jako opar).</summary>
    private static readonly Rgba PavementColor = new(152, 140, 118);

    private readonly GameContent _content;
    private readonly Dictionary<long, float> _density = new();
    private double _sinceRebuild = RebuildSeconds;
    private int _lastBuildingCount = -1;

    public UrbanGroundPainter(GameContent content) => _content = content;

    /// <summary>Zvedne se s každým přepočtem — síť se podle něj překreslí.</summary>
    public int Version { get; private set; }

    /// <summary>Je co kreslit?</summary>
    public bool IsEmpty => _density.Count == 0;

    /// <summary>Přepočítá hustotu, když uplynula pauza nebo se změnil počet budov.</summary>
    public void Update(double dt, Simulation simulation)
    {
        _sinceRebuild += dt;
        if (_sinceRebuild < RebuildSeconds && simulation.Buildings.Length == _lastBuildingCount)
        {
            return;
        }

        _sinceRebuild = 0;
        _lastBuildingCount = simulation.Buildings.Length;
        _density.Clear();
        var buildings = simulation.Buildings;
        for (int i = 0; i < buildings.Length; i++)
        {
            float paving = (float)_content.Buildings[buildings[i].DefIndex].Paving;
            if (paving <= 0f)
            {
                continue;
            }

            long key = CellKey(CellOf(buildings[i].X), CellOf(buildings[i].Y));
            _density.TryGetValue(key, out float weight);
            _density[key] = weight + paving;
        }

        Version++;
    }

    /// <summary>Skvrny buněk, které leží ve čtverci dlaždic (strana musí být násobek buňky).</summary>
    public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink)
    {
        if (_density.Count == 0)
        {
            return;
        }

        const int cellPixels = CellTiles * TileSize;
        int fromX = CellOf(minTileX);
        int fromY = CellOf(minTileY);
        int cells = Math.Max(1, tiles / CellTiles);
        for (int cellY = fromY; cellY < fromY + cells; cellY++)
        {
            for (int cellX = fromX; cellX < fromX + cells; cellX++)
            {
                if (!_density.TryGetValue(CellKey(cellX, cellY), out float weight))
                {
                    continue;
                }

                float alpha = Math.Min(1f, weight / FullCoverage) * MaxAlpha;
                if (alpha < MinAlpha)
                {
                    continue;
                }

                const int spread = cellPixels / 2;
                sink.Sprite(BlobId, cellX * cellPixels - spread / 2, cellY * cellPixels - spread / 2,
                    cellPixels + spread, cellPixels + spread, PavementColor * alpha);
            }
        }
    }

    private static int CellOf(int tile) => tile >= 0 ? tile / CellTiles : (tile - CellTiles + 1) / CellTiles;

    private static long CellKey(int cellX, int cellY) => ((long)cellX << 32) | (uint)cellY;
}
