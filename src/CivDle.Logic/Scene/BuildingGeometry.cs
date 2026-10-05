using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Scene;

/// <summary>
/// Kde budova na obrazovce opravdu je a co z ní je vidět — pravidla, na
/// kterých se musí shodnout kreslení i výběr myší.
///
/// <para>Přeneseno z MonoGame <c>BuildingRenderer</c> beze změny pravidel
/// (statické části, které nekreslí). Souřadnice jsou „obrazové": world pixely,
/// dlaždice = <see cref="TileSize"/>, Y roste dolů.</para>
/// </summary>
public static class BuildingGeometry
{
    /// <summary>World pixely na dlaždici.</summary>
    public const int TileSize = 16;

    /// <summary>Půdorys budovy ve world pixelech.</summary>
    public static RectI Footprint(in BuildingInstance building, BuildingDef def) => new(
        building.X * TileSize, building.Y * TileSize, def.FootprintWidth * TileSize, def.FootprintHeight * TileSize);

    /// <summary>
    /// Obdélník, do kterého se budova kreslí: půdorys, u vysokých budov
    /// (<see cref="BuildingDef.VisualHeight"/>) přerostlý <b>nahoru</b>.
    ///
    /// <para>V pohledu shora se stavba tyčí směrem od diváka, takže se posouvá
    /// horní hrana. Kdyby rostla dolů, stála by v půdorysu sousedů pod sebou.</para>
    /// </summary>
    public static RectI VisualRect(RectI footprint, int visualHeight)
    {
        if (visualHeight <= 0)
        {
            return footprint;
        }

        int extra = visualHeight * TileSize;
        return new RectI(footprint.X, footprint.Y - extra, footprint.Width, footprint.Height + extra);
    }

    /// <summary>
    /// Sahá budova s patou na řádku <paramref name="buildingY"/> obrazem až na
    /// řádek <paramref name="tileY"/>? Řádky uvnitř půdorysu sem nepatří — ty najde
    /// obyčejný dotaz na dlaždici.
    /// </summary>
    public static bool CoversTile(int buildingY, int visualHeight, int tileY) =>
        visualHeight > 0 && tileY < buildingY && buildingY - visualHeight <= tileY;

    /// <summary>
    /// Budova, jejíž <b>viditelná</b> část leží pod dlaždicí — i když dlaždice
    /// patří někomu jinému. Hráč klikne na fasádu věže, ne na dům za ní.
    /// Prohledávají se řádky pod dlaždicí od nejvzdálenějšího; jižnější budova
    /// se kreslí později, takže fasádou vyhrává.
    /// </summary>
    public static bool TryPickTall(
        Simulation simulation, GameContent content, int tileX, int tileY, int maxVisualHeight, out int buildingIndex)
    {
        for (int row = tileY + maxVisualHeight; row > tileY; row--)
        {
            if (!simulation.TryGetBuildingAt(tileX, row, out int candidate))
            {
                continue;
            }

            ref readonly var building = ref simulation.Buildings[candidate];
            var def = content.Buildings[building.DefIndex];
            if (CoversTile(building.Y, def.VisualHeight, tileY))
            {
                buildingIndex = candidate;
                return true;
            }
        }

        buildingIndex = -1;
        return false;
    }

    /// <summary>
    /// Budova pod dlaždicí tak, jak ji hráč <b>vidí</b>: napřed fasáda vysoké
    /// budovy, která sem sahá obrazem (<see cref="TryPickTall"/>), pak budova,
    /// které dlaždice patří. Totéž dělal MonoGame <c>TryPickBuilding</c>.
    /// </summary>
    public static bool TryPick(
        Simulation simulation, GameContent content, int tileX, int tileY, int maxVisualHeight, out int buildingIndex) =>
        TryPickTall(simulation, content, tileX, tileY, maxVisualHeight, out buildingIndex)
        || simulation.TryGetBuildingAt(tileX, tileY, out buildingIndex);

    /// <summary>
    /// Odráží se budova ve vodě? Tedy dotýká se <b>spodní</b> hranou vodní
    /// dlaždice?
    ///
    /// <para>Jen spodní hranou schválně: hladina se odráží směrem k divákovi,
    /// tedy dolů po obrazovce — odraz stranou by stejně nebyl vidět, a celé
    /// okolí by stálo čtyři dotazy na dlaždici u každé budovy ve výřezu.</para>
    /// </summary>
    public static bool ReflectsOnWater(Simulation simulation, int x, int y, int width, int height)
    {
        int below = y + height;
        for (int tx = x; tx < x + width; tx++)
        {
            if (simulation.IsWaterAt(tx, below))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Nejvyšší přerůstání v obsahu — strop prohledávání v <see cref="TryPickTall"/>.</summary>
    public static int MaxVisualHeight(GameContent content)
    {
        int max = 0;
        for (int i = 0; i < content.Buildings.Count; i++)
        {
            max = Math.Max(max, content.Buildings[i].VisualHeight);
        }

        return max;
    }

    /// <summary>Barva důvodu, proč budova stojí (překryv hrdel, inspektor).</summary>
    public static Rgba StallColor(BuildingStall stall) => stall switch
    {
        BuildingStall.NoWorkers => new Rgba(255, 190, 70),          // oranžová = chybí lidi
        BuildingStall.MissingInput => new Rgba(240, 90, 80),        // červená = chybí surovina
        BuildingStall.NoTerrain => new Rgba(150, 110, 220),         // fialová = došlo okolí
        BuildingStall.OutputFull => new Rgba(230, 208, 88),         // žlutá = plný sklad
        BuildingStall.NetworkShortage => new Rgba(140, 200, 255),   // ledově modrá = síť nedosáhne
        BuildingStall.Buried => new Rgba(222, 190, 128),            // písková = zasypaná
        BuildingStall.Flooded => new Rgba(96, 176, 220),            // modrá = zaplavená přílivem
        BuildingStall.Scorched => new Rgba(232, 110, 40),           // oranžová = zalitá lávou
        _ => Rgba.Transparent,
    };
}
