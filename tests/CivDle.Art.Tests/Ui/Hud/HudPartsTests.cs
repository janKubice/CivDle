using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Části HUD bez enginu: tok surovin, přírůstek a plný sklad, stavební
/// katalog, překryvy sítí, tlačítka podle odemčení, cíle, toasty, minimapa.
/// </summary>
public class HudPartsTests
{
    [Fact]
    public void AFlowWithoutChangeHasNoSign()
    {
        Assert.StartsWith("+", ResourceTooltip.Flow(13));
        Assert.Equal("-" + Numbers.Format(32), ResourceTooltip.Flow(-32));
        Assert.DoesNotContain("+", ResourceTooltip.Flow(0.001));
        Assert.DoesNotContain("-", ResourceTooltip.Flow(-0.001));
    }

    [Fact]
    public void TheResourceTooltipNamesItsProducers()
    {
        var (content, loc, sim) = HudTextTests.NewWorld();
        int wood = content.Resources.IndexOf("wood");
        string text = ResourceTooltip.Build(content, loc, sim, wood);

        Assert.StartsWith(loc[content.Resources[wood].NameKey], text);
        Assert.Contains(loc[content.Buildings[content.Buildings.IndexOf("lumber_camp")].NameKey], text);
        Assert.DoesNotContain("~", text);
    }

    [Fact]
    public void EveryConsumptionKindHasWords()
    {
        var content = HudTextTests.LoadContent();
        var loc = new Localization(content.Languages, "cs");
        Assert.Equal(Enum.GetValues(typeof(ConsumptionKind)).Length, ResourceTooltip.ConsumptionKindCount);
        foreach (ConsumptionKind kind in Enum.GetValues(typeof(ConsumptionKind)))
        {
            Assert.DoesNotContain("~", loc[ResourceTooltip.ConsumptionKey(kind)]);
        }
    }

    [Fact]
    public void RatesBreatheTowardsTheMeasuredGain()
    {
        var (content, _, sim) = HudTextTests.NewWorld();
        sim.DebugEmptyStorages();
        int wood = content.Resources.IndexOf("wood");
        var rates = new ResourceRates(content.Resources.Count);
        rates.Reset(sim);

        // 10 dřeva za sekundu, vzorek po vzorku — vyhlazená hodnota k tomu dojíždí, nepřeskočí.
        double previous = 0;
        for (int i = 0; i < 40; i++)
        {
            sim.AddResource(wood, 10 * ResourceRates.SampleSeconds);
            Assert.True(rates.Update(ResourceRates.SampleSeconds, sim));
            Assert.True(rates.PerSecond(wood) >= previous - 1e-9, "vyhlazený přírůstek nemá kolísat dolů");
            Assert.True(rates.PerSecond(wood) <= 10.0001);
            previous = rates.PerSecond(wood);
        }

        Assert.InRange(rates.PerSecond(wood), 9.9, 10.0001);
    }

    [Fact]
    public void AFullStoreIsReportedOnceThenItWaits()
    {
        var (content, _, sim) = HudTextTests.NewWorld();
        int wood = content.Resources.IndexOf("wood");
        var rates = new ResourceRates(content.Resources.Count);
        sim.DebugSetResource(wood, 0);
        rates.Reset(sim);

        // Nejdřív tok (sklad se plní), pak sklad plný a pořád tekoucí.
        var full = new List<int>();
        sim.DebugSetResource(wood, sim.GetStorageCap(wood));
        for (int i = 0; i < 8; i++)
        {
            rates.Update(ResourceRates.SampleSeconds, sim, full);
        }

        Assert.Equal(1, full.Count(index => index == wood));

        // Za minutu pořád mlčí (cooldown dvě minuty).
        full.Clear();
        sim.AddResource(wood, -5);
        for (int i = 0; i < 240; i++)
        {
            sim.AddResource(wood, 5);
            rates.Update(ResourceRates.SampleSeconds, sim, full);
            sim.AddResource(wood, -5);
        }

        Assert.DoesNotContain(wood, full);
    }

    [Fact]
    public void TheCatalogShowsOnlyBuildableBuildingsAndSearchesIngredients()
    {
        var (content, loc, sim) = HudTextTests.NewWorld();
        var catalog = new BuildCatalog(content, loc);
        catalog.Refresh(sim);

        Assert.NotEmpty(catalog.Categories);
        Assert.All(catalog.Items, index => Assert.True(sim.IsBuildingBuildable(index)));
        Assert.All(catalog.Items, index => Assert.Equal(catalog.SelectedCategory, content.Buildings[index].Category));

        // Hledání podle suroviny najde budovu, která ji vyrábí — napříč záložkami.
        int wood = content.Resources.IndexOf("wood");
        catalog.Search(loc[content.Resources[wood].NameKey], sim);
        Assert.True(catalog.IsSearching);
        Assert.Contains(content.Buildings.IndexOf("lumber_camp"), catalog.Items);

        // Prázdný dotaz vrací záložku.
        catalog.Search(string.Empty, sim);
        Assert.False(catalog.IsSearching);
        Assert.All(catalog.Items, index => Assert.Equal(catalog.SelectedCategory, content.Buildings[index].Category));
    }

    [Fact]
    public void ColourCuesPutAMarkBeforeThePrice()
    {
        var (content, loc, sim) = HudTextTests.NewWorld();
        var catalog = new BuildCatalog(content, loc);
        catalog.Refresh(sim);
        int house = content.Buildings.IndexOf("house");

        Assert.StartsWith(loc["cue.yes"], catalog.PriceLine(house, affordable: true, colorCues: true));
        Assert.StartsWith(loc["cue.no"], catalog.PriceLine(house, affordable: false, colorCues: true));
        Assert.Equal(CostFormat.Line(content, loc, content.Buildings[house].BuildCost),
            catalog.PriceLine(house, affordable: true, colorCues: false));
    }

    [Fact]
    public void TheNetworkOverlayCyclesThroughNetworksThenTurnsOff()
    {
        var content = HudTextTests.LoadContent();
        int count = OverlayNetworks.Count(content);
        Assert.True(count >= 1, "Domovina má aspoň proud");

        int network = -1;
        var seen = new List<int>();
        for (int press = 0; press < count; press++)
        {
            network = OverlayNetworks.Next(content, network);
            Assert.True(network >= 0);
            seen.Add(network);
        }

        Assert.Equal(-1, OverlayNetworks.Next(content, network));
        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.All(seen, n => Assert.True(OverlayNetworks.IsEnabled(content, n)));
    }

    [Fact]
    public void AFreshTownHasOnlyTheButtonsItCanUse()
    {
        var (content, _, sim) = HudTextTests.NewWorld();
        var buttons = HudButtons.ScreenButtons(content, sim, galaxyOpen: false).Select(b => b.Button).ToList();

        Assert.Contains(HudScreenButton.Quests, buttons);
        Assert.Contains(HudScreenButton.Chains, buttons);
        Assert.DoesNotContain(HudScreenButton.Galaxy, buttons);
        Assert.DoesNotContain(HudScreenButton.Orbit, buttons);
        Assert.DoesNotContain(HudScreenButton.Legacy, buttons);
        Assert.Equal(buttons.Count, buttons.Distinct().Count());

        // Rychlost a „zpět do města" mají vlastní místo, achievementy jsou v menu.
        Assert.DoesNotContain(HudScreenButton.Speed, buttons);
        Assert.DoesNotContain(HudScreenButton.Home, buttons);
        Assert.DoesNotContain(HudScreenButton.Achievements, buttons);

        var tools = HudButtons.ToolButtons(content, sim);
        Assert.Equal(HudToolButton.Build, tools[0]);
    }

    [Fact]
    public void EverySectionAppearsOnceEvenWhenEverythingIsUnlocked()
    {
        // Pozdní hra má odemčené všechno — kdyby se koše prolínaly, HUD by
        // nadpis koše (Město, Pokrok…) vypsal víckrát.
        var (content, _, sim) = HudTextTests.NewWorld();
        for (int i = 0; i < content.Techs.Count; i++)
        {
            sim.DebugGrantTech(i);
        }

        sim.DebugGrantAscensionLevels(4);
        var sections = HudButtons.ScreenButtons(content, sim, galaxyOpen: true).Select(b => b.Section).ToList();
        var runs = sections.Where((section, i) => i == 0 || sections[i - 1] != section).ToList();

        Assert.Equal(runs.Count, runs.Distinct().Count());
        Assert.Equal(runs.OrderBy(s => s), runs);
    }

    [Fact]
    public void TheGuideStepIsTheOnlyGoalWhileItRuns()
    {
        var content = HudTextTests.LoadContent();
        var loc = new Localization(content.Languages, "cs");
        var sim = new Simulation(content, new CivDle.Core.World.UniformTerrain(content.Biomes.IndexOf("grassland")));

        var objectives = new Objectives();
        Assert.True(objectives.NeedsRebuild(sim));
        var panel = objectives.Build(content, loc, sim);
        Assert.NotNull(panel.Headline);
        Assert.True(panel.Headline!.IsGuide);
        Assert.Empty(panel.SideGoals);
        Assert.False(objectives.NeedsRebuild(sim));

        // Po průvodci je hlavním cílem první běžící úkol a pod ním vedlejší.
        sim.SkipTutorial();
        Assert.True(objectives.NeedsRebuild(sim), "konec průvodce se mění v simulaci, panel si ho musí všimnout");
        panel = objectives.Build(content, loc, sim);
        Assert.NotNull(panel.Headline);
        Assert.False(panel.Headline!.IsGuide);
        Assert.InRange(panel.SideGoals.Count, 1, Objectives.MaxSideGoals);
        Assert.DoesNotContain("~", panel.Headline.Name + panel.Headline.Hint);
    }

    [Fact]
    public void ProgressIsClampedToTheGoal()
    {
        var (_, _, sim) = HudTextTests.NewWorld();
        var condition = new GoalCondition(MetricKind.Population, 0, 1);
        sim.DebugAddPopulation(50);
        var (current, target, fraction) = Objectives.Progress(sim, condition);
        Assert.Equal(1, current);
        Assert.Equal(1, target);
        Assert.Equal(1.0, fraction);
    }

    [Fact]
    public void ToastsStackNewestFirstFadeAndExpire()
    {
        var feed = new ToastFeed();
        for (int i = 0; i < 10; i++)
        {
            feed.Add($"zpráva {i}", UiPalette.Good);
        }

        Assert.Equal("zpráva 9", feed.All[0].Text);
        Assert.Equal(ToastFeed.MaxVisible, feed.VisibleCount);
        Assert.Equal(0f, feed.All[0].Alpha);

        feed.Update(1f);
        Assert.Equal(1f, feed.All[0].Alpha);
        feed.Update(ToastFeed.LifeSeconds);
        Assert.Empty(feed.All);
    }

    [Fact]
    public void TheBannerRisesHoldsAndFades()
    {
        var banner = new MomentBanner();
        Assert.False(banner.IsShowing);
        banner.Show("Tohle bude tvoje město", "podtitul", UiPalette.Accent, seconds: 6f);
        Assert.True(banner.IsShowing);
        Assert.Equal(MomentBanner.RisePixels, banner.Rise);

        banner.Update(2f);
        Assert.Equal(1f, banner.Alpha);
        Assert.Equal(0f, banner.Rise);

        banner.Dismiss();
        banner.Update(MomentBanner.FadeOutSeconds + 0.01f);
        Assert.False(banner.IsShowing);
    }

    [Fact]
    public void ReducedMotionSilencesCelebrations()
    {
        var celebration = new Celebration { Enabled = false };
        celebration.Show("1 000 obyvatel", UiPalette.Accent);
        Assert.False(celebration.IsPlaying);

        celebration.Enabled = true;
        celebration.Show("1 000 obyvatel", UiPalette.Accent);
        Assert.True(celebration.IsPlaying);
        celebration.Update(Celebration.TotalSeconds);
        Assert.False(celebration.IsPlaying);
    }

    [Fact]
    public void TheMinimapCentresOnTheCameraAndDotsBuildings()
    {
        var (content, _, sim) = HudTextTests.NewWorld();
        int house = content.Buildings.IndexOf("house");
        sim.TryPlaceBuildingFree(house, sim.CityCenterX + 3, sim.CityCenterY + 3);

        var minimap = new MinimapImage(content);
        Assert.True(minimap.Update(0f, sim.CityCenterX, sim.CityCenterY, sim));
        Assert.False(minimap.Update(0.1f, sim.CityCenterX, sim.CityCenterY, sim), "přepočet nejvýš jednou za chvíli");

        Assert.True(minimap.TryMap(sim.CityCenterX + 3, sim.CityCenterY + 3, out int x, out int y));
        Assert.Equal(MinimapImage.BuildingDot, minimap.Pixels[y * MinimapImage.SizePixels + x]);
        Assert.True(minimap.TryMap(sim.CityCenterX, sim.CityCenterY, out int cx, out int cy));
        Assert.Equal(MinimapImage.SizePixels / 2, cx);
        Assert.Equal(MinimapImage.SizePixels / 2, cy);
        Assert.False(minimap.TryMap(sim.CityCenterX + MinimapImage.ReachTiles * 3, sim.CityCenterY, out _, out _));

        // Dlaždice vlevo od středu nesmí spadnout do téhož sloupce jako ty vpravo.
        Assert.True(minimap.TryMap(sim.CityCenterX - 1, sim.CityCenterY, out int left, out _));
        Assert.Equal(cx - 1, left);
    }

    [Fact]
    public void TheHoverWaitsForTheCursorToRest()
    {
        var hover = new TileHover();
        Assert.False(hover.Update(4, 4, 0.016f));
        Assert.False(hover.Update(4, 4, 0.3f));
        Assert.True(hover.Update(4, 4, 0.2f));
        Assert.False(hover.Update(5, 4, 1f), "nová dlaždice začíná odpočet znovu");
    }

    [Fact]
    public void TheHoverNamesTheTerrainAndAStalledBuilding()
    {
        var (content, loc, sim) = HudTextTests.NewWorld();
        var info = TileHover.Describe(content, loc, sim, sim.CityCenterX + 30, sim.CityCenterY + 30, maxVisualHeight: 4);
        Assert.Equal(loc[content.Biomes[content.Biomes.IndexOf("grassland")].NameKey], info.Title);

        foreach (BuildingStall stall in Enum.GetValues(typeof(BuildingStall)))
        {
            if (TileHover.StallKey(stall) is { } key)
            {
                Assert.DoesNotContain("~", loc[key]);
                Assert.NotEqual(new Rgba(0, 0, 0, 0), CivDle.Logic.Scene.BuildingGeometry.StallColor(stall));
            }
        }
    }
}
