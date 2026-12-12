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
            : base(ui, 980f)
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
            var progress = new VisualElement();
            progress.AddToClassList("civ-challenge-progress");
            progress.Add(UiKit.Icon(Ui.Icon("ui.trophy"), 28f));
            var progressText = new VisualElement();
            progressText.style.flexGrow = 1f;
            var masterLine = UiKit.Label(loc.Format("scenarios.master", won, content.Scenarios.Count, master), "civ-challenge-master");
            masterLine.EnableInClassList("civ-text-good", won == content.Scenarios.Count);
            progressText.Add(masterLine);
            var bar = SlimBar(content.Scenarios.Count > 0 ? won / (double)content.Scenarios.Count : 0, 400f);
            bar.style.alignSelf = Align.FlexStart;
            progressText.Add(bar);
            progress.Add(progressText);
            Body.Add(progress);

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

            var list = RememberScroll(470f);
            var grid = new VisualElement();
            grid.AddToClassList("civ-challenge-grid");
            for (int i = 0; i < content.Scenarios.Count; i++)
            {
                ScenarioCard(grid, content, content.Scenarios[i], i);
            }

            list.Add(grid);
            Body.Add(list);
            AddButton(loc["newgame.back"], Close);
        }

        /// <summary>
        /// Karta výzvy: jméno (a „dohráno"), popis, cíl a čas jako štítky,
        /// pravidla oranžově, odměna s ikonou a tlačítko Hrát vpravo dole.
        /// </summary>
        private void ScenarioCard(VisualElement grid, GameContent content, ScenarioDef scenario, int index)
        {
            var loc = Ui.Loc;
            bool won = Ui.Profile.Current.WonChallenges.Contains(scenario.Id);
            var card = new VisualElement();
            card.AddToClassList("civ-challenge-card");
            card.EnableInClassList("civ-challenge-won", won);

            var head = new VisualElement();
            head.AddToClassList("civ-quest-title-row");
            head.Add(UiKit.Label(loc[scenario.NameKey], "civ-quest-title"));
            if (won)
            {
                var badge = UiKit.Label("✓ " + loc["scenarios.wonShort"], "civ-challenge-badge");
                Ui.Tooltips.Attach(badge, loc["scenarios.won"]);
                head.Add(badge);
            }

            card.Add(head);
            card.Add(UiKit.Label(loc[scenario.DescriptionKey], "civ-quest-desc"));

            var pills = new VisualElement();
            pills.AddToClassList("civ-quest-chips");
            Pill(pills, loc.Format("scenarios.goal", GoalText.Of(scenario.Goal, loc)), "civ-challenge-goal");
            Pill(pills, loc.Format("scenarios.timeLimit", scenario.HasTimeLimit
                ? DurationFormat.Human(scenario.TimeLimitSeconds)
                : loc["scenarios.noTimeLimit"]), "civ-challenge-goal");
            for (int i = 0; i < scenario.Rules.Count; i++)
            {
                Pill(pills, loc[ScenarioText.RuleKey(scenario.Rules[i])], "civ-challenge-rule");
            }

            card.Add(pills);

            var footer = new VisualElement();
            footer.AddToClassList("civ-quest-footer");

            // Odměna je důvod výzvu hrát — vidět před startem, ne až po výhře.
            string key = ChallengeRewards.KeyOf(scenario.Id);
            string reward = ChallengeRewardNames.ForKey(content, loc, key);
            if (reward.Length > 0)
            {
                var unlock = new VisualElement();
                unlock.AddToClassList("civ-quest-unlock");
                unlock.Add(UiKit.Icon(Ui.Icon(RewardIcon(content, key)) ?? Ui.Icon("ui.trophy"), 22f));
                unlock.Add(UiKit.Label(loc.Format("scenarios.reward", reward), "civ-quest-unlock-text"));
                footer.Add(unlock);
            }

            var play = UiKit.SmallButton(loc["scenarios.play"], () => Ui.Flow.StartChallenge(index));
            play.AddToClassList("civ-challenge-play");
            footer.Add(play);
            card.Add(footer);
            grid.Add(card);
        }

        /// <summary>Ikona odměny: budova, kterou výzva odemyká; politika nemá sprite → pohár.</summary>
        private static string RewardIcon(GameContent content, string key)
        {
            foreach (var building in content.Buildings.All)
            {
                if (building.UnlockedBy == key)
                {
                    return building.Id;
                }
            }

            return "ui.trophy";
        }

        private static void Pill(VisualElement parent, string text, string kind)
        {
            var pill = UiKit.Label(text, "civ-quest-chip");
            pill.AddToClassList(kind);
            parent.Add(pill);
        }
    }
}
