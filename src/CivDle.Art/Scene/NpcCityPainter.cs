using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Cizí města na zemi (převod kreslicí části MonoGame <c>NpcCityRenderer</c>):
/// z dálky nebo neobjevené jako barevný čtverec archetypu, objevené zblízka
/// jako obrys hranice města. Pohlcené (anektované) město se nekreslí — je
/// teď hráčovo. Jména měst kreslí synchronizace popisků.
/// </summary>
public sealed class NpcCityPainter
{
    /// <summary>Od tohohle přiblížení (× detail) se kreslí hranice místo čtverce.</summary>
    public const float DetailZoom = 0.7f;

    /// <summary>Jak daleko od středu pohledu se města hledají (dvě buňky mapy měst).</summary>
    public const int ScanRadiusTiles = NpcCityMap.CellTiles * 2;

    private const int TileSize = 16;
    private const int BorderWidth = 3;

    private readonly GameContent _content;

    // Města v okolí se sbírají do seznamu, který se drží mezi snímky
    // (iterátor by alokoval každý snímek).
    private readonly List<NpcCity> _near = new();

    public NpcCityPainter(GameContent content) => _content = content;

    /// <summary>Města kolem dlaždice středu pohledu.</summary>
    public void Paint(Simulation simulation, int centerTileX, int centerTileY, float zoom, IQuadSink sink)
    {
        if (!simulation.NpcCitiesEnabled)
        {
            return;
        }

        bool detailed = zoom >= DetailLevel.Scale(DetailZoom);
        simulation.CollectCitiesNear(centerTileX, centerTileY, ScanRadiusTiles, _near);
        foreach (var city in _near)
        {
            if (simulation.NpcStateOf(city.Key).Absorbed)
            {
                continue;
            }

            var color = _content.NpcCities.Archetypes[city.ArchetypeIndex].MapColor.ToRgba();
            if (!detailed || !simulation.IsCityDiscovered(city))
            {
                int cx = city.X * TileSize + TileSize / 2;
                int cy = city.Y * TileSize + TileSize / 2;
                sink.Fill(new RectI(cx - 20, cy - 20, 40, 40), color * 0.9f);
                continue;
            }

            if (simulation.TryNpcTownBounds(city.Key, out var bounds))
            {
                int left = (bounds.MinX - 1) * TileSize;
                int top = (bounds.MinY - 1) * TileSize;
                int right = (bounds.MaxX + 2) * TileSize;
                int bottom = (bounds.MaxY + 2) * TileSize;
                OverlayEdges.Frame(new RectI(left, top, right - left, bottom - top), BorderWidth, color * 0.8f, sink);
            }
        }
    }
}
