using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Budovy z dálky jako barevné obdélníky půdorysu (MonoGame
/// <c>DrawBuilding</c> pod přiblížením <c>DetailLevel.BuildingSprites</c>):
/// sprite ani stín nejsou k rozeznání, tvar města zůstane čitelný z barev.
///
/// <para>Kreslí se po čtvercích dlaždic: budova patří čtverci, ve kterém má
/// počátek (přesahy do sousedního čtverce kreslí její vlastní čtverec, nic
/// se nezdvojí). Obdélníky se nepřekrývají, takže na pořadí nezáleží.</para>
/// </summary>
public sealed class BuildingBlockPainter
{
    private const int TileSize = 16;

    private readonly GameContent _content;
    private readonly List<int> _scratch = new();

    public BuildingBlockPainter(GameContent content) => _content = content;

    /// <summary>Hráčovy budovy i cizí města s počátkem ve čtverci dlaždic.</summary>
    public void Paint(Simulation simulation, int minTileX, int minTileY, int tiles, IQuadSink sink)
    {
        int maxTileX = minTileX + tiles - 1;
        int maxTileY = minTileY + tiles - 1;
        simulation.BuildingsIn(minTileX, minTileY, maxTileX, maxTileY, _scratch);
        var buildings = simulation.Buildings;
        for (int i = 0; i < _scratch.Count; i++)
        {
            int index = _scratch[i];
            if (index < buildings.Length)
            {
                PaintOne(buildings[index], minTileX, minTileY, maxTileX, maxTileY, sink);
            }
        }

        var foreign = simulation.NpcBuildings;
        for (int i = 0; i < foreign.Length; i++)
        {
            PaintOne(foreign[i], minTileX, minTileY, maxTileX, maxTileY, sink);
        }
    }

    private void PaintOne(in BuildingInstance building, int minTileX, int minTileY, int maxTileX, int maxTileY, IQuadSink sink)
    {
        if (building.X < minTileX || building.X > maxTileX || building.Y < minTileY || building.Y > maxTileY)
        {
            return;
        }

        var def = _content.Buildings[building.DefIndex];
        sink.Fill(
            new RectI(building.X * TileSize, building.Y * TileSize, def.FootprintWidth * TileSize, def.FootprintHeight * TileSize),
            def.MapColor.ToRgba());
    }
}
