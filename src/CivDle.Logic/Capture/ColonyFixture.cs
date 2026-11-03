using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.Logic.Capture;

/// <summary>
/// Kolonie, která stojí za snímek (propagační sada, <c>--capture --promo</c>).
///
/// <para>Na rozdíl od <see cref="CityFixture"/> se tu nic nerozestavuje
/// ručně: kolonie přistane na prvním místě, které by nabídla obrazovka
/// přistání, a vystaví ji guvernér — stejně jako v hands-off testech světů.
/// Snímek tak ukazuje kolonii, jakou hráč opravdu uvidí: vodní síť Duny,
/// hráze proti lávě, paluby nad oblaky. Ruční mřížka by pravidlo světa
/// obešla a obrázek by lhal.</para>
/// </summary>
public static class ColonyFixture
{
    /// <summary>Přistane a nechá kolonii růst daný počet herních minut.</summary>
    /// <exception cref="InvalidOperationException">Na prvním nabídnutém místě nejde přistát (chyba dat světa).</exception>
    public static Simulation Grow(GameContent content, long seed, double minutes)
    {
        var preset = content.WorldGen.Presets[content.World.PresetIndex];
        var terrain = WorldTerrain.Create(content, preset, seed);
        var site = LandingSiteFinder.Find(content, terrain)[0];
        var sim = new Simulation(content, terrain, seed);
        var landed = sim.Land(site.X, site.Y);
        if (landed != PlacementResult.Ok)
        {
            throw new InvalidOperationException($"Kolonie na světě '{content.World.Id}' (seed {seed}) nepřistála: {landed}.");
        }

        // Průvodce radí první minuty; na snímku rozrostlé kolonie by nikdo nečetl.
        sim.SkipTutorial();
        long ticks = (long)(minutes * 60 * Simulation.TicksPerSecond);
        for (long tick = 0; tick < ticks; tick++)
        {
            sim.Tick();
        }

        return sim;
    }
}
