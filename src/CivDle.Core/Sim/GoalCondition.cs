namespace CivDle.Core.Sim;

/// <summary>
/// Druh sledované metriky pro cíle a achievementy. Data (JSON) říkají JEN „co"
/// (metrika + práh), kód říká „jak" (jak metriku přečíst a porovnat) — žádná
/// logika ani vzorce v datech (viz CLAUDE.md, data-driven pravidlo).
/// </summary>
public enum MetricKind
{
    /// <summary>Aktuální počet obyvatel.</summary>
    Population,

    /// <summary>Kapacita bydlení (základna + domy).</summary>
    HousingCapacity,

    /// <summary>Kumulativně nasbíráno suroviny klikáním (<see cref="GoalCondition.Param"/> = index suroviny).</summary>
    Harvested,

    /// <summary>Aktuální zásoba suroviny (<see cref="GoalCondition.Param"/> = index suroviny).</summary>
    ResourceStock,

    /// <summary>Celkový počet postavených budov.</summary>
    TotalBuildings,

    /// <summary>Počet budov daného typu (<see cref="GoalCondition.Param"/> = index definice budovy).</summary>
    BuildingOfType,

    /// <summary>Je technologie vyzkoumaná? (<see cref="GoalCondition.Param"/> = index technologie; práh 1).</summary>
    ResearchedTech,

    /// <summary>Počet Vzestupů (prestige).</summary>
    AscensionLevel,

    /// <summary>Pořadové číslo herního dne.</summary>
    DayNumber,

    /// <summary>Počet zasazených (obnovitelných) uzlů na mapě — sázení jako sledovaná činnost.</summary>
    PlantedNodes,

    /// <summary>Kolik dlaždic hráč přetvořil terraformací.</summary>
    TerraformedTiles,

    /// <summary>Kolik bloků 2×2 hráč sloučil v jednu velkou budovu.</summary>
    MergedBuildings,

    /// <summary>Kolik divů světa už město dostavělo.</summary>
    WondersCompleted,

    /// <summary>Kolik modliteb hráč pronesl (víra).</summary>
    Prayers,

    /// <summary>Kolik cizích měst se stalo součástí říše.</summary>
    CitiesJoined,

    /// <summary>Kolik kusů světa hráč odhalil z mlhy.</summary>
    Explored,

    /// <summary>Kolik sídel má aspoň danou hodnost (<see cref="GoalCondition.Param"/> = index hodnosti).</summary>
    SettlementsOfRank,

    /// <summary>Kolik <b>různých</b> megastruktur stojí dostavěných.</summary>
    Megastructures,

    /// <summary>Stupeň velkého díla.</summary>
    GrandWorkStage,

    /// <summary>Kolik družic je na oběžné dráze.</summary>
    Satellites,

    /// <summary>Kolik kontraktů město v tomhle měřítku splnilo.</summary>
    ContractsCompleted,

    /// <summary>
    /// Čistota vzduchu nad městem 0–100 (100 = žádný kouř). Obrácené
    /// znečištění, protože podmínky jsou vždy „metrika ≥ práh".
    /// </summary>
    AirQuality,

    /// <summary>Kolik vln obrany už přišlo (a město je přečkalo).</summary>
    DefenceWaves,

    /// <summary>
    /// Kolik dokončených projektů (staveb po stupních) stojí; s parametrem jen
    /// daného typu budovy (Hvězdná brána).
    /// </summary>
    ProjectsCompleted,

    /// <summary>
    /// Kolik přírodních jevů (písečných bouří) přešlo přes stojící město, aniž
    /// by cokoli zasypaly — mistrovství pravidla světa (★★ Duny).
    /// </summary>
    CalmHazards,

    /// <summary>
    /// Kolik polárních nocí (nejkratší období světa) město přečkalo bez jediné
    /// zamrzlé budovy — mistrovství pravidla Mrazu (★★).
    /// </summary>
    WarmWinters,

    /// <summary>Kolik dlaždic láva proměnila v novou zem (✦ Výhně).</summary>
    LavaLand,

    // ----- metriky účtu: nečtou se ze světa, ale z profilu hráče a galaxie -----
    // Simulace je dostane hotové (Simulation.SetAccountMetrics) a smí je mít
    // jen achievementy — úkol nebo zakázka by na nich závisely na tom, kdo hraje.

    /// <summary>Kolik světů galaxie hráč osídlil (mimo Domovinu).</summary>
    Colonies,

    /// <summary>Kolik hvězd světů hráč získal celkem (hvězdy i mistrovské).</summary>
    GalaxyStars,

    /// <summary>Kolik mistrovských hvězd (✦) hráč získal.</summary>
    MasterStars,

    /// <summary>Kolik obchodních tras mezi světy právě vede.</summary>
    TradeRoutes,

    /// <summary>Kolik různých výzev (scénářů) hráč dohrál.</summary>
    ChallengesWon,
}

/// <summary>Rozlišení metrik (kde se čtou, kdo je smí používat).</summary>
public static class MetricKinds
{
    /// <summary>Je to metrika účtu (profil, galaxie), ne světa? Smí ji mít jen achievement.</summary>
    public static bool IsAccount(MetricKind kind) => kind >= MetricKind.Colonies;
}

/// <summary>
/// Podmínka cíle/achievementu: metrika ≥ práh. Odkazy (surovina/budova/tech) jsou
/// už přeložené na indexy při načtení dat (definice vs. instance). Neměnná.
/// </summary>
/// <param name="Kind">Kterou metriku sledovat.</param>
/// <param name="Param">Doplňující index (surovina/budova/tech), nebo −1.</param>
/// <param name="Target">Práh, při kterém je podmínka splněná (metrika ≥ práh).</param>
public readonly record struct GoalCondition(MetricKind Kind, int Param, long Target);
