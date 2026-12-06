using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.Balance;

/// <summary>Jeden Vzestup průchodu: kdy přišel a s jakým městem.</summary>
public readonly record struct PlaythroughStep(
    int Ascension, double Minutes, double Population, int Buildings, int EraIndex, int Purchases, long PointsLeft, string Scale);

/// <summary>Výsledek průchodu: Vzestupy v pořadí a případné zaseknutí (null = prošlo).</summary>
public sealed record PlaythroughResult(IReadOnlyList<PlaythroughStep> Steps, string? Stuck);

/// <summary>
/// Dohratelnost bez hráče přes několik Vzestupů: náhradní hráč z výzev
/// (<see cref="ChallengeRun"/>) prvních deset minut každého běhu kliká
/// a staví úvodní budovy, pak nechá město guvernérovi a zkoumá nejlevnější
/// dostupnou technologii. Jakmile jde Vzestoupit, Vzestoupí a utratí body za
/// vylepšení — a tak dokola.
///
/// <para>Hlídá, že se hra na žádném stupni nezasekne: Vzestup musí přijít do
/// stropu herního času, jinak průchod skončí s popisem stavu.</para>
/// </summary>
public sealed class PlaythroughRun
{
    private readonly GameContent _content;
    private int _startX, _startY;

    public PlaythroughRun(GameContent content) => _content = content;

    /// <summary>
    /// Výzkum volí guvernér (hráčova volba v plánu guvernéra) místo náhradního
    /// hráče. Tak hraje ten, kdo nechá město běžet samo — guvernér pak i staví
    /// výrobny surovin, na které výzkum čeká.
    /// </summary>
    public bool GovernorResearches { get; init; }

    /// <summary>
    /// Projede až <paramref name="ascensions"/> Vzestupů. <paramref name="onStep"/> dostane
    /// každý Vzestup hned, jak proběhne, <paramref name="onHour"/> stav města po každé
    /// herní hodině — vyšší měřítka trvají dlouho a bez průběžných zpráv by nebylo
    /// poznat, jestli se běh zasekl, nebo jen počítá.
    /// </summary>
    public PlaythroughResult Run(
        long seed, int ascensions, double maxHoursPerAscension,
        Action<PlaythroughStep>? onStep = null, Action<string>? onHour = null)
    {
        var preset = _content.WorldGen.Presets[_content.WorldGen.DefaultPresetIndex];
        var sim = new Simulation(_content, new ProceduralTerrain(_content.Biomes, preset, seed), seed);
        var steps = new List<PlaythroughStep>();
        int ticksPerSecond = (int)Simulation.TicksPerSecond;
        int maxSeconds = (int)(maxHoursPerAscension * 3600);

        for (int ascension = 1; ascension <= ascensions; ascension++)
        {
            var (x, y) = StartSiteFinder.Find(sim);
            (_startX, _startY) = (x, y);
            var nodes = ChallengeRun.NodesAround(sim, _content, x, y);
            int second = 0;
            while (!sim.CanAscend())
            {
                if (second >= maxSeconds)
                {
                    return new PlaythroughResult(steps,
                        $"Vzestup {ascension} nepřišel do {maxHoursPerAscension} h: {sim.Population:0} obyvatel, "
                        + $"{sim.Buildings.Length} budov, pokrok {sim.AscensionProgress()}/{sim.AscensionRequirement()}");
                }

                if (second < 600)
                {
                    ChallengeRun.Click(sim, nodes);
                    if (second % 5 == 0)
                    {
                        ChallengeRun.BuildOpening(sim, _content, x, y, byHand: false);
                    }
                }

                if (GovernorResearches)
                {
                    sim.Plan.SetChoosesResearch(true);
                }
                else if (second % 30 == 0)
                {
                    ChallengeRun.ResearchCheapest(sim, _content);
                }

                if (second > 0 && second % 3600 == 0)
                {
                    onHour?.Invoke($"  Vzestup {ascension}, {second / 3600} h: {sim.Population:0} obyvatel, {sim.Buildings.Length} budov, "
                        + $"éra {sim.CurrentEraIndex}, pokrok {sim.AscensionProgress()}/{sim.AscensionRequirement()}, {ResearchReport(sim)}");
                }

                for (int t = 0; t < ticksPerSecond; t++)
                {
                    sim.Tick();
                }

                second++;
            }

            double population = sim.Population;
            int buildings = sim.Buildings.Length;
            int era = sim.CurrentEraIndex;
            if (sim.TryAscend() != PlacementResult.Ok)
            {
                return new PlaythroughResult(steps, $"Vzestup {ascension}: CanAscend platí, ale TryAscend odmítl.");
            }

            // Body za Vzestup: dokola kupovat, co jde (jako hráč, který utratí všechno).
            int purchases = 0;
            bool bought;
            do
            {
                bought = false;
                for (int i = 0; i < _content.PrestigeUpgrades.Count && purchases < 1000; i++)
                {
                    if (sim.TryBuyUpgrade(i) == PlacementResult.Ok)
                    {
                        bought = true;
                        purchases++;
                    }
                }
            }
            while (bought && purchases < 1000);

            int tier = sim.CurrentTierIndex;
            var step = new PlaythroughStep(ascension, second / 60.0, population, buildings, era, purchases, sim.PrestigePoints,
                tier >= 0 ? _content.AscensionTiers[tier].Id : "-");
            steps.Add(step);
            onStep?.Invoke(step);
        }

        return new PlaythroughResult(steps, null);
    }

    /// <summary>
    /// Stav výzkumu: kolik je hotovo, kolik otevřených technologií jde koupit,
    /// kolik se nevejde do skladu a kolik čeká na suroviny — a co přesně chybí
    /// technologii, která otevírá další éru.
    /// </summary>
    private string ResearchReport(Simulation sim)
    {
        int done = 0, ok = 0, storage = 0, waiting = 0;
        for (int t = 0; t < _content.Techs.Count; t++)
        {
            if (sim.IsTechResearched(t))
            {
                done++;
                continue;
            }

            switch (sim.CanResearch(t))
            {
                case PlacementResult.Ok: ok++; break;
                case PlacementResult.ExceedsStorage: storage++; break;
                case PlacementResult.NotEnoughResources: waiting++; break;
            }
        }

        string next = "";
        int era = sim.CurrentEraIndex;
        if (era + 1 < _content.Eras.Count)
        {
            string techId = _content.Eras[era + 1].UnlockTechId;
            int tech = _content.Techs.IndexOf(techId);
            if (tech >= 0)
            {
                var parts = new List<string>();
                foreach (var cost in sim.ScaledResearchCost(tech))
                {
                    int r = cost.ResourceIndex;
                    parts.Add($"{_content.Resources[r].Id} {sim.GetResource(r):0}/{cost.Amount:0} (sklad {sim.GetStorageCap(r):0})");
                }

                string missing = "";
                foreach (int pre in _content.Techs[tech].PrerequisiteIndices)
                {
                    if (!sim.IsTechResearched(pre))
                    {
                        missing += $" chybí {_content.Techs[pre].Id}: {sim.CanResearch(pre)}";
                    }
                }

                next = $"; další éra {techId}: {sim.CanResearch(tech)} [{string.Join(", ", parts)}]{missing}";
            }
        }

        int mines = 0, smelteries = 0;
        int mineDef = _content.Buildings.IndexOf("copper_mine"), smelterDef = _content.Buildings.IndexOf("smeltery");
        foreach (var building in sim.Buildings)
        {
            if (building.DefIndex == mineDef) mines++;
            if (building.DefIndex == smelterDef) smelteries++;
        }

        return $"výzkum hotovo {done}, lze {ok}, nad sklad {storage}, čeká {waiting}{next}; měděné doly {mines}, tavírny {smelteries}, hory {MountainDistance(sim)}";
    }

    /// <summary>Vzdálenost (v dlaždicích) nejbližší horské dlaždice od startu města; −1 = do 200 nic.</summary>
    private int MountainDistance(Simulation sim)
    {
        var (cx, cy) = (_startX, _startY);
        for (int r = 0; r <= 200; r += 2)
        {
            for (int dy = -r; dy <= r; dy += 2)
            {
                for (int dx = -r; dx <= r; dx += 2)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    string id = _content.Biomes[sim.BiomeAt(cx + dx, cy + dy)].Id;
                    if (id is "mountains" or "snow_peaks" or "badlands" or "volcanic") return r;
                }
            }
        }

        return -1;
    }
}
