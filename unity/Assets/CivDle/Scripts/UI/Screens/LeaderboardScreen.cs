#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core;
using CivDle.Core.Config;
using CivDle.Core.Platform;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Žebříčky (převod MonoGame <c>LeaderboardScreen</c>) — „jak si stojím":
    /// u každé kategorie stav teď, osobní rekord a první místo; pod tím výzvy
    /// (nejrychlejší dohrání). Klik na kategorii ukáže celou špičku a hráčovo
    /// pořadí. Bez Steamu je špička vlastní rekord a obrazovka to říká rovnou.
    ///
    /// <para>Otevření pošle platformě čerstvé statistiky a skóre — hráč se
    /// právě ptá, jak si stojí. Data ze Steamu chodí se zpožděním; obrazovka
    /// se překreslí, až dorazí (<see cref="ILeaderboardFeed.Revision"/>).
    /// Do simulace nezapisuje.</para>
    /// </summary>
    public sealed class LeaderboardScreen : DialogScreen
    {
        private const float Width = 720f;
        private readonly Simulation _simulation;
        private readonly IReadOnlyList<LeaderboardDef> _challenges;
        private readonly long _galaxyStars;
        private LeaderboardDef _selected;
        private int _shownRevision = -1;

        public LeaderboardScreen(UiContext ui, Simulation simulation)
            : base(ui, Width + 40f)
        {
            _simulation = simulation;
            _challenges = PlatformCatalog.ChallengeBoards(ui.HomeContent.Scenarios);
            _galaxyStars = AccountProgress.Measure(ui.Profile.Current, ui.Galaxy, null, ui.HomeContent.Scenarios).GalaxyStars;
            _selected = PlatformCatalog.Leaderboards[0];
            PlatformCatalog.PushStats(ui.Platform, simulation);
            PlatformCatalog.PushScores(ui.Platform, simulation);
            ui.Platform.Flush();
            (ui.Platform as ILeaderboardFeed)?.Refresh(_selected.Id);
            Rebuild();
        }

        /// <summary>Kategorie, jejíž špička je rozbalená (testy).</summary>
        public LeaderboardDef Selected => _selected;

        /// <summary>Rozbalí špičku kategorie (klik na řádek; testy).</summary>
        public void Select(LeaderboardDef board)
        {
            _selected = board;
            (Ui.Platform as ILeaderboardFeed)?.Refresh(board.Id);
            Rebuild();
        }

        /// <summary>Data ze Steamu dorazila → překreslit (jen při změně).</summary>
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (Ui.Platform is ILeaderboardFeed feed && feed.Revision != _shownRevision)
            {
                Rebuild();
            }
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var platform = Ui.Platform;
            _shownRevision = (platform as ILeaderboardFeed)?.Revision ?? 0;
            bool online = platform.HasOnlineLeaderboards && platform.LeaderboardsAllowed;
            SetTitle(loc["board.title"], loc[online ? "board.sourceOnline" : "board.sourceLocal"]);

            var header = Row(Body);
            Cell(header, loc["board.category"], 300f, UiPalette.TextDim);
            Cell(header, loc["board.now"], 140f, UiPalette.TextDim);
            Cell(header, loc["board.best"], 140f, UiPalette.TextDim);
            Cell(header, loc["board.top"], 140f, UiPalette.TextDim);

            var list = RememberScroll(300f);
            foreach (var board in PlatformCatalog.Leaderboards)
            {
                BoardRow(list, board, loc[board.LabelKey]);
            }

            Header(list, loc["board.challenges"]);
            foreach (var board in _challenges)
            {
                BoardRow(list, board, loc[board.LabelKey]);
            }

            Body.Add(list);
            Standings(online);
            AddButton(loc["panel.close"], Close);
        }

        private void BoardRow(VisualElement list, LeaderboardDef board, string label)
        {
            var platform = Ui.Platform;
            long? current = CurrentValue(board);
            long? best = platform.PersonalBest(board.Id);
            var top = platform.TopScores(board.Id, 1);

            // Zelená, když se hráč právě dotahuje na rekord — u rychlostních
            // žebříčků je „lepší" naopak nižší.
            bool atBest = current.HasValue && best.HasValue && (board.Ascending ? current.Value <= best.Value : current.Value >= best.Value);
            var card = Card(list);
            card.EnableInClassList("civ-card-accent", board.Id == _selected.Id);
            card.RegisterCallback<ClickEvent>(_ => Select(board));
            var row = Row(card);
            Cell(row, label, 300f, board.Id == _selected.Id ? UiPalette.Accent : UiPalette.TextBright);
            Cell(row, current.HasValue ? Format(current.Value, board) : "—", 140f, atBest ? UiPalette.Good : UiPalette.Text);
            Cell(row, best.HasValue ? Format(best.Value, board) : "—", 140f, UiPalette.TextBright);
            Cell(row, top.Count > 0 ? Format(top[0].Score, board) : "—", 140f, UiPalette.Accent);
        }

        /// <summary>Celá špička vybrané kategorie a hráčovo pořadí (i mimo první desítku).</summary>
        private void Standings(bool online)
        {
            var loc = Ui.Loc;
            var board = _selected;
            Header(Body, loc.Format("board.standings", loc[board.LabelKey]));
            var entries = Ui.Platform.TopScores(board.Id, 10);
            if (entries.Count == 0)
            {
                Line(Body, loc[online ? "board.loading" : "board.empty"], UiPalette.TextDim);
                return;
            }

            bool playerShown = false;
            foreach (var entry in entries)
            {
                StandingRow(entry, board);
                playerShown |= entry.IsLocalPlayer;
            }

            if (!playerShown && (Ui.Platform as ILeaderboardFeed)?.PlayerEntry(board.Id) is { } player)
            {
                Line(Body, "…", UiPalette.TextDim);
                StandingRow(player, board);
            }
        }

        private void StandingRow(LeaderboardEntry entry, LeaderboardDef board)
        {
            var color = entry.IsLocalPlayer ? UiPalette.Good : UiPalette.Text;
            var row = Row(Body);
            Cell(row, $"#{entry.Rank}", 70f, color);
            Cell(row, entry.IsLocalPlayer ? Ui.Loc.Format("board.you", entry.PlayerName) : entry.PlayerName, 430f, color);
            Cell(row, Format(entry.Score, board), 160f, color);
        }

        /// <summary>Čas se ukazuje jako čas, počty jako zkrácená velká čísla.</summary>
        private static string Format(long value, LeaderboardDef board) =>
            board.IsTime ? DurationFormat.Human(value / 1000.0) : Numbers.Format(value);

        /// <summary>
        /// Co má hráč právě teď — musí sedět s tím, co posílá
        /// <see cref="PlatformCatalog"/>; <c>null</c> = k téhle kategorii teď nic
        /// (rychlost u běhu, který už vzestoupil, výzva, která se nehraje).
        /// </summary>
        private long? CurrentValue(LeaderboardDef board)
        {
            if (board.Id.StartsWith("LB_CHALLENGE_", StringComparison.Ordinal))
            {
                if (_simulation.Scenario is not { } scenario || PlatformCatalog.ChallengeBoardId(scenario.Id) != board.Id)
                {
                    return null;
                }

                return _simulation.ScenarioWonTick >= 0
                    ? (long)Math.Round(_simulation.ScenarioWonTick * 1000.0 / Simulation.TicksPerSecond)
                    : PlatformCatalog.GameMilliseconds(_simulation);
            }

            return board.Id switch
            {
                "LB_TOTAL_POWER" => (long)Math.Min(_simulation.TotalPower(), long.MaxValue / 2),
                "LB_PEAK_POPULATION" => Math.Max(_simulation.PeakPopulation, (long)_simulation.Population),
                "LB_ASCENSIONS" => _simulation.AscensionLevel,
                "LB_LEGACIES" => _simulation.LegacyDepth,
                "LB_GRAND_WORK" => _simulation.GrandWorkStage,
                "LB_BUILDINGS" => _simulation.Buildings.Length,
                "LB_CITIES_ABSORBED" => _simulation.CitiesJoined,
                "LB_TILES_EXPLORED" => _simulation.Fog.ExploredChunks,
                PlatformCatalog.BoardGalaxyStars => _galaxyStars,
                PlatformCatalog.BoardFastestAscension when _simulation.AscensionLevel == 0 && _simulation.LegacyDepth == 0
                    => PlatformCatalog.GameMilliseconds(_simulation),
                _ => null,
            };
        }
    }
}
