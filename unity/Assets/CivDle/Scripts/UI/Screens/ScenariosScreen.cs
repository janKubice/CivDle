#nullable enable
using CivDle.Core.Content;
using CivDle.Core.Save;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Výzvy (převod MonoGame <c>ScenariosScreen</c>): krátký běh s jiným
    /// pravidlem a odměnou, která platí v každé další hře. Idle jádro nikdy
    /// nekončí — výzva je hodina, po které se dá říct „hotovo".
    ///
    /// <para>Pravidla a odměna musí být vidět <b>před</b> startem: „guvernér
    /// nestaví" by se hráč jinak dozvěděl až tím, že mu půl hodiny nic
    /// nepřibývá. Svět skládá tok hry (<see cref="IGameFlow.StartChallenge"/>);
    /// co je výhra a prohra, je v simulaci.</para>
    /// </summary>
    public sealed class ScenariosScreen : DialogScreen
    {
        /// <summary>Rozehraná výzva ze samostatného slotu (jméno pro tlačítko „pokračovat").</summary>
        private readonly ScenarioDef? _paused;
        private string? _status;

        public ScenariosScreen(UiContext ui)
            : base(ui, 700f)
        {
            var saves = ui.Saves.Sibling("challenge.civdle");
            if (saves.HasSave)
            {
                _paused = saves.TryLoad(ui.HomeContent, out _)?.Simulation.Scenario;
            }

            Rebuild();
        }

        public override bool IsOverlay => false;

        protected override void Build()
        {
            var loc = Ui.Loc;
            var content = Ui.HomeContent;
            SetTitle(loc["scenarios.title"]);
            Line(Body, loc["scenarios.desc"], LightGray);

            // Kolik výzev hráč dohrál a co dostane za všechny.
            int won = ChallengeRewards.WonCount(content.Scenarios, Ui.Profile.Current.WonChallenges);
            string master = ChallengeRewardNames.ForKey(content, loc, ChallengeRewards.KeyOf(ChallengeRewards.AllChallengesId));
            Line(Body, loc.Format("scenarios.master", won, content.Scenarios.Count, master),
                won == content.Scenarios.Count ? UiPalette.Good : UiPalette.Accent);

            // Bez tohohle by se do výzvy nedalo vrátit — hlavní „Pokračovat"
            // v menu patří hlavnímu městu.
            if (_paused != null)
            {
                var resume = UiKit.MenuButton(loc.Format("scenarios.continue", loc[_paused.NameKey]), () =>
                {
                    _status = Ui.Flow.ContinueChallenge();
                    if (_status != null)
                    {
                        Rebuild();
                    }
                });
                Body.Add(resume);
            }

            if (_status != null)
            {
                Line(Body, _status, UiPalette.Bad);
            }

            var list = RememberScroll(380f);
            for (int i = 0; i < content.Scenarios.Count; i++)
            {
                ScenarioCard(list, content, content.Scenarios[i], i);
            }

            Body.Add(list);
            AddButton(loc["newgame.back"], Close);
        }

        private void ScenarioCard(VisualElement list, GameContent content, ScenarioDef scenario, int index)
        {
            var loc = Ui.Loc;
            var card = Card(list);
            Line(card, loc[scenario.NameKey], UiPalette.TextBright);
            Line(card, loc[scenario.DescriptionKey], UiPalette.Text);
            Line(card, loc.Format("scenarios.goal", GoalText.Of(scenario.Goal, loc)) + "   "
                + loc.Format("scenarios.timeLimit", scenario.HasTimeLimit
                    ? DurationFormat.Human(scenario.TimeLimitSeconds)
                    : loc["scenarios.noTimeLimit"]), UiPalette.Accent);
            for (int i = 0; i < scenario.Rules.Count; i++)
            {
                Line(card, loc[ScenarioText.RuleKey(scenario.Rules[i])], UiPalette.Warn);
            }

            // Odměna je důvod výzvu hrát — vidět před startem, ne až po výhře.
            string reward = ChallengeRewardNames.ForKey(content, loc, ChallengeRewards.KeyOf(scenario.Id));
            if (reward.Length > 0)
            {
                Line(card, loc.Format("scenarios.reward", reward), UiPalette.Good);
            }

            if (Ui.Profile.Current.WonChallenges.Contains(scenario.Id))
            {
                Line(card, loc["scenarios.won"], UiPalette.Good);
            }

            SmallButton(card, loc["scenarios.play"], () => Ui.Flow.StartChallenge(index)).style.alignSelf = Align.FlexStart;
        }
    }
}
