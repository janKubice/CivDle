using CivDle.Core.Sim;

namespace CivDle.App
{
    /// <summary>
    /// Tiká simulaci podle času snímků — 10 tiků za sekundu, nejvýš 5 tiků
    /// na snímek (obrana proti „spirále smrti" po lagu). Stejný
    /// <see cref="FixedStepLoop"/> jako MonoGame verze, takže se tempo hry
    /// nemění (docs/unity/02-architektura.md §6).
    ///
    /// <para>Schválně ne <c>FixedUpdate</c>: ten patří fyzice Unity a jeho krok
    /// by svázal simulaci s nastavením projektu. Determinismus řídí jádro.</para>
    /// </summary>
    public sealed class SimulationRunner
    {
        private readonly FixedStepLoop _loop = new FixedStepLoop(Simulation.TicksPerSecond);

        public SimulationRunner(Simulation simulation)
        {
            Simulation = simulation;
        }

        public Simulation Simulation { get; }

        /// <summary>Násobek rychlosti hry (0 = pauza); řídí ho později <c>GameSpeed</c>.</summary>
        public double Speed { get; set; } = 1.0;

        /// <summary>Odtiká, co odpovídá uplynulému času; vrací počet tiků.</summary>
        /// <param name="unscaledDeltaSeconds">Skutečný čas snímku (<c>Time.unscaledDeltaTime</c>).</param>
        public int Advance(double unscaledDeltaSeconds)
        {
            if (Speed <= 0)
            {
                return 0;
            }

            int ticks = _loop.Advance(unscaledDeltaSeconds * Speed);
            for (int i = 0; i < ticks; i++)
            {
                Simulation.Tick();
            }

            return ticks;
        }
    }
}
