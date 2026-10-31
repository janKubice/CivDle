namespace CivDle.Core.Content.Dto;

// Syrové tvary JSON souborů (1:1 s tím, co je na disku). Loader je zvaliduje
// a převede na runtime modely (Biome, BuildingDef, ...) — díky oddělení DTO/model
// zůstává zbytek kódu bez nullable polí a bez surových stringů.

/// <summary>Obsah souboru <c>data/biomes.json</c>.</summary>
public sealed record BiomesFileDto(int SchemaVersion, List<BiomeDto>? Biomes);

/// <summary>Jedna definice biomu tak, jak leží v JSON.</summary>
public sealed record BiomeDto(
    string? Id,
    string? MapColor,
    double ColorVariation,
    bool IsWater,
    double[]? DepthRange,
    double[]? ElevationRange,
    double[]? MoistureRange,
    double[]? TemperatureRange,
    ClickYieldDto? ClickYield,
    double ProductionMult,
    bool? Natural = null,
    bool Rocky = false,
    bool Void = false);

/// <summary>Výnos ručního kliknutí na biom tak, jak leží v JSON.</summary>
public sealed record ClickYieldDto(string? Resource, int Amount, int Charges, double RegrowSeconds);

/// <summary>Obsah souboru <c>data/resources.json</c>.</summary>
public sealed record ResourcesFileDto(int SchemaVersion, List<ResourceDto>? Resources);

/// <summary>Jedna surovina tak, jak leží v JSON.</summary>
public sealed record ResourceDto(string? Id, string? MapColor, double StartAmount, double BaseStorage, bool ImportOnly = false);

/// <summary>Obsah souboru <c>data/buildings.json</c>.</summary>
public sealed record BuildingsFileDto(int SchemaVersion, List<BuildingDto>? Buildings);

/// <summary>Jedna budova tak, jak leží v JSON.</summary>
public sealed record BuildingDto(
    string? Id,
    string? Category,
    string? MapColor,
    int[]? Footprint,
    int WorkerSlots,
    int HousingCapacity,
    Dictionary<string, int>? BuildCost,
    RecipeDto? Recipe,
    string[]? AllowedBiomes,
    Dictionary<string, int>? Storage,
    bool AutoBuild,
    bool? Buildable,
    string? UpgradesTo,
    Dictionary<string, int>? UpgradeCost,
    int PowerSupply,
    int PowerDemand,
    bool RequiresAdjacentWater,
    int ServiceValue,
    Dictionary<string, int>? Upkeep,
    string? MergesTo,
    Dictionary<string, int>? MergeCost,
    AdjacencyDto? Adjacency,
    int BuildTicks,
    int TerrainHarvestRadius,
    BuildingPollutionDto? Pollution,
    string? MinSettlementRank,
    BuildingMilestonesDto? Milestones,
    BuildingSpectacleDto? Spectacle,
    int ReforestRadius,
    int ScoutRadius,
    string? TerraformAction,
    int TerraformRadius,
    double? Paving,
    bool SubseaAnchor = false,
    DefenseDto? Defense = null,
    List<BuildStageDto>? Stages = null,
    RaftDto? Raft = null,
    BuildingSoundDto? Sound = null,
    int VisualHeight = 0,
    string? UnlockedBy = null,
    BuildingLookDto? Look = null,
    ProjectDto? Project = null,
    Dictionary<string, NetworkUseDto>? Networks = null,
    string? SupplyTime = null,
    Dictionary<string, int>? Shelter = null,
    double TradeCapacity = 0,
    bool Stilted = false,
    int FerryReach = 0,
    string? Lava = null,
    bool Forecasts = false,
    string? Flora = null);

/// <summary>Obsah souboru <c>hazards.json</c> (jen ve složce světa) — přírodní jevy.</summary>
public sealed record HazardsFileDto(int SchemaVersion, List<HazardDto>? Hazards);

/// <summary>Jeden přírodní jev tak, jak leží v JSON.</summary>
public sealed record HazardDto(
    string? Id,
    string? Behavior,
    double FirstAfterSeconds,
    double IntervalSeconds,
    double IntervalJitter,
    double WarningSeconds,
    double SweepSeconds,
    int BandTiles,
    double BurySeconds,
    string? Weather,
    double SolarDim = 1,
    int MinBuildings = 5,
    int CoastTiles = 0,
    string? MoundColor = null,
    string? Look = null,
    double PeriodSeconds = 0,
    string? FloodBiome = null,
    List<double>? FloodRange = null,
    double FlowSeconds = 0,
    int FlowLength = 0,
    double LavaSeconds = 0,
    string? VentBiome = null,
    string? CrustBiome = null,
    int SearchRadius = 40,
    string? NestBiome = null,
    string? BloomBiome = null,
    List<string>? SpreadOn = null,
    double SpreadChance = 0,
    int ActiveRadius = 0,
    double WrapSeconds = 0,
    double CalmGreenShare = 0);

/// <summary>Jak budova používá jednu síť (voda, teplo, vztlak) tak, jak leží v JSON.</summary>
public sealed record NetworkUseDto(int Supply, int Demand, int Relay, double CutoffBelow = 0);

/// <summary>Obsah souboru <c>data/networks.json</c>.</summary>
public sealed record NetworksFileDto(int SchemaVersion, List<NetworkTypeDto>? Networks);

/// <summary>Jeden druh sítě tak, jak leží v JSON.</summary>
public sealed record NetworkTypeDto(
    string? Id, int Range, string? Shortage, double CutoffBelow, string? OverlayColor,
    List<TerrainSourceDto>? TerrainSources = null, NetworkHousingDto? Housing = null,
    NetworkGroundDto? Ground = null, string? ShortageLook = null);

/// <summary>Stopa sítě na zemi tak, jak leží v JSON.</summary>
public sealed record NetworkGroundDto(string? Color, List<string>? On, double Density = 0.5);

/// <summary>Přírodní zdroj sítě tak, jak leží v JSON.</summary>
public sealed record TerrainSourceDto(string? Biome, double SupplyPerTile);

/// <summary>Dopad nedostatku sítě na bydlení tak, jak leží v JSON.</summary>
public sealed record NetworkHousingDto(double GrowthPenalty, double HappinessPenalty);

/// <summary>Stavba po stupních (projekt) tak, jak leží v JSON.</summary>
public sealed record ProjectDto(
    List<ProjectStageDto>? Stages, string? OnComplete, string? OnStage = null, int Radius = 0, string? ToBiome = null);

/// <summary>Jeden stupeň projektu tak, jak leží v JSON.</summary>
public sealed record ProjectStageDto(Dictionary<string, int>? Cost);

/// <summary>Vzhled budovy popsaný daty tak, jak leží v JSON.</summary>
public sealed record BuildingLookDto(
    string? Shape, string? Wall, string? Roof, string? Accent, string? Glow, List<string>? Features);

/// <summary>Zvuk okolí budovy tak, jak leží v JSON.</summary>
public sealed record BuildingSoundDto(string? Loop, double RadiusTiles, double Volume);

/// <summary>Plavení dřeva tak, jak leží v JSON.</summary>
public sealed record RaftDto(
    bool Drops, bool Catches, string? Resource, double Amount, int IntervalTicks, double CatchMultiplier);

/// <summary>Jedna fáze stavby tak, jak leží v JSON.</summary>
public sealed record BuildStageDto(double AtProgress, string Sprite);

/// <summary>Podívaná megastruktury tak, jak leží v JSON.</summary>
public sealed record BuildingSpectacleDto(string? Effect, double IntervalSeconds);

/// <summary>Milníky za počet budov tak, jak leží v JSON.</summary>
public sealed record BuildingMilestonesDto(int Every, double BonusPerStep, int MaxSteps);

/// <summary>
/// Dopad budovy na okolí tak, jak leží v JSON. Záporná čísla = čistička.
/// </summary>
public sealed record BuildingPollutionDto(double Air, double Water, double Soil);

/// <summary>Pravidlo bonusu za okolí budovy tak, jak leží v JSON.</summary>
public sealed record AdjacencyDto(
    string[]? Biomes,
    int Radius,
    double PerTile,
    double Max);

/// <summary>Výrobní recept budovy tak, jak leží v JSON.</summary>
public sealed record RecipeDto(
    Dictionary<string, int>? Input,
    Dictionary<string, int>? Output,
    int TimeTicks);


/// <summary>Obsah souboru <c>data/citizens.json</c>.</summary>
public sealed record CitizensFileDto(
    int SchemaVersion,
    List<string>? FirstNames,
    List<string>? Surnames,
    double GapSeconds,
    List<CitizenRequestDto>? Requests);

/// <summary>Jedna šablona prosby obyvatele tak, jak leží v JSON.</summary>
public sealed record CitizenRequestDto(
    string? Id,
    string? Building,
    Dictionary<string, int>? Cost,
    double DurationSeconds,
    GoalConditionDto? Requires);

/// <summary>Obsah souboru <c>data/settlement-ranks.json</c>.</summary>
public sealed record SettlementRanksFileDto(int SchemaVersion, List<SettlementRankDto>? Ranks);

/// <summary>Jeden stupeň sídla tak, jak leží v JSON.</summary>
public sealed record SettlementRankDto(string? Id, int MinBuildings);

/// <summary>Obsah souboru <c>data/districts.json</c>.</summary>
public sealed record DistrictsFileDto(int SchemaVersion, List<DistrictTypeDto>? Districts, List<DistrictStyleDto>? Styles = null);

/// <summary>Styl čtvrti tak, jak leží v JSON.</summary>
public sealed record DistrictStyleDto(
    string? Id, string? MapColor, string? Tint, string? NightColor, string? UnlockedBy, string[]? Districts);

/// <summary>Jeden druh čtvrti tak, jak leží v JSON.</summary>
public sealed record DistrictTypeDto(
    string? Id,
    string[]? Categories,
    int MinBuildings,
    int ClusterDistance,
    double SynergyPerBuilding,
    double SynergyMax,
    double PollutionMult,
    string? MapColor,
    string? Prop = null,
    double PropDensity = 0.0);

/// <summary>Obsah souboru <c>data/contracts.json</c>.</summary>
public sealed record ContractsFileDto(int SchemaVersion, ContractBoardDto? Board, List<ContractDto>? Contracts);

/// <summary>Nastavení nástěnky zakázek tak, jak leží v JSON.</summary>
public sealed record ContractBoardDto(int Slots, double RestockSeconds, double ScaleGrowth, double MaxScale, double? SoftGrowth = null);

/// <summary>Jedna šablona zakázky tak, jak leží v JSON.</summary>
public sealed record ContractDto(
    string? Id,
    string? Resource,
    int Amount,
    Dictionary<string, int>? Reward,
    double DurationSeconds,
    GoalConditionDto? Requires,
    int LegacyPoints = 0);

/// <summary>Obsah souboru <c>data/npc-cities.json</c>.</summary>
public sealed record NpcCitiesFileDto(
    int SchemaVersion,
    Dictionary<string, int>? GiftCost,
    int GiftRelation,
    Dictionary<string, int>? RoadCost,
    double TradeIntervalSeconds,
    int BuyRelation,
    Dictionary<string, int>? BuyCost,
    int SurroundRadius,
    int SurroundBuildings,
    int TradeRelation,
    double CaravanBonusAtFullRelation,
    List<NpcArchetypeDto>? Archetypes,
    List<string>? Names,
    DemandSpikeDto? DemandSpike = null);

/// <summary>Tržní konjunktura tak, jak leží v JSON.</summary>
public sealed record DemandSpikeDto(
    double IntervalSeconds, double DurationSeconds, int ChancePercent, double Multiplier);

/// <summary>Jeden druh cizího města tak, jak leží v JSON.</summary>
public sealed record NpcArchetypeDto(
    string? Id,
    string? MapColor,
    int Population,
    Dictionary<string, int>? Trade,
    List<string>? Buildings);

/// <summary>Obsah souboru <c>data/faith.json</c>.</summary>
public sealed record FaithFileDto(int SchemaVersion, string? FaithResource, List<PrayerDto>? Prayers);

/// <summary>Jedna modlitba tak, jak leží v JSON.</summary>
public sealed record PrayerDto(
    string? Id,
    string? Effect,
    int BaseCost,
    double BaseChance,
    double ChanceFalloff,
    double Magnitude,
    int Radius);

/// <summary>Obsah souboru <c>data/gameplay.json</c>.</summary>
public sealed record GameplayFileDto(
    int SchemaVersion,
    double StartingPopulation,
    string[]? StartingBuildings,
    int BaseHousingCapacity,
    double PopulationGrowthPerSecond,
    double FoodPerPersonPerSecond,
    string? FoodResource,
    AutoBuildDto? AutoBuild,
    RoadsDto? Roads,
    SettlementsDto? Settlements,
    DayNightDto? DayNight,
    BoostDto? Boost,
    HarvestDto? Harvest,
    DailyRewardDto? DailyReward,
    PlantingDto? Planting,
    HappinessDto? Happiness,
    StaffingDto? Staffing,
    HaulDto? Haul,
    ToolsDto? Tools,
    ComboDto? Combo,
    PollutionDto? Pollution,
    BulkBuildDto? BulkBuild,
    LaserDto? Laser,
    HistoryDto? History,
    ResearchDto? Research,
    DemoDto? Demo,
    GoldenDto? Golden,
    SubseaDto? Subsea,
    PowerDto? Power,
    double? PopulationFillRate = null,
    OnboardingDto? Onboarding = null,
    GovernorDto? Governor = null,
    ChallengeRulesDto? ChallengeRules = null);

/// <summary>Čísla pravidel výzev tak, jak leží v JSON (co chybí, je výchozí).</summary>
public sealed record ChallengeRulesDto(
    double? FloodSeaLevelRise,
    int? OasisChunkTiles,
    double? OasisShare,
    int? DefenceFirstWaveTick,
    double? DefenceWaveIntervalMult,
    double? HighUpkeepMult,
    double? NightFoodMult,
    double? NightTimeOfDay);

/// <summary>Guvernér jako plánovač cílů tak, jak leží v JSON.</summary>
public sealed record GovernorDto(
    bool? BuildsByRole,
    GovernorStorageDto? Storage,
    GovernorSupplyDto? Knowledge,
    GovernorSupplyDto? Faith,
    GovernorLandscapeDto? Landscape,
    GovernorPowerDto? Power);

/// <summary>Kdy stavět sklady.</summary>
public sealed record GovernorStorageDto(double FullShare);

/// <summary>Stálý přísun suroviny (věda, víra).</summary>
public sealed record GovernorSupplyDto(string? Resource, double MinPopulation, double TargetMinutes);

/// <summary>Kdy vracet krajinu.</summary>
public sealed record GovernorLandscapeDto(int MinNodes);

/// <summary>Kdy stavět elektrárny.</summary>
public sealed record GovernorPowerDto(double MinCoverage);

/// <summary>Úvod do hry tak, jak leží v JSON.</summary>
public sealed record OnboardingDto(List<long>? QuickStartSeeds, StartSiteDto? StartSite, FirstDayDto? FirstDay);

/// <summary>Požadavky na místo startu tak, jak leží v JSON.</summary>
public sealed record StartSiteDto(
    int Radius, int SearchRadius, Dictionary<string, int>? Nodes, List<string>? Buildings);

/// <summary>Pomalejší první den tak, jak leží v JSON.</summary>
public sealed record FirstDayDto(double Seconds, double Until);

/// <summary>Škálování cen výzkumu tak, jak leží v JSON.</summary>
public sealed record ResearchDto(
    double CostMultiplier,
    double CostGrowthPerTech,
    double LevelCostMultiplier = 1.0);

/// <summary>Časosběr tak, jak leží v JSON.</summary>
public sealed record HistoryDto(double IntervalSeconds, int MaxFrames);

/// <summary>Těžební laser tak, jak leží v JSON.</summary>
public sealed record LaserDto(double HarvestsPerSecond, int RadiusTiles, string? Feature);

/// <summary>Hromadná stavba tak, jak leží v JSON.</summary>
public sealed record BulkBuildDto(List<int>? Batches, int MaxPerAction);

/// <summary>Znečištění tak, jak leží v JSON.</summary>
public sealed record PollutionDto(
    int IntervalTicks,
    double SpreadRate,
    double DecayRate,
    double FullEffectAt,
    double HappinessPenalty,
    double ProductionPenalty);

/// <summary>Přidělování dělníků tak, jak leží v JSON.</summary>
public sealed record StaffingDto(double ScarcityThreshold);

/// <summary>Svoz zboží do skladu tak, jak leží v JSON.</summary>
public sealed record HaulDto(int FreeDistance, int Range, double MinMultiplier);

/// <summary>Klikací kombo tak, jak leží v JSON.</summary>
public sealed record ComboDto(double WindowSeconds, double BonusPerStep, int MaxSteps);

/// <summary>Nástroje jako živá surovina tak, jak leží v JSON.</summary>
public sealed record ToolsDto(
    string? Resource,
    double PerPerson,
    double WearPerWorkerPerSecond,
    double ProductionBonus,
    double HarvestBonus);

/// <summary>Obsah souboru <c>data/seasons.json</c>.</summary>
public sealed record SeasonsFileDto(
    int SchemaVersion,
    int DaysPerSeason,
    string? FuelResource,
    List<SeasonDto>? Seasons);

/// <summary>Jedno roční období tak, jak leží v JSON.</summary>
public sealed record SeasonDto(
    string? Id,
    string? TintColor,
    double TintAlpha,
    double FoodProductionMult,
    double HarvestMult,
    double GrowthMult,
    double FuelPerPersonPerSecond,
    double ColdGrowthMult,
    double SnowCover = 0.0,
    string? MoteColor = null,
    double MoteDensity = 0.0,
    double MoteFall = 0.0,
    string? GroundTint = null,
    double GroundTintStrength = 0.0,
    double GroundSnow = 0.0,
    double Daylight = 0.5,
    Dictionary<string, double>? NetworkDemand = null);

/// <summary>Nastavení spokojenosti tak, jak leží v JSON.</summary>
public sealed record HappinessDto(
    int IntervalTicks,
    double BaseHappiness,
    double ServiceWeight,
    double OvercrowdingPenalty,
    double PeoplePerServicePoint,
    double GrowthFloor,
    double FreePopulation,
    double? CrowdingThreshold = null,
    int? ServiceReachTiles = null);

/// <summary>Nastavení slavnosti (dočasný boost) tak, jak leží v JSON.</summary>
public sealed record BoostDto(int DurationSeconds, int CooldownSeconds, double Multiplier);

/// <summary>Nastavení kritického sběru tak, jak leží v JSON.</summary>
public sealed record HarvestDto(double CritChance, double CritMultiplier, double JackpotMultiplier);

/// <summary>Denní odměna tak, jak leží v JSON.</summary>
public sealed record DailyRewardDto(Dictionary<string, int>? Reward, int StreakCap);

/// <summary>Sázení tak, jak leží v JSON.</summary>
public sealed record PlantingDto(
    Dictionary<string, int>? Cost,
    string? Resource,
    int Amount,
    List<PlantSpeciesDto>? Species);

/// <summary>Jeden druh k zasazení tak, jak leží v JSON.</summary>
public sealed record PlantSpeciesDto(
    string? Id,
    Dictionary<string, int>? Cost,
    string? Resource,
    int Amount,
    string? RequiresTech);

/// <summary>Denní/noční cyklus tak, jak leží v JSON.</summary>
public sealed record DayNightDto(
    double DayLengthSeconds,
    double StartTimeOfDay,
    string? NightColor,
    string? DuskColor,
    double NightAlpha,
    double DuskAlpha);

/// <summary>Obsah souboru <c>data/decorations.json</c>.</summary>
public sealed record DecorationsFileDto(int SchemaVersion, List<DecorationDto>? Decorations);

/// <summary>Jedna dekorace tak, jak leží v JSON.</summary>
public sealed record DecorationDto(
    string? Id,
    string[]? Biomes,
    string[]? Colors,
    double Density,
    int MinSize,
    int MaxSize,
    string? Sprite = null,
    int Scale = 0,
    bool Sways = false);

/// <summary>Obsah souboru <c>data/fauna.json</c>.</summary>
public sealed record FaunaFileDto(int SchemaVersion, List<FaunaDto>? Fauna);

/// <summary>Jeden tvor tak, jak leží v JSON.</summary>
public sealed record FaunaDto(
    string? Id,
    string[]? Biomes,
    string? Color,
    double Scale,
    double Speed,
    string? TimeOfDay,
    bool Glow,
    int Herd = 1,
    bool Shy = false,
    bool Predator = false);

/// <summary>Obsah souboru <c>data/vehicles.json</c>.</summary>
public sealed record VehiclesFileDto(int SchemaVersion, List<VehicleDto>? Vehicles, List<AircraftDto>? Aircraft);

/// <summary>Jedno vozidlo tak, jak leží v JSON.</summary>
public sealed record VehicleDto(
    string? Id,
    string? Color,
    int Width,
    int Length,
    double Speed,
    int MinEra,
    int? MaxEra,
    bool Glow);

/// <summary>Jeden létající stroj tak, jak leží v JSON.</summary>
public sealed record AircraftDto(
    string? Id,
    string? Color,
    double Speed,
    double Altitude,
    int MinEra,
    int? MaxEra,
    string? Home);

/// <summary>Nastavení auto-stavby tak, jak leží v JSON.</summary>
public sealed record AutoBuildDto(int IntervalTicks, int SearchRadius, int PopulationHeadroom);

/// <summary>Nastavení auto-silnic tak, jak leží v JSON.</summary>
public sealed record RoadsDto(
    string? MapColor,
    int MaxSearchDistance,
    int MaxBridgeSpan,
    double DisconnectedProductionMult,
    List<RoadSurfaceDto>? Surfaces = null);

/// <summary>Jeden povrch silnice tak, jak leží v JSON.</summary>
public sealed record RoadSurfaceDto(int FromEra, string? Kind, string? Color);

/// <summary>Nastavení detekce osad tak, jak leží v JSON.</summary>
public sealed record SettlementsDto(int MinBuildings, int ClusterDistance, int UpdateIntervalTicks);

/// <summary>Obsah souboru <c>data/settlement-names.json</c>.</summary>
public sealed record SettlementNamesFileDto(int SchemaVersion, List<string>? Names);

/// <summary>Obsah souboru <c>data/tech.json</c>.</summary>
public sealed record TechFileDto(int SchemaVersion, List<TechDto>? Techs);

/// <summary>Jedna technologie tak, jak leží v JSON.</summary>
public sealed record TechDto(
    string? Id,
    Dictionary<string, int>? Cost,
    string[]? Prerequisites,
    string[]? Unlocks,
    string? Effect,
    double Magnitude,
    string? TargetResource,
    int MaxLevel = 1);

/// <summary>
/// Podmínka cíle/achievementu/Vzestupu tak, jak leží v JSON: metrika + práh + volitelný
/// odkaz (surovina/budova/technologie). Sdílené napříč prestige, úkoly a achievementy.
/// </summary>
public sealed record GoalConditionDto(
    string? Metric,
    string? Resource,
    string? Building,
    string? Tech,
    long Target,
    string? Rank = null);

/// <summary>Obsah souboru <c>data/prestige.json</c> (Vzestup + trvalé upgrady).</summary>
public sealed record PrestigeFileDto(
    int SchemaVersion,
    PrestigeAscensionDto? Ascension,
    List<PrestigeUpgradeDto>? Upgrades);

/// <summary>Nastavení dostupnosti a odměny Vzestupu tak, jak leží v JSON.</summary>
public sealed record PrestigeAscensionDto(GoalConditionDto? Requirement, PrestigePointsDto? Points, double RequirementGrowth);

/// <summary>Jak se z metriky počítají body Vzestupu.</summary>
public sealed record PrestigePointsDto(string? Metric, string? Resource, long Divisor, double Exponent);

/// <summary>Jeden trvalý upgrade Vzestupu tak, jak leží v JSON.</summary>
public sealed record PrestigeUpgradeDto(
    string? Id,
    string? Effect,
    double Magnitude,
    int Cost,
    string[]? Prerequisites,
    int MaxLevel,
    double CostGrowth,
    string? TargetResource = null);

/// <summary>Obsah souboru <c>data/legacy.json</c> (Odkaz — druhá prestižní vrstva).</summary>
public sealed record LegacyFileDto(
    int SchemaVersion,
    LegacyLeaveDto? Leave,
    List<PrestigeUpgradeDto>? Upgrades);

/// <summary>Podmínka a odměna zanechání Odkazu tak, jak leží v JSON.</summary>
public sealed record LegacyLeaveDto(GoalConditionDto? Requirement, PrestigePointsDto? Points, double RequirementGrowth);

/// <summary>Obsah souboru <c>data/grandwork.json</c> (bezedný odběr přebytků).</summary>
public sealed record GrandWorkFileDto(
    int SchemaVersion,
    int UnlockAscensionLevel,
    double CostGrowth,
    List<GrandWorkStageDto>? Stages,
    string? UnlockTech = null,
    string? Building = null);

/// <summary>Jeden stupeň Velkého díla tak, jak leží v JSON.</summary>
public sealed record GrandWorkStageDto(
    Dictionary<string, int>? Cost,
    string? Effect,
    double Magnitude);

/// <summary>Obsah souboru <c>data/quests.json</c> (pevné úkoly + dynamické).</summary>
public sealed record QuestFileDto(
    int SchemaVersion,
    List<QuestDto>? Quests,
    DynamicQuestDto? Dynamic);

/// <summary>Jeden pevný úkol tak, jak leží v JSON.</summary>
public sealed record QuestDto(
    string? Id,
    GoalConditionDto? Condition,
    Dictionary<string, int>? Reward,
    GoalConditionDto? RetireWhen = null,
    GoalConditionDto? ActiveWhen = null,
    string? Group = null);

/// <summary>Nastavení dynamických úkolů tak, jak leží v JSON.</summary>
public sealed record DynamicQuestDto(
    GoalConditionDto? Condition,
    double TargetGrowth,
    Dictionary<string, int>? Reward,
    double RewardGrowth);

/// <summary>Obsah souboru <c>data/tutorial.json</c> (průvodce prvními kroky).</summary>
public sealed record TutorialFileDto(int SchemaVersion, List<TutorialStepDto>? Steps);

/// <summary>Jeden krok průvodce tak, jak leží v JSON.</summary>
public sealed record TutorialStepDto(string? Id, GoalConditionDto? Condition, FocusHintDto? Focus);

/// <summary>Ukazatel „kam se podívat" tak, jak leží v JSON.</summary>
public sealed record FocusHintDto(string? Kind, string? Building, string? Target);

/// <summary>Obsah souboru <c>data/milestones.json</c> (oslavené okamžiky postupu).</summary>
public sealed record MilestoneFileDto(int SchemaVersion, List<MilestoneDto>? Milestones);

/// <summary>Jeden milník tak, jak leží v JSON.</summary>
public sealed record MilestoneDto(string? Id, GoalConditionDto? Condition);

/// <summary>Obsah souboru <c>data/elections.json</c> (volby na pozadí).</summary>
public sealed record ElectionFileDto(int SchemaVersion, int TermDays, int BallotSize, List<ElectionCandidateDto>? Candidates);

/// <summary>Jeden volební program tak, jak leží v JSON.</summary>
public sealed record ElectionCandidateDto(string? Id, string? Effect, double Magnitude);

/// <summary>Obsah souboru <c>data/challenges.json</c> (denní výzvy).</summary>
public sealed record ChallengeFileDto(int SchemaVersion, int DailyCount, List<ChallengeDto>? Challenges);

/// <summary>Jedna denní výzva tak, jak leží v JSON.</summary>
public sealed record ChallengeDto(string? Id, GoalConditionDto? Condition, Dictionary<string, int>? Reward);

/// <summary>Obsah souboru <c>data/eras.json</c> (éry civilizace T0–T6).</summary>
public sealed record ErasFileDto(int SchemaVersion, List<EraDto>? Eras);

/// <summary>Jedna éra tak, jak leží v JSON.</summary>
public sealed record EraDto(string? Id, int Order, string? UnlockTech);

/// <summary>Obsah souboru <c>data/zones.json</c> (typy zón pro automatizaci).</summary>
public sealed record ZonesFileDto(int SchemaVersion, List<ZoneTypeDto>? Zones);

/// <summary>Jeden typ zóny tak, jak leží v JSON.</summary>
public sealed record ZoneTypeDto(string? Id, string? MapColor, List<string>? Buildings);

/// <summary>Obsah souboru <c>data/policies.json</c> (politiky růstu pro automatizaci).</summary>
public sealed record PoliciesFileDto(int SchemaVersion, List<PolicyDto>? Policies);

/// <summary>Jedna politika růstu tak, jak leží v JSON.</summary>
public sealed record PolicyDto(string? Id, string? Effect, double Magnitude, string? UnlockedBy = null);

/// <summary>Obsah souboru <c>data/features.json</c> (odemykatelné herní funkce).</summary>
public sealed record FeaturesFileDto(int SchemaVersion, List<FeatureDto>? Features);

/// <summary>Jedna odemykatelná funkce tak, jak leží v JSON.</summary>
public sealed record FeatureDto(string? Id, GoalConditionDto? Unlock);

/// <summary>Obsah souboru <c>data/landmarks.json</c> (vzácné body zájmu na mapě).</summary>
public sealed record LandmarksFileDto(int SchemaVersion, List<LandmarkDto>? Landmarks);

/// <summary>Jeden landmark tak, jak leží v JSON.</summary>
public sealed record LandmarkDto(
    string? Id,
    string[]? Biomes,
    string? MapColor,
    int Size,
    int Rarity,
    ClickYieldDto? ClickYield,
    string? Sprite,
    int Footprint);

/// <summary>Obsah souboru <c>data/weather.json</c> (počasí vázané na biom).</summary>
public sealed record WeatherFileDto(int SchemaVersion, List<WeatherDto>? Weather);

/// <summary>Jeden jev počasí tak, jak leží v JSON.</summary>
public sealed record WeatherDto(
    string? Id,
    string[]? Biomes,
    bool Extreme,
    double ProductionMult,
    double DurationSeconds,
    double Weight,
    string? Tint,
    double TintAlpha,
    string? Particle);

/// <summary>Obsah souboru <c>data/ascension-tiers.json</c> (stupně měřítka).</summary>
public sealed record AscensionTiersFileDto(int SchemaVersion, List<AscensionTierDto>? Tiers);

/// <summary>Jeden stupeň měřítka tak, jak leží v JSON.</summary>
public sealed record AscensionTierDto(string? Id, int Order, double PopulationCap, List<string>? Unlocks);

/// <summary>Obsah souboru <c>data/events.json</c> (náhodné události s volbami).</summary>
public sealed record EventFileDto(int SchemaVersion, List<EventDto>? Events);

/// <summary>Jedna událost tak, jak leží v JSON.</summary>
public sealed record EventDto(string? Id, List<EventChoiceDto>? Choices, GoalConditionDto? Requires);

/// <summary>Jedna volba události tak, jak leží v JSON.</summary>
public sealed record EventChoiceDto(
    string? Id, Dictionary<string, int>? Cost, Dictionary<string, int>? Gain, EventEffectDto? Effect = null);

/// <summary>Dočasný efekt volby tak, jak leží v JSON.</summary>
public sealed record EventEffectDto(string? Kind, string? Resource, double Multiplier, double Seconds);

/// <summary>Obsah souboru <c>data/achievements.json</c>.</summary>
public sealed record AchievementFileDto(int SchemaVersion, List<AchievementDto>? Achievements);

/// <summary>Jeden achievement tak, jak leží v JSON.</summary>
public sealed record AchievementDto(string? Id, GoalConditionDto? Condition, bool Hidden, string? Icon);

/// <summary>Obsah souboru <c>data/devlog.json</c>.</summary>
public sealed record DevlogFileDto(int SchemaVersion, List<DevlogEntryDto>? Entries);

/// <summary>Jeden záznam deníku tak, jak leží v JSON.</summary>
public sealed record DevlogEntryDto(string? Id, string? Date, int LineCount);

/// <summary>Obsah jednoho jazyka <c>data/lang/*.json</c>.</summary>
public sealed record LanguageFileDto(
    int SchemaVersion,
    string? Id,
    string? NativeName,
    Dictionary<string, string>? Strings);

/// <summary>Obsah souboru <c>data/worldgen.json</c>.</summary>
public sealed record WorldGenFileDto(
    int SchemaVersion,
    string? DefaultSize,
    string? DefaultPreset,
    List<WorldSizeDto>? Sizes,
    List<TerrainPresetDto>? Presets);

/// <summary>Volitelná velikost světa v menu nové hry.</summary>
public sealed record WorldSizeDto(string? Id, int Width, int Height);

/// <summary>Parametry frekvenčního šumu (fBm) pro jednu vrstvu terénu.</summary>
public sealed record NoiseDto(double Frequency, int Octaves, double Persistence, double Lacunarity);

/// <summary>Preset generátoru („Kontinenty", „Ostrovy", …).</summary>
public sealed record TerrainPresetDto(
    string? Id,
    double SeaLevel,
    string? FallbackBiome,
    NoiseDto? ElevationNoise,
    NoiseDto? MoistureNoise,
    NoiseDto? RiverNoise,
    double RiverWidth,
    double RiverMaxElevation,
    NoiseDto? TemperatureNoise,
    double TemperatureBandTiles,
    double TemperatureLapse,
    string? RiverBiome,
    double TemperatureShift = 0,
    double MoistureShift = 0,
    List<BiomePatchDto>? Patches = null,
    string? FillBiome = null);

/// <summary>Záplata biomu v presetu tak, jak leží v JSON.</summary>
public sealed record BiomePatchDto(string? Biome, List<string>? On, NoiseDto? Noise, double Threshold);

/// <summary>Obsah souboru <c>data/ufo.json</c> (návštěvy UFO).</summary>
public sealed record UfoFileDto(int SchemaVersion, UfoConfigDto? Ufo);

/// <summary>Nastavení návštěv UFO tak, jak leží v JSON.</summary>
public sealed record UfoConfigDto(
    double WindowSeconds,
    double Chance,
    double VisitSeconds,
    int Radius,
    List<UfoActionDto>? Actions);

/// <summary>Jeden zásah UFO tak, jak leží v JSON.</summary>
public sealed record UfoActionDto(string? Id, string? Behavior, double Weight, double Magnitude);

/// <summary>Obsah souboru <c>data/ambience.json</c> (ambientní kulisa).</summary>
public sealed record AmbienceFileDto(int SchemaVersion, List<AmbienceDto>? Ambience);

/// <summary>Jedna kulisa tak, jak leží v JSON.</summary>
public sealed record AmbienceDto(
    string? Id,
    string[]? Biomes,
    string[]? Weather,
    double NoiseLevel,
    double ToneHz,
    double ToneLevel,
    double PulseHz,
    double Volume);

/// <summary>Obsah souboru <c>data/terraform.json</c> (ruční přetváření krajiny).</summary>
public sealed record TerraformFileDto(int SchemaVersion, List<TerraformDto>? Terraform);

/// <summary>Jeden terraformační nástroj tak, jak leží v JSON.</summary>
public sealed record TerraformDto(
    string? Id,
    string? To,
    string[]? From,
    Dictionary<string, int>? Cost,
    string? UnlockTech);

/// <summary>Meze demoverze tak, jak leží v JSON.</summary>
public sealed record DemoDto(
    double PopulationCap,
    long AscensionRequirement,
    int TechCount,
    string[]? Techs);

/// <summary>Obsah souboru <c>data/figures.json</c>.</summary>
public sealed record FiguresFileDto(int SchemaVersion, List<FigureDto>? Figures);

/// <summary>Jedna osobnost tak, jak leží v JSON.</summary>
public sealed record FigureDto(
    string Id,
    string Effect,
    double Magnitude,
    int LifeSeconds,
    string? Milestone,
    string? Statue);

/// <summary>Obsah souboru <c>data/doctrines.json</c>.</summary>
public sealed record DoctrinesFileDto(int SchemaVersion, List<DoctrineDto>? Doctrines);

/// <summary>Jedna doktrína tak, jak leží v JSON.</summary>
public sealed record DoctrineDto(string? Id, List<DoctrineNodeDto>? Nodes);

/// <summary>Jeden uzel doktríny tak, jak leží v JSON.</summary>
public sealed record DoctrineNodeDto(
    string? Id, string? Effect, double Magnitude, int Cost, List<string>? Requires);

/// <summary>Obsah souboru <c>data/poi.json</c>.</summary>
public sealed record PoiFileDto(
    int SchemaVersion,
    int RegionTiles,
    int ChancePercent,
    List<PoiRelicDto>? Relics,
    List<PoiKindDto>? Kinds);

/// <summary>Relikvie z výpravy tak, jak leží v JSON.</summary>
public sealed record PoiRelicDto(string? Id, string? Effect, double Magnitude);

/// <summary>Druh anomálie tak, jak leží v JSON.</summary>
public sealed record PoiKindDto(
    string? Id,
    List<string>? Biomes,
    int MinDistance,
    Dictionary<string, int>? Cost,
    int DurationSeconds,
    List<PoiRewardDto>? Rewards);

/// <summary>Jedna možná odměna z výpravy tak, jak leží v JSON.</summary>
public sealed record PoiRewardDto(int Weight, Dictionary<string, int>? Resources, string? Relic);

/// <summary>Obsah souboru <c>data/scenarios.json</c>.</summary>
public sealed record ScenariosFileDto(int SchemaVersion, List<ScenarioDto>? Scenarios);

/// <summary>Jeden scénář tak, jak leží v JSON.</summary>
public sealed record ScenarioDto(
    string? Id,
    long Seed,
    string? Preset,
    GameplayOverrideDto? Gameplay,
    Dictionary<string, int>? StartingResources,
    GoalConditionDto? Goal,
    GoalConditionDto? FailBelow,
    double TimeLimitSeconds,
    List<string>? Rules,
    string? Biome = null);

/// <summary>Přebití herních čísel scénářem. Co chybí, zůstane z gameplay.json.</summary>
public sealed record GameplayOverrideDto(
    double? StartingPopulation,
    int? BaseHousingCapacity,
    double? PopulationGrowthPerSecond,
    double? FoodPerPersonPerSecond);

/// <summary>Obsah souboru <c>data/carillon.json</c>.</summary>
public sealed record CarillonFileDto(
    int SchemaVersion,
    string? Building,
    List<int>? DefaultTune,
    double BaseFrequency,
    double NoteSeconds);

/// <summary>Obsah souboru <c>data/chronicle.json</c>.</summary>
public sealed record ChronicleFileDto(int SchemaVersion, List<ChronicleTemplateDto>? Lines);

/// <summary>Jedna věta kroniky tak, jak leží v JSON.</summary>
public sealed record ChronicleTemplateDto(string Id, string Moment, double Threshold);

/// <summary>Obsah souboru <c>data/frontier.json</c>.</summary>
public sealed record FrontierFileDto(
    int SchemaVersion,
    int FirstWaveTick,
    int WaveIntervalTicks,
    double StrengthGrowth,
    int SpawnDistance,
    int RepairTicks,
    List<AttackerDto>? Attackers,
    List<List<WaveEntryDto>>? Waves,
    int? MaxAttackersAlive = null);

/// <summary>Jeden druh útočníka tak, jak leží v JSON.</summary>
public sealed record AttackerDto(
    string Id,
    string? Sprite,
    int Health,
    double Speed,
    int Damage,
    int AttackIntervalTicks);

/// <summary>Položka vlny tak, jak leží v JSON.</summary>
public sealed record WaveEntryDto(string Attacker, int Count);

/// <summary>Obrana budovy tak, jak leží v JSON.</summary>
public sealed record DefenseDto(int Range, int Damage, int IntervalTicks);

/// <summary>Obsah souboru <c>data/orbit.json</c>.</summary>
public sealed record OrbitFileDto(
    int SchemaVersion,
    string? LaunchBuilding,
    List<SatelliteDto>? Satellites);

/// <summary>Jeden druh družice tak, jak leží v JSON.</summary>
public sealed record SatelliteDto(
    string Id,
    string? Sprite,
    Dictionary<string, int>? Cost,
    double CostGrowth,
    int BuildTicks,
    string Effect,
    double Magnitude,
    int MaxCount,
    double Altitude,
    double Speed);

/// <summary>Rozvod proudu tak, jak leží v JSON.</summary>
public sealed record PowerDto(int Range);

/// <summary>Podmořská vrstva tak, jak leží v JSON.</summary>
public sealed record SubseaDto(int Range);

/// <summary>Zlaté úlovky tak, jak leží v JSON.</summary>
public sealed record GoldenDto(
    double MinGapSeconds,
    double MaxGapSeconds,
    IReadOnlyList<GoldenKindDto>? Kinds);

/// <summary>Jeden druh zlatého úlovku.</summary>
public sealed record GoldenKindDto(
    string Id,
    string Sprite,
    double LifeSeconds,
    double DriftTilesPerSecond,
    double RewardFraction,
    int MinReward,
    bool GrantsFestival = false);

/// <summary>Obsah souboru <c>data/worlds.json</c> — světy galaxie.</summary>
public sealed record WorldsFileDto(int SchemaVersion, List<WorldDto>? Worlds, TradeDto? Trade = null);

/// <summary>Obchod mezi světy tak, jak leží v JSON (<c>worlds.json</c> → <c>trade</c>).</summary>
public sealed record TradeDto(double TravelSecondsPerStep, double DispatchSeconds);

/// <summary>Jeden svět galaxie tak, jak leží v JSON.</summary>
public sealed record WorldDto(
    string? Id,
    int Order,
    int StarsRequired,
    bool RequiresGate,
    List<ProjectStageDto>? ColonyCost,
    double ColonyCostGrowth,
    string? Atmosphere,
    PlanetLookDto? Planet,
    List<string>? Exports = null,
    string? Port = null);

/// <summary>Vzhled planety na mapě galaxie tak, jak leží v JSON.</summary>
public sealed record PlanetLookDto(
    string? Surface, string? Accent, double Size, bool Bands, bool Ring, bool IceCaps);

/// <summary>Obsah souboru <c>data/worlds/&lt;id&gt;/world.json</c> — svět o sobě.</summary>
public sealed record WorldFileDto(
    int SchemaVersion,
    string? Preset,
    string? LandingModule,
    Dictionary<string, int>? StartingKit,
    List<string>? Exports,
    string? Port,
    Dictionary<string, string>? Substitutes,
    List<string>? WithoutSystems,
    string? Atmosphere = null,
    PlatformDto? Platform = null);

/// <summary>Nosná plošina světa tak, jak leží ve <c>world.json</c>.</summary>
public sealed record PlatformDto(string? Biome, string? Terraform, int LandingRadius);

/// <summary>Obsah souboru <c>data/atmospheres.json</c> — profily atmosféry světů.</summary>
public sealed record AtmospheresFileDto(int SchemaVersion, List<AtmosphereDto>? Atmospheres);

/// <summary>Jeden profil atmosféry tak, jak leží v JSON.</summary>
public sealed record AtmosphereDto(
    string? Id,
    string? Morning,
    string? Noon,
    string? Evening,
    double MorningAlpha,
    double EveningAlpha,
    string? Tint,
    double TintStrength,
    string? Particles,
    double ParticleDensity,
    bool Aurora,
    int Moons,
    bool Ring,
    string? SecondSun,
    string? HudAccent);
