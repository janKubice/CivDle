using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Modlitba čekající na cíl: pronese se jednou, na dlaždici, kam hráč
/// klikl, a pak už nečeká — jinak by druhý klik do mapy přivolal druhý
/// meteorit, za který hráč nezaplatil vědomě.
/// </summary>
public sealed class PrayerTargetingTests
{
    [Fact]
    public void APendingPrayerIsSpokenOnceOnTheClickedTile()
    {
        var (content, sim) = Town();
        // Potopa: nejdražší rána, na kterou stačí plný sklad víry na začátku hry.
        int deluge = content.Faith.Prayers.IndexOf("deluge");
        sim.DebugFillStorages();
        long before = sim.PrayerCount;
        var targeting = new PrayerTargeting();

        targeting.Start(deluge, 1);
        Assert.True(targeting.IsActive);
        Assert.Equal(1, targeting.Strength);

        var outcome = targeting.Resolve(sim, 12, 14);

        Assert.NotEqual(PrayerOutcome.Unavailable, outcome);
        Assert.NotEqual(PrayerOutcome.NotEnoughFaith, outcome);
        Assert.Equal(before + 1, sim.PrayerCount);
        Assert.False(targeting.IsActive);

        // Druhý klik už nic nepronese.
        Assert.Equal(PrayerOutcome.Unavailable, targeting.Resolve(sim, 12, 14));
        Assert.Equal(before + 1, sim.PrayerCount);
    }

    [Fact]
    public void CancellingSaysWhetherSomethingWasWaiting()
    {
        var targeting = new PrayerTargeting();
        Assert.False(targeting.Cancel());

        targeting.Start(0, 1);
        Assert.True(targeting.Cancel());
        Assert.False(targeting.IsActive);
    }

    [Fact]
    public void EveryHeardOutcomeHasATranslatedToast()
    {
        var (content, _) = Town();
        var loc = new Localization(content.Languages, content.Languages[0].Id);
        foreach (var outcome in new[] { PrayerOutcome.Answered, PrayerOutcome.Unanswered, PrayerOutcome.Strayed })
        {
            Assert.True(PrayerTargeting.OutcomeToast(outcome, out string key, out _));
            Assert.DoesNotContain("~", loc[key]);
        }

        Assert.False(PrayerTargeting.OutcomeToast(PrayerOutcome.NotEnoughFaith, out _, out _));
    }

    private static (GameContent Content, Simulation Sim) Town()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        byte land = 0;
        while (content.Biomes[land].IsWater)
        {
            land++;
        }

        return (content, new Simulation(content, new UniformTerrain(land)));
    }
}
