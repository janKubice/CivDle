using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Juice (docs/unity/04-roadmapa.md, F4 bod 5): třísky a popisky po kliku,
/// prach nových staveb, hlína po přetvoření, pulz města — bazény bez
/// alokací, které se samy uklidí a přístupnostní volba je vypne.
/// </summary>
public sealed class JuiceTests
{
    [Fact]
    public void BurstsFallAndDieAndNeverOverflow()
    {
        var bursts = new BurstParticles();
        bursts.SpawnBurst(100f, 100f, Rgba.White, 10, 40f, 150f);
        Assert.Equal(10, bursts.Count);

        var sink = new RecordingSink();
        bursts.Paint(sink);
        Assert.Equal(10, sink.Fills.Count);

        bursts.SpawnBurst(0f, 0f, Rgba.White, 1000, 40f, 150f);
        Assert.Equal(BurstParticles.MaxParticles, bursts.Count);

        for (int i = 0; i < 20; i++)
        {
            bursts.Update(0.05f);
        }

        Assert.Equal(0, bursts.Count);

        bursts.Enabled = false;
        bursts.SpawnBurst(0f, 0f, Rgba.White, 10, 40f, 150f);
        Assert.Equal(0, bursts.Count);
    }

    [Fact]
    public void FloatingTextsRiseFadeAndDropTheOldestWhenFull()
    {
        var texts = new FloatingTexts();
        texts.Add(10f, 20f, "+2", Rgba.White);
        Assert.Equal(1f, texts[0].Alpha);
        texts.Update(FloatingTexts.Life * 0.75f);
        Assert.InRange(texts[0].Alpha, 0.4f, 0.6f);
        Assert.True(texts[0].Rise > 0f);
        texts.Update(FloatingTexts.Life);
        Assert.Equal(0, texts.Count);

        for (int i = 0; i < FloatingTexts.MaxEntries + 5; i++)
        {
            texts.Add(i, 0f, "+1", Rgba.White);
        }

        Assert.Equal(FloatingTexts.MaxEntries, texts.Count);
    }

    [Fact]
    public void AHarvestClickSpraysChipsAndShowsTheYield()
    {
        var (content, loc, sim) = World();
        var juice = new JuiceEffects(content, loc);
        int wood = content.Resources.IndexOf("wood");

        juice.OnHarvest(sim, 3, 4, wood, 2, HarvestOutcome.Normal, felled: false);
        Assert.Equal(12, juice.Bursts.Count);
        Assert.Equal("+2", juice.Texts[0].Text);
        Assert.Equal(content.Resources[wood].MapColor.ToRgba(), juice.Texts[0].Color);

        juice.OnHarvest(sim, 3, 4, wood, 9, HarvestOutcome.Crit, felled: true);
        Assert.Equal(12 + 20 + 38, juice.Bursts.Count);
        Assert.Equal(loc.Format("hud.crit", 9), juice.Texts[1].Text);

        // Text „+N" se drží v cache — tentýž výnos = tentýž řetězec.
        juice.OnHarvest(sim, 5, 5, wood, 2, HarvestOutcome.Normal, felled: false);
        Assert.Same(juice.Texts[0].Text, juice.Texts[juice.Texts.Count - 1].Text);
    }

    [Fact]
    public void NewBuildingsKickUpDustButALoadedCityDoesNot()
    {
        var (content, loc, sim) = World();
        int house = content.Buildings.IndexOf("house");
        sim.TryPlaceBuildingFree(house, 0, 0);
        var juice = new JuiceEffects(content, loc);

        Assert.Equal(0, juice.OnBuildingsChanged(sim));
        Assert.Equal(0, juice.Bursts.Count);

        sim.TryPlaceBuildingFree(house, 4, 0);
        Assert.Equal(1, juice.OnBuildingsChanged(sim));
        Assert.Equal(20, juice.Bursts.Count);
        Assert.Equal(0, juice.OnBuildingsChanged(sim));
    }

    [Fact]
    public void SimulationEventsPulseAndTerraformingThrowsSoil()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);

        Assert.False(juice.OnVisualEvent(new VisualEvent(VisualEventKind.Produced, 2, 2, 0)));
        Assert.Equal(CityPulse.SparksPerCycle, juice.Pulse.SparkCount);

        Assert.False(juice.OnVisualEvent(new VisualEvent(VisualEventKind.RoadBuilt, 2, 3, -1)));
        Assert.Equal(1, juice.Pulse.PopCount);
        var sink = new RecordingSink();
        juice.Pulse.Paint(sink);
        Assert.True(sink.Fills.Count >= CityPulse.SparksPerCycle * 2 + 4, "jiskry s halem a prstenec");

        Assert.True(juice.OnVisualEvent(new VisualEvent(VisualEventKind.Terraformed, 1, 1, -1)));
        Assert.Equal(18, juice.Bursts.Count);

        juice.Update(CityPulse.SparkLife + 0.01f);
        Assert.Equal(0, juice.Pulse.SparkCount);
        Assert.Equal(0, juice.Pulse.PopCount);
    }

    [Fact]
    public void ReducedMotionSwitchesEverythingOff()
    {
        var (content, loc, sim) = World();
        var juice = new JuiceEffects(content, loc) { Enabled = false };
        juice.OnHarvest(sim, 0, 0, 0, 1, HarvestOutcome.Jackpot, felled: true);
        juice.OnVisualEvent(new VisualEvent(VisualEventKind.MilestoneReached, 0, 0, -1));
        juice.OnCollected(0f, 0f, 0, 5);
        Assert.Equal(0, juice.Bursts.Count);
        Assert.Equal(0, juice.Pulse.SparkCount);
        Assert.Equal(0, juice.Texts.Count);
    }

    [Fact]
    public void TheLaserShowsANumberOnlyNowAndThen()
    {
        var (content, loc, _) = World();
        var juice = new JuiceEffects(content, loc);
        for (int i = 0; i < 40; i++)
        {
            juice.OnLaserHit(i, 0, 0, 1);
            juice.Update(0.001f);
        }

        Assert.InRange(juice.Texts.Count, 2, 25);
    }

    private static (GameContent Content, Localization Loc, Simulation Sim) World()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var loc = new Localization(content.Languages, content.Languages[0].Id);
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        return (content, loc, sim);
    }
}
