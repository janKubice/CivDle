#nullable enable
using System;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Obrana (převod MonoGame <c>FrontierScreen</c>): co přijde, kdy a čím se
    /// to dá zastavit. Ukazuje i <b>obranné budovy, které hráč ještě nemá</b>
    /// — to je informace, kvůli které se sem podívá poprvé.
    ///
    /// <para>Odpočet se hýbe i s otevřeným panelem; je to jediné číslo, kvůli
    /// kterému má smysl se dívat déle než vteřinu. Čte simulaci, nic v ní
    /// nemění.</para>
    /// </summary>
    public sealed class FrontierScreen : DialogScreen
    {
        private readonly Simulation _simulation;
        private Label? _countdown;

        public FrontierScreen(UiContext ui, Simulation simulation)
            : base(ui, 660f)
        {
            _simulation = simulation;
            Rebuild();
        }

        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (_countdown != null)
            {
                _countdown.text = CountdownText();
            }
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["frontier.title"]);
            _countdown = Line(Body, CountdownText(), UiPalette.Accent, center: true);

            var list = RememberScroll(380f);
            AddScore(list);
            AddNextWave(list);
            AddDefenders(list);
            AddAttackerKinds(list);
            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private string CountdownText()
        {
            var loc = Ui.Loc;
            var frontier = _simulation.Frontier;
            if (frontier.Count > 0)
            {
                return loc.Format("frontier.enemies", frontier.Count);
            }

            double seconds = Math.Max(0, frontier.NextWaveTick - _simulation.TickCount) / Simulation.TicksPerSecond;
            return loc.Format("frontier.calm", DurationFormat.Human(seconds));
        }

        private void AddScore(VisualElement box)
        {
            var loc = Ui.Loc;
            var frontier = _simulation.Frontier;
            Header(box, loc["frontier.score"]);
            Line(box, loc.Format("frontier.killed", frontier.Killed), UiPalette.Good);

            // „Kolik jich prošlo" je ta správná míra neúspěchu: zásah město
            // nezničí, jen vyřadí budovu z výroby, takže se to jinak pozná těžko.
            Line(box, loc.Format("frontier.reached", frontier.ReachedCity), frontier.ReachedCity > 0 ? UiPalette.Bad : UiPalette.TextDim);
        }

        private void AddNextWave(VisualElement box)
        {
            var loc = Ui.Loc;
            var content = Ui.Content.Frontier;
            if (!content.IsAvailable)
            {
                return;
            }

            Header(box, loc["frontier.nextWave"]);
            foreach (var entry in content.WaveAt(_simulation.Frontier.NextWave))
            {
                var def = content.Attackers[entry.AttackerIndex];
                Line(box, loc.Format("frontier.waveEntry", entry.Count, loc[$"attacker.{def.Id}"]), UiPalette.Text);
            }
        }

        /// <summary>Co ve městě střílí — a co by mohlo (zamčené taky).</summary>
        private void AddDefenders(VisualElement box)
        {
            var loc = Ui.Loc;
            var buildings = Ui.Content.Buildings;
            Header(box, loc["frontier.defenders"]);
            bool any = false;
            for (int i = 0; i < buildings.Count; i++)
            {
                var def = buildings[i];
                if (!def.IsArmed)
                {
                    continue;
                }

                any = true;
                long standing = _simulation.CountBuildingsOfType(i);
                var card = Card(box);
                Line(card, loc.Format("frontier.defender", loc[def.NameKey], standing), standing > 0 ? UiPalette.Good : UiPalette.Text);
                var rule = def.Defense!;
                Line(card, loc.Format("frontier.defenderStats", rule.Range, rule.Damage), UiPalette.TextDim);
            }

            if (!any)
            {
                Line(box, loc["frontier.noDefenders"], UiPalette.Warn);
            }
        }

        private void AddAttackerKinds(VisualElement box)
        {
            var loc = Ui.Loc;
            Header(box, loc["frontier.kinds"]);
            foreach (var def in Ui.Content.Frontier.Attackers)
            {
                Line(box, loc.Format("frontier.kind", loc[$"attacker.{def.Id}"], def.Health, def.Damage), UiPalette.Text);
            }
        }
    }
}
