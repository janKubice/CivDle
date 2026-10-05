using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Překryv úzkých hrdel (převod MonoGame <c>StallOverlayRenderer</c>): každá
/// budova ve výřezu dostane barvu podle toho, proč stojí — chybí surovina,
/// lidé, okolí, proud, plný sklad, staví se, je vyřazená — nebo zelenou,
/// když pracuje. Odpověď na otázku „co stojí", přes všechno ostatní.
/// </summary>
public sealed class StallOverlayPainter
{
    private const int TileSize = 16;
    private const double FullStorageThreshold = 0.999;
    private const double LowPowerThreshold = 0.95;
    private const float Alpha = 0.55f;

    private static readonly Rgba Working = new(120, 210, 130);
    private static readonly Rgba MissingInput = new(214, 82, 74);
    private static readonly Rgba NoWorkers = new(88, 150, 226);
    private static readonly Rgba NoTerrain = new(226, 152, 62);
    private static readonly Rgba StorageFull = new(230, 208, 88);
    private static readonly Rgba Building = new(130, 134, 146);
    private static readonly Rgba Damaged = new(198, 66, 120);
    private static readonly Rgba NoPower = new(150, 110, 214);

    private readonly GameContent _content;
    private readonly List<int> _visible = new();

    public StallOverlayPainter(GameContent content) => _content = content;

    /// <summary>Legenda překryvu: klíč lokalizace a barva (HUD, inspektor).</summary>
    public static IReadOnlyList<(string LocKey, Rgba Color)> Legend { get; } = new[]
    {
        ("inspector.working", Working),
        ("inspector.missingInput", MissingInput),
        ("inspector.noWorkers", NoWorkers),
        ("inspector.noTerrain", NoTerrain),
        ("inspector.storageFull", StorageFull),
        ("inspector.building", Building),
        ("inspector.damaged", Damaged),
        ("inspector.noPower", NoPower),
    };

    /// <summary>Budovy ve výřezu (pixely) obarvené podle důvodu, proč stojí.</summary>
    public void Paint(Simulation simulation, RectI view, IQuadSink sink)
    {
        var buildings = simulation.Buildings;
        simulation.BuildingsIn(
            FloorDiv(view.X, TileSize) - 1, FloorDiv(view.Y, TileSize) - 1,
            FloorDiv(view.Right, TileSize) + 1, FloorDiv(view.Bottom, TileSize) + 1, _visible);
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i >= buildings.Length)
            {
                continue;
            }

            ref readonly var building = ref buildings[i];
            var def = _content.Buildings[building.DefIndex];
            var bounds = new RectI(building.X * TileSize, building.Y * TileSize, def.FootprintWidth * TileSize, def.FootprintHeight * TileSize);
            if (bounds.Right < view.X || bounds.X > view.Right || bounds.Bottom < view.Y || bounds.Y > view.Bottom)
            {
                continue;
            }

            sink.Fill(bounds, ColorFor(simulation, building, def) * Alpha);
        }
    }

    /// <summary>Barva budovy podle důvodu, proč stojí (zelená = pracuje).</summary>
    public static Rgba ColorFor(Simulation simulation, in BuildingInstance building, BuildingDef def)
    {
        switch (building.Stall)
        {
            case BuildingStall.UnderConstruction:
                return Building;
            case BuildingStall.MissingInput:
                return MissingInput;
            case BuildingStall.NoWorkers:
                return NoWorkers;
            case BuildingStall.NoTerrain:
                return NoTerrain;
            case BuildingStall.Damaged:
            case BuildingStall.Buried:
            case BuildingStall.Flooded:
            case BuildingStall.Scorched:
                return Damaged; // vyřazená na chvíli — opraví se sama
            case BuildingStall.OutputFull:
                return StorageFull;
            case BuildingStall.NetworkShortage:
                return NoPower; // zamrzlá / klesající: síť sem nedosáhne
        }

        if (IsStarvedOfPower(simulation, building, def))
        {
            return NoPower;
        }

        return HasNowhereToPut(simulation, def) ? StorageFull : Working;
    }

    /// <summary>Řádek legendy, do kterého budova patří.</summary>
    public static int LegendSlot(Simulation simulation, in BuildingInstance building, BuildingDef def)
    {
        var color = ColorFor(simulation, building, def);
        for (int i = 0; i < Legend.Count; i++)
        {
            if (Legend[i].Color == color)
            {
                return i;
            }
        }

        return 0;
    }

    private static bool IsStarvedOfPower(Simulation simulation, in BuildingInstance building, BuildingDef def) =>
        def.PowerDemand > 0 && def.Recipe is not null && simulation.PowerAt(building.X, building.Y) < LowPowerThreshold;

    private static bool HasNowhereToPut(Simulation simulation, BuildingDef def)
    {
        if (def.Recipe is not { } recipe || recipe.Outputs.Count == 0)
        {
            return false; // budova bez výstupu se ucpat nedá
        }

        for (int i = 0; i < recipe.Outputs.Count; i++)
        {
            int index = recipe.Outputs[i].ResourceIndex;
            double cap = simulation.GetStorageCap(index);
            if (cap <= 0 || simulation.GetResource(index) < cap * FullStorageThreshold)
            {
                return false;
            }
        }

        return true;
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
