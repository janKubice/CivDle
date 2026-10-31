using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Sim;
using CivDle.Core.Tests.Support;
using CivDle.Core.World;
using Xunit;

namespace CivDle.Core.Tests.Sim;

/// <summary>
/// Achievementy za hráče, ne za svět (kolonie, hvězdy galaxie, obchodní
/// trasy, výzvy): simulace dostane čísla účtu hotová a odemyká obvyklou
/// cestou; čísla se počítají z profilu a obsahu světů.
/// </summary>
public class AccountAchievementTests
{
    /// <summary>Kolik achievementů Steam povolí hře, která ještě neprošla prověřením.</summary>
    private const int SteamAchievementLimit = 100;

    private static readonly AchievementDef[] ColonyAchievement =
    {
        new("colony", new GoalCondition(MetricKind.Colonies, -1, 1), Hidden: true),
    };

    [Fact]
    public void AnAccountAchievementUnlocksOnlyWithTheAccountNumbers()
    {
        var content = TestContent.Build(achievements: ColonyAchievement);
        var sim = new Simulation(content, new UniformTerrain((byte)1));
        Tick(sim, 12);
        Assert.False(sim.IsAchievementUnlocked(0), "bez čísel účtu je kolonií nula");

        sim.SetAccountMetrics(new AccountMetrics(Colonies: 1, 0, 0, 0, 0));
        Tick(sim, 12);

        Assert.True(sim.IsAchievementUnlocked(0));
        Assert.True(sim.TryDequeueNotification(out var note));
        Assert.Equal(NotificationKind.AchievementUnlocked, note.Kind);
    }

    [Fact]
    public void TheAccountIsMeasuredFromTheProfileAndTheWorlds()
    {
        var home = TestData.LoadRealContent();
        var galaxy = new GalaxyContent(TestData.RealDataDirectory, Array.Empty<ModPackage>(), home);
        var profile = new PlayerProfile();
        profile.RecordWorld(WorldScope.HomeId, Array.Empty<string>(), Array.Empty<string>(), 1000, 0);
        profile.RecordWorld("dune", new[] { "dune_star_settled", "dune_star_master" }, Array.Empty<string>(), 25_000, 1);
        profile.RecordWorld("frost", new[] { "frost_star_settled" }, Array.Empty<string>(), 5000, 0);
        profile.RecordWorld("smazany_svet", new[] { "x_star" }, Array.Empty<string>(), 1, 0); // mod ho odebral
        profile.MarkChallengeWon("first_thousand");
        profile.MarkChallengeWon("neexistujici");

        var metrics = AccountProgress.Measure(profile, galaxy, state: null, home.Scenarios);

        Assert.Equal(2, metrics.Colonies); // Domovina ani neznámý svět se nepočítají
        Assert.Equal(3, metrics.GalaxyStars);
        Assert.Equal(1, metrics.MasterStars); // mistrovskou pozná obsah světa (skupina úkolu)
        Assert.Equal(0, metrics.TradeRoutes);
        Assert.Equal(1, metrics.ChallengesWon);
    }

    [Fact]
    public void AnAccountMetricBelongsOnlyToAchievements()
    {
        // Úkol, který by závisel na tom, kdo hraje, ne na světě, je chyba dat.
        string dir = Path.Combine(AppContext.BaseDirectory, "tmp-account-metric", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            CopyData(TestData.RealDataDirectory, dir);
            string quests = Path.Combine(dir, "quests.json");
            string text = File.ReadAllText(quests);
            int at = text.IndexOf("\"metric\":", StringComparison.Ordinal);
            int end = text.IndexOf(',', at);
            File.WriteAllText(quests, text[..at] + "\"metric\": \"colonies\"" + text[end..]);

            var error = Assert.Throws<ContentLoadException>(() => new ContentLoader().LoadFrom(dir));
            Assert.Contains("colonies", error.Message);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void TheGameStaysWithinSteamsAchievementLimit()
    {
        // Steam povolí nové hře nejvýš 100 achievementů (víc až po prověření);
        // přes limit by se zbytek do Steamworks nedal zadat.
        var content = TestData.LoadRealContent();

        Assert.True(content.Achievements.Count <= SteamAchievementLimit, $"{content.Achievements.Count} achievementů, limit Steamu je {SteamAchievementLimit}");
    }

    [Fact]
    public void GalaxyAchievementsTravelToTheColonies()
    {
        // Hvězda se získá na kolonii — achievement za ni se musí odemknout tam,
        // ne až po návratu domů. Achievementy Domoviny na kolonii nepatří.
        var home = TestData.LoadRealContent();
        var galaxy = new GalaxyContent(TestData.RealDataDirectory, Array.Empty<ModPackage>(), home);
        var dune = galaxy.For("dune");

        Assert.True(dune.Achievements.TryIndexOf("star_collector", out _));
        Assert.True(dune.Achievements.TryIndexOf("first_challenge", out _));
        Assert.False(dune.Achievements.TryIndexOf("settler", out _));
        for (int i = 0; i < dune.Achievements.Count; i++)
        {
            Assert.True(MetricKinds.IsAccount(dune.Achievements[i].Condition.Kind), dune.Achievements[i].Id);
        }
    }

    private static void Tick(Simulation sim, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            sim.Tick();
        }
    }

    private static void CopyData(string from, string to)
    {
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
