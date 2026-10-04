using CivDle.Core.Sim;

namespace CivDle.Core.Diagnostics;

/// <summary>
/// Otisk stavu simulace — pár čísel, která se změní, když se dva běhy liší
/// byť v posledním bitu.
///
/// <para><b>K čemu to je:</b> jádro běží na dvou runtimech — testy na .NET 8
/// (CoreCLR), hra v Unity (Mono). Stejný seed a stejný počet tiků má dát
/// stejný stav; jestli to platí, se ověří porovnáním otisků z obou míst
/// (docs/unity/04-roadmapa.md, F0 bod 5). Otisk je rozdělený na části, aby
/// případný rozdíl šlo hned přiřadit (zásoby, budovy, silnice…).</para>
///
/// <para>Desetinná čísla vstupují <b>bitově</b>, ne zaokrouhleně: smyslem je
/// najít i rozdíl, který by v UI nikdo neviděl.</para>
/// </summary>
public readonly record struct SimulationFingerprint(
    long Tick,
    ulong Population,
    ulong Resources,
    ulong Buildings,
    ulong Roads,
    int BuildingCount,
    int RoadCount,
    double PopulationValue)
{
    /// <summary>Spočítá otisk aktuálního stavu simulace.</summary>
    public static SimulationFingerprint Of(Simulation simulation)
    {
        var population = new Fnv();
        population.Add(BitConverter.DoubleToInt64Bits(simulation.Population));

        var resources = new Fnv();
        int resourceCount = simulation.Content.Resources.Count;
        for (int i = 0; i < resourceCount; i++)
        {
            resources.Add(BitConverter.DoubleToInt64Bits(simulation.GetResource(i)));
        }

        var buildings = new Fnv();
        foreach (var building in simulation.Buildings)
        {
            buildings.Add(building.DefIndex);
            buildings.Add(building.X);
            buildings.Add(building.Y);
            buildings.Add(building.BuildTicksRemaining);
            buildings.Add(BitConverter.SingleToInt32Bits(building.Progress));
        }

        var roads = new Fnv();
        foreach (var road in simulation.RoadTiles)
        {
            roads.Add(road.X);
            roads.Add(road.Y);
        }

        return new SimulationFingerprint(
            simulation.TickCount,
            population.Value,
            resources.Value,
            buildings.Value,
            roads.Value,
            simulation.Buildings.Length,
            simulation.RoadTiles.Count,
            simulation.Population);
    }

    /// <summary>
    /// Jeden řádek do logu — stejný formát z testů i z Unity, aby šly porovnat
    /// jako text. Invariantní kultura: desetinná čárka v češtině by jinak dala
    /// „rozdíl" tam, kde žádný není.
    /// </summary>
    public override string ToString() => FormattableString.Invariant(
        $"tik={Tick} lidi={PopulationValue:R} budovy={BuildingCount} silnice={RoadCount} otisk[pop={Population:x16} zasoby={Resources:x16} budovy={Buildings:x16} silnice={Roads:x16}]");

    /// <summary>FNV-1a 64 — stabilní napříč platformami i verzemi .NET.</summary>
    private struct Fnv
    {
        private ulong _hash;
        private bool _started;

        public ulong Value => _started ? _hash : 14695981039346656037UL;

        public void Add(long value)
        {
            if (!_started)
            {
                _hash = 14695981039346656037UL;
                _started = true;
            }

            for (int i = 0; i < 8; i++)
            {
                _hash ^= (byte)(value >> (i * 8));
                _hash *= 1099511628211UL;
            }
        }
    }
}
