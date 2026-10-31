using CivDle.Core.Sim;
using CivDle.Core.Tests.Support;
using CivDle.Core.World;
using Xunit;

namespace CivDle.Core.Tests.Sim;

/// <summary>
/// Dotazy, které HUD klade simulaci každý snímek, nealokují.
///
/// <para>Profiler pozastavené hry (Unity, <c>FrameAllocationTests</c>) ukázal,
/// že půlku odpadu za snímek dělají tyhle dotazy: <c>foreach</c> přes
/// <c>IReadOnlyList</c> boxuje výčet a cena výzkumu se skládala do nového
/// pole jen kvůli kontrole skladu. Měří se po bajtech (.NET 8), takže test
/// chytí i jeden zapomenutý výčet.</para>
/// </summary>
public class HudQueryAllocationTests
{
    [Fact]
    public void AskingWhatCanBeResearchedAllocatesNothing()
    {
        var sim = Town();
        int techs = sim.Content.Techs.Count;
        for (int i = 0; i < techs; i++)
        {
            _ = sim.CanResearch(i); // zahřátí (JIT)
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 10; round++)
        {
            for (int i = 0; i < techs; i++)
            {
                _ = sim.CanResearch(i);
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void CountingUnlockedFeaturesAllocatesNothing()
    {
        var sim = Town();
        _ = sim.UnlockedFeatureCount;

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = sim.UnlockedFeatureCount;
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void AResearchBeyondStorageIsStillReported()
    {
        // Kontrola skladu bez pole ceny musí říkat totéž co dřív.
        var sim = Town();
        for (int i = 0; i < sim.Content.Techs.Count; i++)
        {
            bool beyond = sim.ResourceBeyondStorage(sim.ScaledResearchCost(i)) >= 0;
            var result = sim.CanResearch(i);
            if (result is PlacementResult.Ok or PlacementResult.NotEnoughResources)
            {
                Assert.False(beyond, $"výzkum {sim.Content.Techs[i].Id} se nevejde do skladu, ale hlásí {result}");
            }

            if (beyond && result is not (PlacementResult.NotUnlocked or PlacementResult.Occupied))
            {
                Assert.Equal(PlacementResult.ExceedsStorage, result);
            }
        }
    }

    private static Simulation Town()
    {
        var content = TestData.LoadRealContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        for (int i = 0; i < 40; i++)
        {
            sim.DebugGrantTech(i); // ať jsou některé prerekvizity splněné a cena škáluje
        }

        return sim;
    }
}
