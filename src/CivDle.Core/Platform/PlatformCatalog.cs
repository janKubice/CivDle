using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Core.Platform;

/// <summary>
/// Jeden žebříček: jak se jmenuje u platformy, čím se plní a jak se zobrazuje.
/// </summary>
/// <param name="Id">API jméno u platformy (musí sedět se Steamworks).</param>
/// <param name="LabelKey">Lokalizační klíč nadpisu.</param>
/// <param name="Ascending">Je nižší lepší? (Rychlostní žebříčky ano.)</param>
/// <param name="IsTime">Je hodnota čas v milisekundách? (Formátuje se jinak než počet.)</param>
/// <param name="Logarithmic">Roste hodnota o řády (×N)? Do Steamu jde jako logaritmus (<see cref="LeaderboardScale"/>).</param>
public sealed record LeaderboardDef(string Id, string LabelKey, bool Ascending = false, bool IsTime = false, bool Logarithmic = false)
{
    /// <summary>Jak se hodnota vejde do 32bitového skóre Steamu.</summary>
    public LeaderboardScale Scale =>
        IsTime ? LeaderboardScale.Milliseconds : Logarithmic ? LeaderboardScale.Logarithmic : LeaderboardScale.Count;
}

/// <summary>
/// Most mezi simulací a platformou: <b>jediné místo, kde jsou API jména</b>
/// achievementů, statistik a žebříčků.
///
/// <para>Proč jedno místo: Steamworks jména jsou řetězce, které se nedají
/// zkontrolovat překladačem. Kdyby byly roztroušené po kódu, jeden překlep by
/// znamenal achievement, který se tiše nikdy neodemkne — a to je chyba, kterou
/// najdeš až po vydání. Takhle jsou pohromadě a dají se ověřit testem proti
/// vygenerovanému CSV.</para>
///
/// <para>Vrstva: jádro, čte ze simulace, nezapisuje do ní.</para>
/// </summary>
public static class PlatformCatalog
{
    /// <summary>Z herního ID achievementu udělá API jméno u platformy.</summary>
    public static string AchievementApiName(string achievementId) =>
        "ACH_" + achievementId.ToUpperInvariant();

    // ----- statistiky -----

    public const string StatPeakPopulation = "STAT_PEAK_POPULATION";
    public const string StatTotalBuildings = "STAT_TOTAL_BUILDINGS";
    public const string StatAscensions = "STAT_ASCENSIONS";
    public const string StatLegacies = "STAT_LEGACIES";
    public const string StatGrandWorkStage = "STAT_GRAND_WORK_STAGE";
    public const string StatTotalPower = "STAT_TOTAL_POWER";
    public const string StatTechsResearched = "STAT_TECHS_RESEARCHED";
    public const string StatCitiesAbsorbed = "STAT_CITIES_ABSORBED";
    public const string StatTilesExplored = "STAT_TILES_EXPLORED";
    public const string StatPlaytimeSeconds = "STAT_PLAYTIME_SECONDS";
    public const string StatColonies = "STAT_COLONIES";
    public const string StatGalaxyStars = "STAT_GALAXY_STARS";
    public const string StatChallengesWon = "STAT_CHALLENGES_WON";

    /// <summary>Všechny statistiky (jméno u platformy, je to desetinné číslo?) — podklad pro Steamworks.</summary>
    public static IReadOnlyList<(string ApiName, bool IsFloat)> Stats { get; } = new[]
    {
        (StatPeakPopulation, false), (StatTotalBuildings, false), (StatAscensions, false), (StatLegacies, false),
        (StatGrandWorkStage, false), (StatTotalPower, true), (StatTechsResearched, false), (StatCitiesAbsorbed, false),
        (StatTilesExplored, false), (StatPlaytimeSeconds, false), (StatColonies, false), (StatGalaxyStars, false),
        (StatChallengesWon, false),
    };

    public const string BoardFastestAscension = "LB_FASTEST_ASCENSION";
    public const string BoardGalaxyStars = "LB_GALAXY_STARS";

    /// <summary>
    /// Žebříčky, které hra nabízí (bez žebříčků výzev — <see cref="ChallengeBoards"/>).
    /// Pořadí je pořadí na obrazovce — nahoře to, co hráče zajímá nejvíc.
    /// </summary>
    public static IReadOnlyList<LeaderboardDef> Leaderboards { get; } = new[]
    {
        new LeaderboardDef("LB_TOTAL_POWER", "board.power", Logarithmic: true),
        new LeaderboardDef("LB_PEAK_POPULATION", "board.population"),
        new LeaderboardDef("LB_ASCENSIONS", "board.ascensions"),
        new LeaderboardDef("LB_LEGACIES", "board.legacies"),
        new LeaderboardDef("LB_GRAND_WORK", "board.grandWork"),
        new LeaderboardDef("LB_BUILDINGS", "board.buildings"),
        new LeaderboardDef("LB_CITIES_ABSORBED", "board.cities"),
        new LeaderboardDef("LB_TILES_EXPLORED", "board.explored"),
        new LeaderboardDef(BoardGalaxyStars, "board.galaxyStars"),
        new LeaderboardDef(BoardFastestAscension, "board.fastestAscension", Ascending: true, IsTime: true),
    };

    /// <summary>API jméno žebříčku výzvy (nejrychlejší dohrání).</summary>
    public static string ChallengeBoardId(string scenarioId) => "LB_CHALLENGE_" + scenarioId.ToUpperInvariant();

    /// <summary>
    /// Žebříček nejrychlejšího dohrání pro každou výzvu. Výzvy mají pevný seed
    /// a pravidla, takže se v nich poměřuje opravdu jen hra — čas se měří
    /// v herním čase (tiky), rychlost hry ani výkon počítače na něj nemají vliv.
    /// </summary>
    public static IReadOnlyList<LeaderboardDef> ChallengeBoards(ScenarioCatalog scenarios)
    {
        var boards = new LeaderboardDef[scenarios.Count];
        for (int i = 0; i < boards.Length; i++)
        {
            string id = scenarios[i].Id;
            boards[i] = new LeaderboardDef(ChallengeBoardId(id), "scenario." + id, Ascending: true, IsTime: true);
        }

        return boards;
    }

    /// <summary>Herní čas běhu v milisekundách (z tiků — nezávislý na rychlosti hry).</summary>
    public static long GameMilliseconds(Simulation simulation) => TicksToMilliseconds(simulation.TickCount);

    /// <summary>
    /// Nejrychlejší první Vzestup: volá se hned <b>po</b> úspěšném Vzestupu
    /// s herním časem změřeným těsně <b>před</b> ním (<see cref="GameMilliseconds"/>
    /// — Vzestup tiky nuluje). Jen první Vzestup čistého běhu: s Odkazem by start
    /// měl náskok a v žebříčku by se nepotkaly dvě stejné hry.
    /// </summary>
    public static void SubmitFirstAscension(IPlatformServices platform, Simulation simulation, long runMilliseconds)
    {
        if (simulation.AscensionLevel != 1 || simulation.LegacyDepth != 0 || simulation.Scenario != null
            || simulation.Sandbox || !platform.LeaderboardsAllowed || runMilliseconds <= 0)
        {
            return;
        }

        platform.SubmitScore(BoardFastestAscension, runMilliseconds);
    }

    /// <summary>
    /// Dohraná výzva → čas do jejího žebříčku (lepší čas přepíše horší). Čas je
    /// okamžik výhry (<see cref="Simulation.ScenarioWonTick"/>), ne chvíle
    /// zápisu; výzva načtená už dohraná se znovu neposílá.
    /// </summary>
    public static void SubmitChallengeWin(IPlatformServices platform, Simulation simulation)
    {
        if (simulation.Scenario is not { } scenario || simulation.ScenarioResult != ScenarioOutcome.Won
            || simulation.ScenarioWonTick < 0 || simulation.Sandbox || !platform.LeaderboardsAllowed)
        {
            return;
        }

        platform.SubmitScore(ChallengeBoardId(scenario.Id), TicksToMilliseconds(simulation.ScenarioWonTick));
    }

    private static long TicksToMilliseconds(long ticks) => (long)Math.Round(ticks * 1000.0 / Simulation.TicksPerSecond);

    /// <summary>Čísla účtu (kolonie, hvězdy, výzvy) do statistik a žebříčku hvězd.</summary>
    public static void PushAccount(IPlatformServices platform, AccountMetrics account)
    {
        platform.SetStat(StatColonies, account.Colonies);
        platform.SetStat(StatGalaxyStars, account.GalaxyStars);
        platform.SetStat(StatChallengesWon, account.ChallengesWon);
        if (platform.LeaderboardsAllowed)
        {
            platform.SubmitScore(BoardGalaxyStars, account.GalaxyStars);
        }
    }

    /// <summary>
    /// Odehraný čas hráče (reálný, součet všech her z profilu) do statistiky
    /// platformy — celé sekundy. Volá se s ukládáním profilu, ne každý snímek.
    /// </summary>
    public static void PushPlaytime(IPlatformServices platform, double totalPlaySeconds) =>
        platform.SetStat(StatPlaytimeSeconds, (long)Math.Floor(Math.Max(0, totalPlaySeconds)));

    /// <summary>
    /// Přepíše aktuální stav světa do statistik platformy.
    ///
    /// <para>Volá se na nízké frekvenci (ne každý tik) — je to zápis ven ze hry,
    /// ne součást simulace.</para>
    /// </summary>
    public static void PushStats(IPlatformServices platform, Simulation simulation)
    {
        // Ze statistik platformy se počítají achievementy, takže pískoviště
        // nesmí posílat ani je — jinak by se cesta kolem zavřených dveří
        // otevřela oknem.
        if (simulation.Sandbox)
        {
            return;
        }

        platform.SetStat(StatPeakPopulation, Math.Max(simulation.PeakPopulation, (long)simulation.Population));
        platform.SetStat(StatTotalBuildings, simulation.Buildings.Length);
        platform.SetStat(StatAscensions, simulation.AscensionLevel);
        platform.SetStat(StatLegacies, simulation.LegacyDepth);
        platform.SetStat(StatGrandWorkStage, simulation.GrandWorkStage);
        platform.SetStat(StatTotalPower, simulation.TotalPower());
        platform.SetStat(StatTechsResearched, simulation.ResearchedTechCount);
        platform.SetStat(StatCitiesAbsorbed, simulation.CitiesJoined);
        platform.SetStat(StatTilesExplored, simulation.Fog.ExploredChunks);
    }

    /// <summary>
    /// Pošle do žebříčků, co je právě dosažené.
    ///
    /// <para><see cref="IPlatformServices.LeaderboardsAllowed"/> se kontroluje
    /// tady, a ne u každého volajícího: zapomenout na tu podmínku by znamenalo
    /// čísla z modů ve sdíleném žebříčku, což se pak nedá vzít zpět.</para>
    /// </summary>
    public static void PushScores(IPlatformServices platform, Simulation simulation)
    {
        // Pískoviště má suroviny zadarmo, takže by v žebříčku přebilo každou
        // poctivě odehranou hru — a žebříček by tím skončil.
        if (simulation.Sandbox || !platform.LeaderboardsAllowed)
        {
            return;
        }

        platform.SubmitScore("LB_TOTAL_POWER", (long)Math.Min(simulation.TotalPower(), long.MaxValue / 2));
        platform.SubmitScore("LB_PEAK_POPULATION", Math.Max(simulation.PeakPopulation, (long)simulation.Population));
        platform.SubmitScore("LB_ASCENSIONS", simulation.AscensionLevel);
        platform.SubmitScore("LB_LEGACIES", simulation.LegacyDepth);
        platform.SubmitScore("LB_GRAND_WORK", simulation.GrandWorkStage);
        platform.SubmitScore("LB_BUILDINGS", simulation.Buildings.Length);
        platform.SubmitScore("LB_CITIES_ABSORBED", simulation.CitiesJoined);
        platform.SubmitScore("LB_TILES_EXPLORED", simulation.Fog.ExploredChunks);
    }
}
