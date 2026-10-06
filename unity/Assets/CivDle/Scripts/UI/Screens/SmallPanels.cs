#nullable enable
using System.Collections.Generic;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Náhodná událost s volbami (MonoGame <c>EventScreen</c>): kupec, učenec,
    /// slavnost… Pod každou volbou je předem vidět, co udělá
    /// (<see cref="EventChoiceSummary"/>); nedostupná volba je ztlumená.
    /// Escape ji nezavře — volba se musí vybrat.
    /// </summary>
    public sealed class EventScreen : DialogScreen
    {
        private readonly Simulation _simulation;
        private readonly int _eventIndex;

        public EventScreen(UiContext ui, Simulation simulation, int eventIndex)
            : base(ui, 460f)
        {
            _simulation = simulation;
            _eventIndex = eventIndex;
            Rebuild();
        }

        /// <summary>Událost se musí rozhodnout, Escape ji nezavře.</summary>
        public override bool HandleEscape() => true;

        protected override void Build()
        {
            var loc = Ui.Loc;
            var def = Ui.Content.Events[_eventIndex];
            SetTitle(loc[def.NameKey]);
            Line(Body, loc[def.DescriptionKey], new Rgba(211, 211, 211), center: true);

            for (int i = 0; i < def.Choices.Count; i++)
            {
                int choiceIndex = i;
                var choice = def.Choices[i];
                var button = new Button(() =>
                {
                    if (_simulation.TryChooseEventOption(_eventIndex, choiceIndex))
                    {
                        Close();
                    }
                });
                button.AddToClassList("civ-button");
                button.AddToClassList("civ-choice");
                var label = UiKit.Label(loc[choice.LabelKey], "civ-text-bright");
                label.pickingMode = PickingMode.Ignore;
                button.Add(label);

                // Co volba udělá — bez toho se hráč rozhoduje naslepo.
                string summary = EventChoiceSummary.Line(Ui.Content, loc, choice);
                if (summary.Length > 0)
                {
                    var effect = UiKit.Label(summary, "civ-wrap");
                    effect.style.color = UiKit.Color(new Rgba(211, 211, 211));
                    effect.pickingMode = PickingMode.Ignore;
                    button.Add(effect);
                }

                button.SetEnabled(_simulation.CanChooseEventOption(_eventIndex, choiceIndex));
                Body.Add(button);
            }
        }
    }

    /// <summary>
    /// „Co se dělo, cos byl pryč" po načtení hry (MonoGame <c>OfflineSummaryScreen</c>):
    /// kolik času uběhlo a co civilizace mezitím vyrobila a postavila.
    /// </summary>
    public sealed class OfflineSummaryScreen : DialogScreen
    {
        private readonly GameContent _content;
        private readonly OfflineSummary _summary;

        public OfflineSummaryScreen(UiContext ui, GameContent content, OfflineSummary summary)
            : base(ui, 460f)
        {
            _content = content;
            _summary = summary;
            Rebuild();
        }

        public override void Update(float deltaTime) => CloseOnConfirm(this, Ui);

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["offline.title"], loc.Format("offline.away", DurationFormat.Human(_summary.CreditedSeconds)));
            Line(Body, loc["offline.gains"], UiPalette.Text, center: true);
            if (_summary.PopulationGain >= 1)
            {
                Line(Body, loc.Format("offline.population", Numbers.Format(_summary.PopulationGain)), UiPalette.Good, center: true);
            }

            if (_summary.BuildingsGain > 0)
            {
                Line(Body, loc.Format("offline.buildings", _summary.BuildingsGain), UiPalette.Good, center: true);
            }

            for (int i = 0; i < _content.Resources.Count && i < _summary.ResourceGains.Length; i++)
            {
                double gain = _summary.ResourceGains[i];
                if (gain >= 1)
                {
                    Line(Body, $"+{Numbers.Format(gain)} {loc[_content.Resources[i].NameKey]}", UiPalette.Good, center: true);
                }
            }

            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Enter a mezerník souhrn zavřou (Escape řeší zásobník).</summary>
        internal static void CloseOnConfirm(UiScreen screen, UiContext ui)
        {
            if ((ui.Keyboard.WasPressed(GameKey.Enter) || ui.Keyboard.WasPressed(GameKey.Space)) && ui.Screens.Top == screen)
            {
                ui.Screens.Pop();
            }
        }
    }

    /// <summary>Denní odměna (MonoGame <c>DailyRewardScreen</c>): série dní a co přinesla.</summary>
    public sealed class DailyRewardScreen : DialogScreen
    {
        private readonly GameContent _content;
        private readonly int _streak;
        private readonly IReadOnlyList<ResourceAmount> _reward;

        public DailyRewardScreen(UiContext ui, GameContent content, int streak, IReadOnlyList<ResourceAmount> reward)
            : base(ui, 420f)
        {
            _content = content;
            _streak = streak;
            _reward = reward;
            Rebuild();
        }

        public override void Update(float deltaTime) => OfflineSummaryScreen.CloseOnConfirm(this, Ui);

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["daily.title"], loc.Format("daily.streak", _streak));
            foreach (var amount in _reward)
            {
                Line(Body, $"+{amount.Amount} {loc[_content.Resources[amount.ResourceIndex].NameKey]}", UiPalette.Good, center: true);
            }

            AddButton(loc["panel.close"], Close);
        }
    }
}
