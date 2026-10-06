#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Panel „co teď" vlevo uprostřed (MonoGame <c>ObjectiveTracker</c>):
    /// nahoře jeden zvýrazněný hlavní cíl s návodem, pruhem pokroku a tlačítkem
    /// „Ukaž mi", pod ním drobně, co běží zároveň. Obsah vybírá
    /// <see cref="Objectives"/>; tady se jen staví prvky.
    ///
    /// <para>Přestavuje se jen při změně (splněný úkol, krok průvodce, konec
    /// scénáře); pokrok se dopisuje několikrát za sekundu.</para>
    /// </summary>
    public sealed class ObjectivesView
    {
        private readonly HudContext _hud;
        private readonly Objectives _objectives;
        private readonly VisualElement _panel;
        private readonly Action<FocusHint> _onFocus;
        private readonly Action _onSkipGuide;
        private readonly List<Slot> _slots = new List<Slot>();
        private Label? _scenarioTime;

        public ObjectivesView(HudContext hud, VisualElement root, Objectives objectives, Action<FocusHint> onFocus, Action onSkipGuide)
        {
            _hud = hud;
            _objectives = objectives;
            _onFocus = onFocus;
            _onSkipGuide = onSkipGuide;
            _panel = root.Q<VisualElement>("objectives");
        }

        /// <summary>Přestaví panel, když se obsah změnil; jinak nic.</summary>
        public void RebuildIfNeeded()
        {
            if (_objectives.NeedsRebuild(_hud.Simulation))
            {
                Rebuild();
            }
        }

        /// <summary>Pokrok a odpočet scénáře.</summary>
        public void RefreshProgress()
        {
            var sim = _hud.Simulation;
            foreach (var slot in _slots)
            {
                var (current, target, fraction) = Objectives.Progress(sim, slot.Condition);
                if (current != slot.Current)
                {
                    slot.Current = current;
                    slot.Progress.text = $"{current} / {target}";
                    slot.Fill.style.width = Length.Percent((float)(fraction * 100.0));
                }
            }

            if (_scenarioTime != null)
            {
                _scenarioTime.text = Objectives.ScenarioTimeLeft(_hud.Ui.Loc, sim);
            }
        }

        private void Rebuild()
        {
            var loc = _hud.Ui.Loc;
            var tips = _hud.Ui.Tooltips;
            var panel = _objectives.Build(_hud.Ui.Content, loc, _hud.Simulation);
            _panel.Clear();
            _slots.Clear();
            _scenarioTime = null;

            if (panel.Headline is { } headline)
            {
                var card = new VisualElement();
                card.AddToClassList("civ-objective-card");
                var caption = UiKit.Label(loc[headline.CaptionKey], "civ-text-accent");
                tips.Attach(caption, () => loc["tip.objective"]);
                card.Add(caption);
                card.Add(UiKit.Label(headline.Name, "civ-objective-name"));
                card.Add(UiKit.Label(headline.Hint, "civ-objective-hint"));
                AddProgress(card, headline.Condition, tall: true);

                if (headline.Focus.Kind != FocusKind.None)
                {
                    var focus = headline.Focus;
                    card.Add(UiKit.SmallButton(loc["hud.showMe"], () => _onFocus(focus), loc["tip.showMe"], tips));
                }

                if (headline.IsGuide)
                {
                    card.Add(UiKit.SmallButton(loc["hud.skipGuide"], _onSkipGuide, loc["tip.skipGuide"], tips));
                }

                _panel.Add(card);
            }

            if (panel.ScenarioOutcomeKey is { } outcome)
            {
                _panel.Add(UiKit.Label(loc[outcome], outcome == "scenario.won" ? "civ-text-good" : "civ-text-bad"));
            }
            else if (panel.ScenarioTimed)
            {
                _scenarioTime = UiKit.Label(string.Empty, "civ-objective-name");
                _panel.Add(_scenarioTime);
            }

            if (panel.SideGoals.Count > 0)
            {
                var other = UiKit.Label(loc["hud.otherGoals"], "civ-text-accent");
                tips.Attach(other, () => loc["tip.quests"]);
                _panel.Add(other);
                foreach (var goal in panel.SideGoals)
                {
                    var slot = new VisualElement();
                    slot.AddToClassList("civ-objective-side");
                    slot.Add(UiKit.Label(goal.Name, "civ-wrap"));
                    AddProgress(slot, goal.Condition, tall: false);
                    string tooltip = goal.Tooltip;
                    tips.Attach(slot, () => tooltip);
                    _panel.Add(slot);
                }
            }

            _panel.style.display = _panel.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshProgress();
        }

        private void AddProgress(VisualElement parent, GoalCondition condition, bool tall)
        {
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("civ-bar");
            if (tall)
            {
                bar.AddToClassList("civ-bar-tall");
            }

            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("civ-bar-fill");
            bar.Add(fill);
            parent.Add(bar);
            var progress = UiKit.Label(string.Empty, "civ-objective-progress");
            parent.Add(progress);
            _slots.Add(new Slot(condition, progress, fill));
        }

        private sealed class Slot
        {
            public Slot(GoalCondition condition, Label progress, VisualElement fill)
            {
                Condition = condition;
                Progress = progress;
                Fill = fill;
            }

            public GoalCondition Condition { get; }

            public Label Progress { get; }

            public VisualElement Fill { get; }

            public long Current { get; set; } = -1;
        }
    }
}
