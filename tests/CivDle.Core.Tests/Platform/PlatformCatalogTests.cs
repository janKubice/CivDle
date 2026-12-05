using CivDle.Core.Platform;
using CivDle.Core.Sim;
using CivDle.Core.Tests.Support;
using CivDle.Core.World;
using Xunit;

namespace CivDle.Core.Tests.Platform;

/// <summary>
/// Most mezi hrou a platformou.
///
/// <para>Steamworks jména jsou řetězce, které překladač nezkontroluje — překlep
/// znamená achievement, který se tiše nikdy neodemkne, a to se pozná až po
/// vydání. Testy proto ověřují, že jména, kterými hra volá, sedí s tím, co je
/// vygenerované do <c>docs/steam/generated/</c> a zadané ve Steamworks.</para>
/// </summary>
public class PlatformCatalogTests
{
    [Fact]
    public void ApiNamesFollowTheConventionTheGeneratedCsvUses()
    {
        // Generátor CSV dělá totéž; kdyby se tyhle dva rozešly, hra by odemykala
        // achievementy, které ve Steamworks neexistují.
        Assert.Equal("ACH_WOODCUTTER", PlatformCatalog.AchievementApiName("woodcutter"));
        Assert.Equal("ACH_FIRST_STEPS", PlatformCatalog.AchievementApiName("first_steps"));
    }

    [Fact]
    public void EveryRealAchievementGetsAUniqueApiName()
    {
        var content = TestData.LoadRealContent();
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var achievement in content.Achievements.All)
        {
            Assert.True(
                names.Add(PlatformCatalog.AchievementApiName(achievement.Id)),
                $"dvě achievement ID dávají stejné API jméno: {achievement.Id}");
        }

        Assert.Equal(content.Achievements.Count, names.Count);
    }

    [Fact]
    public void LeaderboardIdsAreUnique()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var board in PlatformCatalog.Leaderboards)
        {
            Assert.True(ids.Add(board.Id), $"duplicitní ID žebříčku: {board.Id}");
        }
    }

    [Fact]
    public void OnlySpeedLeaderboardsAreAscending()
    {
        // Špatný směr řazení znamená žebříček, kde vyhrává nejhorší výsledek —
        // a opravit se to po vydání nedá bez smazání všech skóre.
        foreach (var board in PlatformCatalog.Leaderboards)
        {
            bool speed = board.Id.Contains("FASTEST", StringComparison.Ordinal);
            Assert.Equal(speed, board.Ascending);
            Assert.Equal(speed, board.IsTime);
        }
    }

    [Fact]
    public void PushingStatsAndScoresFromAFreshGameDoesNotThrow()
    {
        var sim = new Simulation(TestContent.Build(), new UniformTerrain(1));
        var platform = new LocalPlatformServices(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));

        PlatformCatalog.PushStats(platform, sim);
        PlatformCatalog.PushScores(platform, sim);

        Assert.Equal(sim.Buildings.Length, platform.GetStat(PlatformCatalog.StatTotalBuildings));
        Assert.Equal(1.0, platform.GetStat(PlatformCatalog.StatTotalPower), 3);
    }

    [Fact]
    public void ScoresAreNotSubmittedWhenLeaderboardsAreBlocked()
    {
        // S modem se do sdílených žebříčků posílat nesmí — čísla z upravených
        // dat by je znehodnotila a zpětně se to vzít nedá.
        var sim = new Simulation(TestContent.Build(), new UniformTerrain(1));
        var platform = new BlockedPlatform();

        PlatformCatalog.PushScores(platform, sim);

        Assert.Empty(platform.Submitted);
    }

    [Fact]
    public void EveryChallengeHasItsOwnSpeedBoard()
    {
        var content = TestData.LoadRealContent();
        var boards = PlatformCatalog.ChallengeBoards(content.Scenarios);

        Assert.Equal(content.Scenarios.Count, boards.Count);
        var ids = new HashSet<string>(PlatformCatalog.Leaderboards.Select(b => b.Id), StringComparer.Ordinal);
        foreach (var board in boards)
        {
            Assert.True(ids.Add(board.Id), $"duplicitní ID žebříčku: {board.Id}");
            Assert.True(board.Ascending && board.IsTime, "u výzvy vyhrává nejkratší čas");
            Assert.True(board.Id.Length <= 128, "Steam bere jméno žebříčku do 128 znaků");
        }

        Assert.Equal("LB_CHALLENGE_FIRST_THOUSAND", PlatformCatalog.ChallengeBoardId("first_thousand"));
    }

    [Fact]
    public void AWonChallengeSubmitsItsGameTime()
    {
        var content = TestData.LoadRealContent();
        var scenario = content.Scenarios[0];
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        var platform = new RecordingPlatform();

        PlatformCatalog.SubmitChallengeWin(platform, sim);
        Assert.Empty(platform.Scores); // není to výzva

        var challenge = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        challenge.StartScenario(0);
        for (int i = 0; i < 50; i++)
        {
            challenge.Tick();
        }

        PlatformCatalog.SubmitChallengeWin(platform, challenge);
        Assert.Empty(platform.Scores); // výzva neskončila

        challenge.SetPopulationForTest(scenario.Goal.Target + 1);
        for (int i = 0; i < 20 && challenge.ScenarioResult != ScenarioOutcome.Won; i++)
        {
            challenge.Tick();
        }

        Assert.Equal(ScenarioOutcome.Won, challenge.ScenarioResult);
        long wonAt = challenge.ScenarioWonTick;
        for (int i = 0; i < 30; i++)
        {
            challenge.Tick(); // zápis přijde až po chvíli — čas je okamžik výhry
        }

        PlatformCatalog.SubmitChallengeWin(platform, challenge);
        var (id, score) = Assert.Single(platform.Scores);
        Assert.Equal(PlatformCatalog.ChallengeBoardId(scenario.Id), id);
        Assert.Equal(wonAt * 100, score);
        Assert.True(score >= 5000, "herní čas z tiků (50+ tiků = 5+ s)");
    }

    [Fact]
    public void OnlyTheFirstAscensionOfAPlainRunIsTimed()
    {
        var content = TestData.LoadRealContent();
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        for (int i = 0; i < 30; i++)
        {
            sim.Tick();
        }

        var platform = new RecordingPlatform();
        long runMs = PlatformCatalog.GameMilliseconds(sim);
        Assert.Equal(3000, runMs);
        PlatformCatalog.SubmitFirstAscension(platform, sim, runMs);
        Assert.Empty(platform.Scores); // ještě nevzestoupil

        sim.SetPopulationForTest(sim.AscensionRequirement());
        Assert.Equal(PlacementResult.Ok, sim.TryAscend());
        PlatformCatalog.SubmitFirstAscension(platform, sim, runMs);
        Assert.Equal((PlatformCatalog.BoardFastestAscension, 3000L), Assert.Single(platform.Scores));

        var blocked = new BlockedPlatform();
        PlatformCatalog.SubmitFirstAscension(blocked, sim, runMs);
        Assert.Empty(blocked.Submitted);
    }

    [Fact]
    public void BigValuesFitIntoSteamsThirtyTwoBits()
    {
        // Populace pozdní hry přeroste int32; přetečení by z rekordu udělalo
        // záporné číslo na konci žebříčku.
        Assert.Equal(int.MaxValue, LeaderboardScores.ToPlatform(LeaderboardScale.Count, 10_000_000_000));
        Assert.Equal(1234, LeaderboardScores.ToPlatform(LeaderboardScale.Count, 1234));
        Assert.Equal(90_000, LeaderboardScores.ToPlatform(LeaderboardScale.Milliseconds, 90_000));

        // Síla ×N jde o řády: logaritmus drží pořadí i pro obří čísla.
        int small = LeaderboardScores.ToPlatform(LeaderboardScale.Logarithmic, 1_000);
        int huge = LeaderboardScores.ToPlatform(LeaderboardScale.Logarithmic, long.MaxValue);
        Assert.Equal(3000, small);
        Assert.True(huge > small && huge > 0);
        Assert.Equal(1_000, LeaderboardScores.FromPlatform(LeaderboardScale.Logarithmic, small));
        long back = LeaderboardScores.FromPlatform(LeaderboardScale.Logarithmic, LeaderboardScores.ToPlatform(LeaderboardScale.Logarithmic, 5_400_000));
        Assert.InRange(back, 5_390_000, 5_410_000);
        Assert.Equal(LeaderboardScale.Logarithmic, PlatformCatalog.Leaderboards.Single(b => b.Id == "LB_TOTAL_POWER").Scale);
    }

    [Fact]
    public void TheAccountGoesToStatsAndTheStarBoard()
    {
        var platform = new RecordingPlatform();

        PlatformCatalog.PushAccount(platform, new AccountMetrics(Colonies: 3, GalaxyStars: 7, MasterStars: 1, TradeRoutes: 2, ChallengesWon: 4));

        Assert.Equal(3, platform.Stats[PlatformCatalog.StatColonies]);
        Assert.Equal(7, platform.Stats[PlatformCatalog.StatGalaxyStars]);
        Assert.Equal(4, platform.Stats[PlatformCatalog.StatChallengesWon]);
        Assert.Equal((PlatformCatalog.BoardGalaxyStars, 7L), Assert.Single(platform.Scores));
    }

    [Fact]
    public void EveryPushedStatIsInTheList()
    {
        // Seznam statistik je podklad pro Steamworks; co hra posílá a v seznamu
        // chybí, Steam tiše zahodí.
        var sim = new Simulation(TestContent.Build(), new UniformTerrain(1));
        var platform = new RecordingPlatform();
        PlatformCatalog.PushStats(platform, sim);
        PlatformCatalog.PushAccount(platform, default);

        var known = PlatformCatalog.Stats.Select(s => s.ApiName).ToHashSet(StringComparer.Ordinal);
        foreach (string stat in platform.Stats.Keys)
        {
            Assert.Contains(stat, known);
        }
    }

    [Fact]
    public void EveryListedStatIsActuallyWritten()
    {
        // Opačný směr: statistika zadaná ve Steamworks, kterou hra nikdy
        // nezapíše, zůstane hráčům navždy na nule (tak dopadl odehraný čas).
        var sim = new Simulation(TestContent.Build(), new UniformTerrain(1));
        var platform = new RecordingPlatform();
        PlatformCatalog.PushStats(platform, sim);
        PlatformCatalog.PushAccount(platform, default);
        PlatformCatalog.PushPlaytime(platform, 90);

        foreach (var (apiName, _) in PlatformCatalog.Stats)
        {
            Assert.True(platform.Stats.ContainsKey(apiName), $"{apiName} se nikde nezapisuje");
        }
    }

    [Fact]
    public void PlaytimeGoesToItsStatInWholeSeconds()
    {
        var platform = new RecordingPlatform();

        PlatformCatalog.PushPlaytime(platform, 3725.9);

        Assert.Equal(3725L, platform.Stats[PlatformCatalog.StatPlaytimeSeconds]);
    }

    /// <summary>Platforma, která si zapíše, co dostala.</summary>
    private sealed class RecordingPlatform : IPlatformServices
    {
        public List<(string Id, long Score)> Scores { get; } = new();

        public Dictionary<string, double> Stats { get; } = new(StringComparer.Ordinal);

        public bool IsAvailable => true;

        public bool HasOnlineLeaderboards => true;

        public string PlayerName => "test";

        public bool LeaderboardsAllowed => true;

        public void UnlockAchievement(string apiName) { }

        public bool IsAchievementUnlocked(string apiName) => false;

        public void SetStat(string apiName, long value) => Stats[apiName] = value;

        public void SetStat(string apiName, double value) => Stats[apiName] = value;

        public double GetStat(string apiName) => Stats.GetValueOrDefault(apiName);

        public void SubmitScore(string leaderboardId, long score) => Scores.Add((leaderboardId, score));

        public IReadOnlyList<LeaderboardEntry> TopScores(string leaderboardId, int count) =>
            Array.Empty<LeaderboardEntry>();

        public long? PersonalBest(string leaderboardId) => null;

        public IReadOnlyList<WorkshopItem> WorkshopItems() => Array.Empty<WorkshopItem>();

        public IReadOnlyList<string> SubscribedModDirectories() => Array.Empty<string>();

        public void Flush() { }
    }

    /// <summary>Platforma, která žebříčky zakazuje — jinak se chová jako lokální.</summary>
    private sealed class BlockedPlatform : IPlatformServices
    {
        public List<string> Submitted { get; } = new();

        public bool IsAvailable => true;

        public bool HasOnlineLeaderboards => true;

        public string PlayerName => "test";

        public bool LeaderboardsAllowed => false;

        public void UnlockAchievement(string apiName) { }

        public bool IsAchievementUnlocked(string apiName) => false;

        public void SetStat(string apiName, long value) { }

        public void SetStat(string apiName, double value) { }

        public double GetStat(string apiName) => 0;

        public void SubmitScore(string leaderboardId, long score) => Submitted.Add(leaderboardId);

        public IReadOnlyList<LeaderboardEntry> TopScores(string leaderboardId, int count) =>
            Array.Empty<LeaderboardEntry>();

        public long? PersonalBest(string leaderboardId) => null;

        public IReadOnlyList<WorkshopItem> WorkshopItems() => Array.Empty<WorkshopItem>();

        public IReadOnlyList<string> SubscribedModDirectories() => Array.Empty<string>();

        public void Flush() { }
    }
}
