using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Texty HUD (převod <c>RefreshHudTexts</c>): kdy řádek mlčí, kdy zčervená,
/// kdy se ukáže strop — a že se nikde neobjeví chybějící klíč.
/// </summary>
public class HudTextTests
{
    [Fact]
    public void AFreshTownShowsPopulationButNotMechanicsItHasNotMet()
    {
        var (content, loc, sim) = NewWorld();

        Assert.True(HudText.Population(loc, sim).IsVisible);
        Assert.False(HudText.Pollution(loc, sim).IsVisible, "čistý vzduch není o čem mluvit");
        Assert.False(HudText.Power(loc, sim).IsVisible, "bez spotřebičů není co hlásit");
        Assert.False(HudText.Currencies(loc, sim).IsVisible, "nula bodů na startu je jen šum");
        Assert.False(HudText.Frontier(loc, sim).IsVisible, "obrana mimo režim obrany nemá řádek");
        Assert.False(HudText.IdleBuildings(loc, sim).IsVisible);
    }

    [Fact]
    public void TheCityCardNamesTheTownAndShowsMoodAndSeasonAsIcons()
    {
        var (_, loc, sim) = NewWorld();

        Assert.False(string.IsNullOrWhiteSpace(HudText.CityName(loc, sim)));
        Assert.StartsWith("ui.mood.", HudText.MoodIcon(sim));
        Assert.Contains(HudText.MoodIcon(sim), new[] { "ui.mood.happy", "ui.mood.neutral", "ui.mood.sad" });
        if (sim.CurrentSeason is { } season)
        {
            Assert.Equal($"ui.season.{season.Id}", HudText.SeasonIcon(sim));
        }

        // Lidé bez slova (ikona vedle říká, co to je); celá věta v bublině.
        var population = HudText.Population(loc, sim);
        Assert.DoesNotContain(":", population.Text);
        Assert.False(string.IsNullOrEmpty(population.Tooltip));
    }

    [Fact]
    public void ThePrestigeCurrencyAppearsWithTheFirstPoint()
    {
        var (_, loc, sim) = NewWorld();
        sim.DebugGrantPrestigePoints(3);

        var line = HudText.Currencies(loc, sim);
        Assert.True(line.IsVisible);
        Assert.Contains(Numbers.Format(3), line.Text);
    }

    [Fact]
    public void TheTierShowsItsCapOnlyWhenTheTownHitsIt()
    {
        var (content, loc, sim) = NewWorld();
        var growing = HudText.Tier(content, loc, sim, isDemo: false);
        Assert.Equal(UiPalette.Accent, growing.Color);
        Assert.DoesNotContain(Numbers.Format(sim.PopulationCap), growing.Text);

        // Bydlení i lidé až ke stropu měřítka.
        int house = content.Buildings.IndexOf("house");
        for (int i = 0; i < 400 && sim.HousingCapacity < sim.PopulationCap; i++)
        {
            sim.TryPlaceBuildingFree(house, sim.CityCenterX + (i % 20) * 2, sim.CityCenterY + 10 + (i / 20) * 2);
        }

        sim.DebugAddPopulation(sim.PopulationCap);
        Assert.True(sim.IsAtScaleCap, "test musí dojít ke stropu měřítka");

        var capped = HudText.Tier(content, loc, sim, isDemo: false);
        Assert.Equal(UiPalette.TextBright, capped.Color);
        Assert.Contains(Numbers.Format(sim.PopulationCap), capped.Text);
        Assert.Equal(UiPalette.Warn, HudText.Tier(content, loc, sim, isDemo: true).Color);
    }

    [Fact]
    public void HappinessExplainsItselfInTheTooltip()
    {
        var (content, loc, sim) = NewWorld();
        if (!content.Gameplay.Happiness.IsEnabled)
        {
            return;
        }

        var line = HudText.Happiness(content, loc, sim);
        Assert.True(line.IsVisible);
        Assert.False(string.IsNullOrEmpty(line.Tooltip));
    }

    [Theory]
    [InlineData(0.25, "+25")]
    [InlineData(-0.12, "-12")]
    [InlineData(0.0, "0")]
    public void HappinessPointsCarryTheirSign(double value, string expected)
    {
        Assert.Equal(expected, HudText.Points(value));
    }

    [Fact]
    public void NoHudLineIsMissingAKeyInAnyLanguage()
    {
        var (content, _, sim) = NewWorld();
        sim.DebugGrantPrestigePoints(2);
        for (int language = 0; language < content.Languages.Count; language++)
        {
            var loc = new Localization(content.Languages, content.Languages[language].Id);
            var lines = new[]
            {
                HudText.Population(loc, sim), HudText.Era(content, loc, sim), HudText.NextEra(content, loc, sim),
                HudText.Tier(content, loc, sim, false), HudText.Currencies(loc, sim), HudText.Weather(content, loc, sim),
                HudText.Hazard(content, loc, sim), HudText.Season(loc, sim), HudText.Tools(content, loc, sim),
                HudText.Happiness(content, loc, sim), HudText.Day(loc, sim), HudText.Contracts(loc, sim),
            };
            foreach (var line in lines)
            {
                Assert.DoesNotContain("~", line.Text);
                Assert.DoesNotContain("~", line.Tooltip ?? string.Empty);
            }

            Assert.DoesNotContain("~", HudText.Festival(loc, sim).Tooltip);
        }
    }

    [Fact]
    public void EveryNotificationKindHasAColour()
    {
        foreach (NotificationKind kind in Enum.GetValues(typeof(NotificationKind)))
        {
            Assert.NotEqual(0, HudText.NotificationColor(kind).A);
        }
    }

    internal static (GameContent Content, Localization Loc, Simulation Sim) NewWorld()
    {
        var content = LoadContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        return (content, new Localization(content.Languages, "cs"), sim);
    }

    internal static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
}
