using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Ui.Hud;

/// <summary>Obsah bubliny u kurzoru: nadpis, popis, barva nadpisu (nese stav).</summary>
public readonly record struct TileHoverInfo(string Title, string? Body, Rgba? Accent);

/// <summary>
/// Bublina u kurzoru s tím, co je na dlaždici pod myší — převod
/// <c>DrawTileTooltip</c> z MonoGame <c>GameplayScreen</c>.
///
/// <para>Stojící budova má přednost: hráč na ni najel právě proto, že se diví,
/// proč nic nedělá. Pak landmark (u sbíratelného i co z něj je), skrýš,
/// zasazený strom, jinak jméno terénu.</para>
///
/// <para>Bublina vyskočí, teprve když kurzor chvíli stojí nad touž dlaždicí
/// (<see cref="DelaySeconds"/>) — bez prodlevy poskakovala po celé mapě.</para>
/// </summary>
public sealed class TileHover
{
    /// <summary>Jak dlouho musí kurzor stát nad dlaždicí.</summary>
    public const float DelaySeconds = 0.45f;

    private int _tileX = int.MinValue;
    private int _tileY = int.MinValue;
    private float _seconds;

    /// <summary>
    /// Posune odpočet pro dlaždici pod kurzorem. Vrací <c>true</c>, když
    /// kurzor stojí nad touž dlaždicí dost dlouho na bublinu.
    /// </summary>
    public bool Update(int tileX, int tileY, float deltaTime)
    {
        if (tileX != _tileX || tileY != _tileY)
        {
            _tileX = tileX;
            _tileY = tileY;
            _seconds = 0f;
            return false;
        }

        _seconds += deltaTime;
        return _seconds >= DelaySeconds;
    }

    /// <summary>Začne odpočet znovu (kurzor nad UI, oddálení).</summary>
    public void Reset()
    {
        _tileX = int.MinValue;
        _tileY = int.MinValue;
        _seconds = 0f;
    }

    /// <summary>Co bublina nad dlaždicí říká.</summary>
    public static TileHoverInfo Describe(
        GameContent content, Localization loc, Simulation sim, int tileX, int tileY, int maxVisualHeight)
    {
        if (BuildingGeometry.TryPick(sim, content, tileX, tileY, maxVisualHeight, out int building)
            && StallKey(sim.Buildings[building].Stall) is { } stallKey)
        {
            var def = content.Buildings[sim.Buildings[building].DefIndex];
            return new TileHoverInfo(loc[def.NameKey], loc[stallKey], BuildingGeometry.StallColor(sim.Buildings[building].Stall));
        }

        if (TryLandmarkUnder(content, sim, tileX, tileY, out int landmark))
        {
            var def = content.Landmarks[landmark];
            string body = def.ClickYield is { } yield
                ? loc.Format("tip.landmark.yield", yield.Amount, loc[content.Resources[yield.ResourceIndex].NameKey])
                : loc["tip.landmark"];
            return new TileHoverInfo(loc[def.NameKey], body, UiPalette.TextBright);
        }

        if (sim.IsDiscoveryTile(tileX, tileY) && !sim.IsDiscoveryClaimed(tileX, tileY))
        {
            return new TileHoverInfo(loc["tip.discovery"], loc["tip.discovery.desc"], UiPalette.Accent);
        }

        if (sim.TryGetPlantedNode(tileX, tileY, out int plantedResource))
        {
            return new TileHoverInfo(loc[content.Resources[plantedResource].NameKey], loc["tip.planted"], UiPalette.Good);
        }

        return new TileHoverInfo(loc[content.Biomes[sim.BiomeAt(tileX, tileY)].NameKey], null, null);
    }

    /// <summary>
    /// Lokalizační klíč vysvětlení, proč budova stojí; <c>null</c> = pracuje.
    /// Rozestavěná se nehlásí — lešení a pruh postupu mluví samy.
    /// </summary>
    public static string? StallKey(BuildingStall stall) => stall switch
    {
        BuildingStall.NoWorkers => "stall.noWorkers",
        BuildingStall.MissingInput => "stall.missingInput",
        BuildingStall.NoTerrain => "stall.noTerrain",
        BuildingStall.OutputFull => "stall.outputFull",
        BuildingStall.NetworkShortage => "stall.networkShortage",
        BuildingStall.Buried => "stall.buried",
        BuildingStall.Flooded => "stall.flooded",
        BuildingStall.Scorched => "stall.scorched",
        _ => null,
    };

    /// <summary>
    /// Landmark pod kurzorem — i vedle kotevní dlaždice, když tam velký
    /// landmark (vrak, ruiny) obrazem sahá. Malý se počítá jen na své dlaždici.
    /// </summary>
    public static bool TryLandmarkUnder(GameContent content, Simulation sim, int tileX, int tileY, out int landmark)
    {
        landmark = sim.LandmarkAt(tileX, tileY);
        if (landmark >= 0)
        {
            return true;
        }

        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int index = sim.LandmarkAt(tileX + dx, tileY + dy);
                if (index >= 0 && content.Landmarks[index].Footprint > 1)
                {
                    landmark = index;
                    return true;
                }
            }
        }

        return false;
    }
}
