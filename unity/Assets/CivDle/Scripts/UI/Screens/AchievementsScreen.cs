#nullable enable
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Achievementy (převod MonoGame <c>AchievementsScreen</c>): odemčené
    /// zeleně s popisem, zamčené šedě, skryté a dosud zamčené jen „???".
    /// Účet-wide — přetrvávají napříč hrami. Simulace mezitím stojí.
    /// </summary>
    public sealed class AchievementsScreen : DialogScreen
    {
        private readonly Simulation _simulation;

        public AchievementsScreen(UiContext ui, Simulation simulation)
            : base(ui, 520f)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var achievements = Ui.Content.Achievements;
            int unlocked = 0;
            for (int i = 0; i < achievements.Count; i++)
            {
                unlocked += _simulation.IsAchievementUnlocked(i) ? 1 : 0;
            }

            SetTitle(loc["hud.achievements"], loc.Format("achievement.unlockedCount", unlocked, achievements.Count));
            var list = RememberScroll(420f);
            for (int i = 0; i < achievements.Count; i++)
            {
                AddRow(list, i);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private void AddRow(VisualElement list, int index)
        {
            var loc = Ui.Loc;
            var achievement = Ui.Content.Achievements[index];
            bool unlocked = _simulation.IsAchievementUnlocked(index);

            // Splněný a nesplněný úspěch se musí lišit na první pohled —
            // vitrína, ve které je všechno stejné, nic neříká.
            var card = Card(list, unlocked ? UiPalette.PanelGood : UiPalette.PanelDeep);
            if (!unlocked && achievement.Hidden)
            {
                Line(card, loc["achievement.hidden"], UiPalette.TextDim);
                return;
            }

            Line(card, loc[achievement.NameKey], unlocked ? UiPalette.TextBright : UiPalette.TextDim);
            Line(card, loc[achievement.DescriptionKey], UiPalette.Text);
            Line(card, unlocked ? loc["quest.done"] : loc["achievement.locked"], unlocked ? UiPalette.Good : UiPalette.TextDim);
        }
    }
}
