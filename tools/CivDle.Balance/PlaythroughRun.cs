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

    public PlaythroughRun(GameContent content) => _content = content;

    public PlaythroughResult Run(long seed, int ascensions, double maxHoursPerAscension)
    {
        var preset = _content.WorldGen.Presets[_content.WorldGen.DefaultPresetIndex];
        var sim = new Simulation(_content, new ProceduralTerrain(_content.Biomes, preset, seed), seed);
        var steps = new List<PlaythroughStep>();
        int ticksPerSecond = (int)Simulation.TicksPerSecond;
        int maxSeconds = (int)(maxHoursPerAscension * 3600);

        for (int ascension = 1; ascension <= ascensions; ascension++)
        {
            var (x, y) = StartSiteFinder.Find(sim);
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

                if (second % 30 == 0)
                {
                    ChallengeRun.ResearchCheapest(sim, _content);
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
            steps.Add(new PlaythroughStep(ascension, second / 60.0, population, buildings, era, purchases, sim.PrestigePoints,
                tier >= 0 ? _content.AscensionTiers[tier].Id : "-"));
        }

        return new PlaythroughResult(steps, null);
    }
}
