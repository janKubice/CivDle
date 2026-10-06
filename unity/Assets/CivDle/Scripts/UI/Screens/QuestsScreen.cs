#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Úkoly ve dvou sloupcích (převod MonoGame <c>QuestsScreen</c>): vlevo
    /// krátké smyčky — prosba obyvatele, nástěnka zakázek, dnešní výzvy —,
    /// vpravo úkoly (běžící, Velké cíle, nekonečný, splněné, přerostlé).
    /// Výška se řídí oknem. Simulace mezitím stojí.
    /// </summary>
    public sealed class QuestsScreen : DialogScreen
    {
        private const float ColumnWidth = 470f;
        private readonly Simulation _simulation;

        /// <summary>
        /// „Zaplaceno: …" po odevzdání zakázky — toast ze simulace přijde až po
        /// zavření okna (simulace stojí), hráč ale potřebuje vidět výplatu hned.
        /// </summary>
        private string? _paidLine;

        public QuestsScreen(UiContext ui, Simulation simulation)
            : base(ui, ColumnWidth * 2 + 40f)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["hud.quests"]);
            float listHeight = Mathf.Clamp(Screen.height / Mathf.Max(0.5f, Ui.Settings.Current.UiScaleFor(Screen.height)) - 220f, 320f, 720f);

            var columns = new VisualElement();
            columns.style.flexDirection = FlexDirection.Row;
            columns.style.justifyContent = Justify.Center;

            var board = RememberScroll(listHeight, "board");
            board.style.width = ColumnWidth;
            AddCitizenRequest(board);
            AddContracts(board);
            AddDailyChallenges(board);
            if (board.contentContainer.childCount > 0)
            {
                board.style.marginRight = 20f;
                columns.Add(board);
            }

            var quests = RememberScroll(listHeight, "quests");
            quests.style.width = ColumnWidth;
            AddQuests(quests);
            columns.Add(quests);

            Body.Add(columns);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Prosba obyvatele úplně nahoře — jediná položka, za kterou stojí
        /// konkrétní člověk, a jediná, která se dá minout nadobro.
        /// </summary>
        private void AddCitizenRequest(VisualElement list)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            if (!sim.CitizensEnabled)
            {
                return;
            }

            Header(list, loc["citizen.request.title"]);
            if (sim.PendingCitizenDef is not { } def)
            {
                Line(list, loc["citizen.waiting"], UiPalette.TextDim);
                return;
            }

            var card = Card(list, UiPalette.Panel, new Rgba(UiPalette.TextBright, 0.5f), 1f);
            Line(card, loc.Format("citizen.line", sim.PendingCitizenName, loc[def.TextKey]), UiPalette.TextBright);
            Line(card, loc.Format("citizen.needs", CostFormat.Line(Ui.Content, loc, def.Cost)), UiPalette.TextBright);
            Line(card, loc.Format("citizen.timeLeft", DurationFormat.FromTicks(sim.PendingCitizenRequest.TicksLeft)), UiPalette.Text);
            if (sim.CanHelpCitizen())
            {
                card.Add(UiKit.SmallButton(loc["citizen.help"], () =>
                {
                    _simulation.TryHelpCitizen();
                    Rebuild();
                }));
            }

            Ui.Tooltips.Attach(card, () => loc["tip.citizens"]);
        }

        /// <summary>Nástěnka zakázek — nejkratší smyčka ve hře, takže první.</summary>
        private void AddContracts(VisualElement list)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            if (!sim.ContractsEnabled)
            {
                return;
            }

            Header(list, loc["contract.board"]);
            if (_paidLine != null)
            {
                Line(list, _paidLine, UiPalette.Good);
            }

            bool anyOffer = false;
            for (int slot = 0; slot < sim.ContractSlots.Length; slot++)
            {
                if (sim.ContractAt(slot) is { } def)
                {
                    anyOffer = true;
                    ContractRow(list, slot, def);
                }
            }

            // Prázdná nástěnka musí říct proč, jinak vypadá jako rozbitá funkce.
            if (!anyOffer)
            {
                Line(list, loc["contract.waiting"], UiPalette.TextDim);
            }
        }

        /// <summary>Odměna zakázky slovy: suroviny (škálované) a body Odkazu (pevné) zvlášť.</summary>
        private string RewardLine(int slot, ContractDef def)
        {
            var loc = Ui.Loc;
            string resources = CostFormat.Line(Ui.Content, loc, _simulation.ContractReward(slot));
            return def.LegacyPoints > 0
                ? $"{resources}, {loc.Format("contract.legacyReward", def.LegacyPoints)}"
                : resources;
        }

        /// <summary>
        /// Zakázka: co chce, jak daleko sklad je, co za to dá, kolik zbývá času —
        /// a splnitelná hlasitě s velkým tlačítkem (tichá věta nestačila).
        /// </summary>
        private void ContractRow(VisualElement list, int slot, ContractDef def)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var state = sim.ContractSlots[slot];
            bool canDeliver = sim.CanFulfilContract(slot);
            long stock = (long)sim.GetResource(def.DemandResourceIndex);

            var card = Card(list,
                canDeliver ? UiPalette.Panel : UiPalette.PanelDeep,
                canDeliver ? new Rgba(UiPalette.Good, 0.9f) : new Rgba(UiPalette.Accent, 0.55f),
                canDeliver ? 2f : 1f);
            Line(card, loc[def.NameKey], UiPalette.TextBright);
            Line(card, loc.Format("contract.demand", loc[Ui.Content.Resources[def.DemandResourceIndex].NameKey], state.DemandAmount), UiPalette.TextBright);

            long shown = Math.Min(stock, state.DemandAmount);
            card.Add(ProgressBar(state.DemandAmount > 0 ? shown / (double)state.DemandAmount : 1.0, ColumnWidth - 54f));
            Line(card, $"{Numbers.Format(shown)} / {Numbers.Format(state.DemandAmount)}", canDeliver ? UiPalette.Good : UiPalette.Text);
            Line(card, loc.Format("contract.rewardLabel", RewardLine(slot, def)), UiPalette.Good);

            // Termín barvou: poslední čtvrtina červená.
            double left = def.DurationTicks > 0 ? state.TicksLeft / (double)def.DurationTicks : 0;
            Line(card, loc.Format("contract.timeLeft", DurationFormat.FromTicks(state.TicksLeft)), left < 0.25 ? UiPalette.Bad : UiPalette.Text);

            if (canDeliver)
            {
                Line(card, "✓ " + loc["contract.ready"], UiPalette.Good);
                card.Add(UiKit.MenuButton(loc["contract.deliver"], () =>
                {
                    // Text odměny PŘED odevzdáním — pak už je slot prázdný.
                    string reward = RewardLine(slot, def);
                    if (_simulation.TryFulfilContract(slot))
                    {
                        _paidLine = loc.Format("contract.paid", reward);
                    }

                    Rebuild();
                }));
            }
            else
            {
                Line(card, loc.Format("contract.notEnough", Math.Max(1, state.DemandAmount - stock)), UiPalette.Warn);
            }

            Ui.Tooltips.Attach(card, () => loc["tip.contracts"]);
        }

        /// <summary>Dnešní výzvy — platí jen dnes, takže je hráč vidí před úkoly.</summary>
        private void AddDailyChallenges(VisualElement list)
        {
            var loc = Ui.Loc;
            var catalog = Ui.Content.Challenges;
            var active = _simulation.ActiveChallenges;
            if (!catalog.IsEnabled || active.Count == 0)
            {
                return;
            }

            Header(list, loc["hud.challenges"]);
            for (int slot = 0; slot < active.Count; slot++)
            {
                var challenge = catalog.Challenges[active[slot]];
                if (_simulation.IsChallengeDone(slot))
                {
                    CompletedRow(list, loc[challenge.NameKey]);
                    continue;
                }

                // Pokrok od vydání sady — dnešní číslo, ne celoherní metrika.
                long progress = _simulation.ChallengeProgress(slot);
                long target = challenge.Condition.Target;
                var card = Card(list, UiPalette.PanelDeep, new Rgba(UiPalette.Accent, 0.55f), 1f);
                Line(card, loc[challenge.NameKey], UiPalette.TextBright);
                Line(card, loc[challenge.DescriptionKey], UiPalette.Text);
                card.Add(ProgressBar(target > 0 ? Math.Min(progress, target) / (double)target : 1.0, ColumnWidth - 54f, tall: false));
                Line(card, $"{Math.Min(progress, target)} / {target}   "
                    + loc.Format("panel.reward", CostFormat.Line(Ui.Content, loc, challenge.Reward)), UiPalette.Good);
                Ui.Tooltips.Attach(card, () => loc["tip.challenges"]);
            }

            Line(list, loc["challenge.resetsAt"], UiPalette.TextDim);
        }

        /// <summary>Úkoly: běžící, Velké cíle, nekonečný, splněné a přerostlé.</summary>
        private void AddQuests(VisualElement list)
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            var sim = _simulation;

            Header(list, loc["panel.quests.active"]);
            for (int i = 0; i < content.Quests.Count; i++)
            {
                if (sim.IsQuestActive(i) && content.Quests[i].Group == QuestGroup.Start)
                {
                    var quest = content.Quests[i];
                    ActiveRow(list, loc[quest.NameKey], loc[quest.DescriptionKey], quest.Condition, quest.Reward, quest.Id);
                }
            }

            // Velké cíle mají vlastní nadpis — dlouhé cíle s odměnou, kterou jde ukázat.
            bool anyLate = false;
            for (int i = 0; i < content.Quests.Count; i++)
            {
                if (sim.IsQuestActive(i) && content.Quests[i].Group == QuestGroup.Late)
                {
                    if (!anyLate)
                    {
                        Header(list, loc["panel.quests.late"]);
                        anyLate = true;
                    }

                    var quest = content.Quests[i];
                    ActiveRow(list, loc[quest.NameKey], loc[quest.DescriptionKey], quest.Condition, quest.Reward, quest.Id);
                }
            }

            long target = sim.DynamicQuestTarget;
            var dynamic = content.QuestsDynamic;
            ActiveRow(list, loc.Format("quest.dynamic", target), loc.Format("quest.dynamic.desc", target),
                new GoalCondition(dynamic.BaseCondition.Kind, dynamic.BaseCondition.Param, target), dynamic.BaseReward, null);

            bool anyCompleted = false;
            for (int i = 0; i < content.Quests.Count; i++)
            {
                if (sim.IsQuestCompleted(i))
                {
                    if (!anyCompleted)
                    {
                        Header(list, loc["panel.quests.completed"]);
                        anyCompleted = true;
                    }

                    CompletedRow(list, loc[content.Quests[i].NameKey]);
                }
            }

            // Přerostlé: automatika je udělala jinak, než je úkol počítá — šedě, bez odměny.
            bool anyRetired = false;
            for (int i = 0; i < content.Quests.Count; i++)
            {
                if (sim.IsQuestRetired(i))
                {
                    if (!anyRetired)
                    {
                        var header = Header(list, loc["panel.quests.retired"]);
                        Ui.Tooltips.Attach(header, () => loc["tip.questRetired"]);
                        anyRetired = true;
                    }

                    Line(list, "· " + loc[content.Quests[i].NameKey], UiPalette.TextFaint);
                }
            }
        }

        private void ActiveRow(VisualElement list, string name, string description, GoalCondition condition,
            IReadOnlyList<ResourceAmount> reward, string? questId)
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            long current = Math.Min(_simulation.EvaluateMetric(condition.Kind, condition.Param), condition.Target);
            var card = Card(list, UiPalette.Panel, new Rgba(0, 0, 0, 0), 0f);
            Line(card, name, UiPalette.Accent);
            Line(card, description, new Rgba(211, 211, 211));
            card.Add(ProgressBar(condition.Target > 0 ? current / (double)condition.Target : 1.0, ColumnWidth - 54f));
            Line(card, $"{current} / {condition.Target}", UiPalette.Good);
            if (reward.Count > 0)
            {
                Line(card, loc.Format("panel.reward", CostFormat.Line(content, loc, reward)), new Rgba(128, 128, 128));
            }

            // Velký cíl odměňuje pomníkem — hráč má vidět, za čím jde.
            if (questId != null)
            {
                foreach (var building in content.Buildings.All)
                {
                    if (building.UnlockedBy == $"quest:{questId}")
                    {
                        Line(card, loc.Format("panel.unlocks", loc[building.NameKey]), UiPalette.Warn);
                    }
                }
            }
        }

        private void CompletedRow(VisualElement list, string name)
        {
            var card = Card(list, UiPalette.Panel, new Rgba(0, 0, 0, 0), 0f);
            card.style.flexDirection = FlexDirection.Row;
            card.style.justifyContent = Justify.SpaceBetween;
            card.style.paddingTop = 6f;
            card.style.paddingBottom = 6f;
            Line(card, name, UiPalette.TextDim);
            Line(card, Ui.Loc["quest.done"], new Rgba(144, 238, 144));
        }

        private static Label Header(VisualElement list, string text)
        {
            var label = UiKit.Label(text, "civ-text-accent");
            label.style.marginTop = 6f;
            list.Add(label);
            return label;
        }

        private static VisualElement Card(VisualElement list, Rgba fill, Rgba border, float borderWidth)
        {
            var card = new VisualElement();
            card.AddToClassList("civ-card");
            card.style.backgroundColor = UiKit.Color(fill);
            card.style.borderTopWidth = borderWidth;
            card.style.borderBottomWidth = borderWidth;
            card.style.borderLeftWidth = borderWidth;
            card.style.borderRightWidth = borderWidth;
            var color = UiKit.Color(border);
            card.style.borderTopColor = color;
            card.style.borderBottomColor = color;
            card.style.borderLeftColor = color;
            card.style.borderRightColor = color;
            list.Add(card);
            return card;
        }
    }
}
