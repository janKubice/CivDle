using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Sim;

namespace CivDle.Core.Diagnostics;

/// <summary>
/// Pevně daný běh simulace pro porovnání runtimů (.NET 8 vs. Unity/Mono).
///
/// <para><b>Proč kolonie Duna:</b> na Domovině bez hráče skoro nic neroste —
/// první stavby dělá člověk. Na Duně přistane modul a guvernér staví sám
/// (hands-off, `DuneColonyTests`), takže za pár minut herního času proběhne
/// výroba, vodní síť, písečné bouře, auto-stavba i výzkum. Když se dva runtimy
/// liší v posledním bitu matematiky, tady se to ukáže.</para>
///
/// <para>Rozhodnutí (docs/unity/06 Q13): případný rozdíl se přijímá, jen se
/// změří a zapíše. Sonda proto nic neověřuje — vrací otisk a porovnání je na
/// volajícím.</para>
/// </summary>
public static class DeterminismProbe
{
    /// <summary>Svět sondy.</summary>
    public const string WorldId = "dune";

    /// <summary>Seed sondy (datum rozhodnutí o převodu).</summary>
    public const long Seed = 20261004;

    /// <summary>Délka běhu: 6 000 tiků = 10 minut herního času.</summary>
    public const int Ticks = 6000;

    /// <summary>
    /// Přistane na Duně, nechá guvernéra stavět a vybírat výzkum a odtiká
    /// <paramref name="ticks"/> tiků.
    /// </summary>
    /// <param name="dune">Obsah světa Duna (<c>GalaxyContent.For("dune")</c>).</param>
    public static SimulationFingerprint Run(GameContent dune, long seed = Seed, int ticks = Ticks)
    {
        var preset = dune.WorldGen.Presets[dune.World.PresetIndex];
        var terrain = WorldTerrain.Create(dune, preset, seed);
        var site = LandingSiteFinder.Find(dune, terrain)[0];
        var simulation = new Simulation(dune, terrain, seed);

        var landed = simulation.Land(site.X, site.Y);
        if (landed != PlacementResult.Ok)
        {
            throw new InvalidOperationException($"Sonda determinismu: přistání na ({site.X}, {site.Y}) selhalo ({landed}).");
        }

        simulation.Plan.SetChoosesResearch(true);
        for (int i = 0; i < ticks; i++)
        {
            simulation.Tick();
        }

        return SimulationFingerprint.Of(simulation);
    }
}
