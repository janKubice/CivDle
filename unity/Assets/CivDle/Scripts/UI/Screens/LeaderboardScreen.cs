#nullable enable
using System;
using CivDle.Core;
using CivDle.Core.Platform;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Žebříčky (převod MonoGame <c>LeaderboardScreen</c>) — „jak si stojím":
    /// u každé kategorie stav teď, osobní rekord a špička. Bez Steamu je
    /// špička vlastní rekord a obrazovka to říká rovnou.
    ///
    /// <para>Otevření pošle platformě čerstvé statistiky a skóre — hráč se
    /// právě ptá, jak si stojí. Do simulace nezapisuje.</para>
    /// </summary>
    public sealed class LeaderboardScreen : DialogScreen
    {
        private const float Width = 720f;
        private readonly Simulation _simulation;

        public LeaderboardScreen(UiContext ui, Simulation simulation)
            : base(ui, Width + 40f)
        {
            _simulation = simulation;
            PlatformCatalog.PushStats(ui.Platform, simulation);
            PlatformCatalog.PushScores(ui.Platform, simulation);
            ui.Platform.Flush();
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var platform = Ui.Platform;
            SetTitle(loc["board.title"], loc[platform.HasOnlineLeaderboards && platform.LeaderboardsAllowed
                ? "board.sourceOnline"
                : "board.sourceLocal"]);

            var header = Row(Body);
            Cell(header, loc["board.category"], 300f, UiPalette.TextDim);
            Cell(header, loc["board.now"], 140f, UiPalette.TextDim);
            Cell(header, loc["board.best"], 140f, UiPalette.TextDim);
            Cell(header, loc["board.top"], 140f, UiPalette.TextDim);

            var list = RememberScroll(400f);
            foreach (var board in PlatformCatalog.Leaderboards)
            {
                long current = CurrentValue(board.Id);
                long? best = platform.PersonalBest(board.Id);
                var top = platform.TopScores(board.Id, 1);

                // Zelená, když se hráč právě dotahuje na rekord — u rychlostních
                // žebříčků je „lepší" naopak nižší.
                bool atBest = best.HasValue && (board.Ascending ? current <= best.Value : current >= best.Value);
                var row = Row(Card(list));
                Cell(row, loc[board.LabelKey], 300f, UiPalette.TextBright);
                Cell(row, Format(current, board), 140f, atBest ? UiPalette.Good : UiPalette.Text);
                Cell(row, best.HasValue ? Format(best.Value, board) : "—", 140f, UiPalette.TextBright);
                Cell(row, top.Count > 0 ? Format(top[0].Score, board) : "—", 140f, UiPalette.Accent);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Čas se ukazuje jako čas, počty jako zkrácená velká čísla.</summary>
        private static string Format(long value, LeaderboardDef board) =>
            board.IsTime ? DurationFormat.Human(value / 1000.0) : Numbers.Format(value);

        /// <summary>
        /// Co má hráč právě teď — musí sedět s tím, co posílá
        /// <see cref="PlatformCatalog.PushScores"/>.
        /// </summary>
        private long CurrentValue(string boardId) => boardId switch
        {
            "LB_TOTAL_POWER" => (long)Math.Min(_simulation.TotalPower(), long.MaxValue / 2),
            "LB_PEAK_POPULATION" => Math.Max(_simulation.PeakPopulation, (long)_simulation.Population),
            "LB_ASCENSIONS" => _simulation.AscensionLevel,
            "LB_LEGACIES" => _simulation.LegacyDepth,
            "LB_GRAND_WORK" => _simulation.GrandWorkStage,
            "LB_BUILDINGS" => _simulation.Buildings.Length,
            "LB_CITIES_ABSORBED" => _simulation.CitiesJoined,
            "LB_TILES_EXPLORED" => _simulation.Fog.ExploredChunks,
            _ => 0,
        };
    }
}
