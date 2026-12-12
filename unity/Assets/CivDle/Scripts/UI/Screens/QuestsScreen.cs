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

            var card = QuestCard(list, "civ-quest-citizen");
            var title = TitleRow(card, sim.PendingCitizenName);
            title.Add(UiKit.Label(loc.Format("citizen.timeLeft", DurationFormat.FromTicks(sim.PendingCitizenRequest.TicksLeft)), "civ-quest-pill"));
            card.Add(UiKit.Label(loc.Format("citizen.line", sim.PendingCitizenName, loc[def.TextKey]), "civ-quest-desc"));
            var needs = new CivDle.UI.Hud.CostGrid(Ui, def.Cost);
            needs.Refresh(sim, colorCues: Ui.Settings.Current.ColorCues);
            card.Add(needs.Root);
            if (sim.CanHelpCitizen())
            {
                var help = UiKit.SmallButton(loc["citizen.help"], () =>
                {
                    _simulation.TryHelpCitizen();
                    Rebuild();
                });
                help.AddToClassList("civ-quest-deliver");
                card.Add(help);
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

            var card = QuestCard(list, canDeliver ? "civ-quest-ready" : "civ-quest-contract");

            // Termín barvou: poslední čtvrtina červená.
            double left = def.DurationTicks > 0 ? state.TicksLeft / (double)def.DurationTicks : 0;
            var title = TitleRow(card, loc[def.NameKey]);
            var time = UiKit.Label(loc.Format("contract.timeLeft", DurationFormat.FromTicks(state.TicksLeft)), "civ-quest-pill");
            time.EnableInClassList("civ-quest-pill-bad", left < 0.25);
            title.Add(time);

            var resource = Ui.Content.Resources[def.DemandResourceIndex];
            long shown = Math.Min(stock, state.DemandAmount);
            ProgressRow(card, $"icon.{resource.Id}", loc[resource.NameKey],
                state.DemandAmount > 0 ? shown / (double)state.DemandAmount : 1.0,
                $"{Numbers.Format(shown)} / {Numbers.Format(state.DemandAmount)}");

            var footer = new VisualElement();
            footer.AddToClassList("civ-quest-footer");
            Rewards(footer, _simulation.ContractReward(slot), def.LegacyPoints);
            if (canDeliver)
            {
                var deliver = UiKit.SmallButton(loc["contract.deliver"], () =>
                {
                    // Text odměny PŘED odevzdáním — pak už je slot prázdný.
                    string reward = RewardLine(slot, def);
                    if (_simulation.TryFulfilContract(slot))
                    {
                        _paidLine = loc.Format("contract.paid", reward);
                    }

                    Rebuild();
                });
                deliver.AddToClassList("civ-quest-deliver");
                footer.Add(deliver);
            }
            else
            {
                footer.Add(UiKit.Label(loc.Format("contract.notEnough", Math.Max(1, state.DemandAmount - stock)), "civ-quest-missing"));
            }

            card.Add(footer);
            Ui.Tooltips.Attach(card, () => loc["tip.contracts"]);
        }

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
                    var done = new VisualElement();
                    done.AddToClassList("civ-quest-chips");
                    Chip(done, loc[challenge.NameKey], "civ-quest-chip-done");
                    list.Add(done);
                    continue;
                }

                // Pokrok od vydání sady — dnešní číslo, ne celoherní metrika.
                long progress = _simulation.ChallengeProgress(slot);
                long target = challenge.Condition.Target;
                var card = QuestCard(list, "civ-quest-daily");
                TitleRow(card, loc[challenge.NameKey]);
                card.Add(UiKit.Label(loc[challenge.DescriptionKey], "civ-quest-desc"));
                ProgressRow(card, null, null, target > 0 ? Math.Min(progress, target) / (double)target : 1.0,
                    $"{Numbers.Format(Math.Min(progress, target))} / {Numbers.Format(target)}");
                var footer = new VisualElement();
                footer.AddToClassList("civ-quest-footer");
                Rewards(footer, challenge.Reward, 0);
                card.Add(footer);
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
                    ActiveRow(list, loc[quest.NameKey], loc[quest.DescriptionKey], quest.Condition, quest.Reward, quest.Id, late: true);
                }
            }

            long target = sim.DynamicQuestTarget;
            var dynamic = content.QuestsDynamic;
            ActiveRow(list, loc.Format("quest.dynamic", target), loc.Format("quest.dynamic.desc", target),
                new GoalCondition(dynamic.BaseCondition.Kind, dynamic.BaseCondition.Param, target), dynamic.BaseReward, null);

            // Splněné a přerostlé jako drobné štítky — dřív každý celou kartou
            // a seznam splněných odsunul aktivní cíle daleko pod okraj.
            VisualElement? completed = null;
            for (int i = 0; i < content.Quests.Count; i++)
            {
                if (sim.IsQuestCompleted(i))
                {
                    if (completed == null)
                    {
                        Header(list, loc["panel.quests.completed"]);
                        completed = new VisualElement();
                        completed.AddToClassList("civ-quest-chips");
                        list.Add(completed);
                    }

                    Chip(completed, "✓ " + loc[content.Quests[i].NameKey], "civ-quest-chip-done");
                }
            }

            // Přerostlé: automatika je udělala jinak, než je úkol počítá — šedě, bez odměny.
            VisualElement? retired = null;
            for (int i = 0; i < content.Quests.Count; i++)
            {
                if (sim.IsQuestRetired(i))
                {
                    if (retired == null)
                    {
                        var header = Header(list, loc["panel.quests.retired"]);
                        Ui.Tooltips.Attach(header, () => loc["tip.questRetired"]);
                        retired = new VisualElement();
                        retired.AddToClassList("civ-quest-chips");
                        list.Add(retired);
                    }

                    Chip(retired, loc[content.Quests[i].NameKey], "civ-quest-chip-retired");
                }
            }
        }

        private void ActiveRow(VisualElement list, string name, string description, GoalCondition condition,
            IReadOnlyList<ResourceAmount> reward, string? questId, bool late = false)
        {
            var loc = Ui.Loc;
            var content = Ui.Content;
            long current = Math.Min(_simulation.EvaluateMetric(condition.Kind, condition.Param), condition.Target);
            var card = QuestCard(list, late ? "civ-quest-late" : "civ-quest-active");
            TitleRow(card, name);
            card.Add(UiKit.Label(description, "civ-quest-desc"));
            ProgressRow(card, null, null, condition.Target > 0 ? current / (double)condition.Target : 1.0,
                $"{Numbers.Format(current)} / {Numbers.Format(condition.Target)}");

            var footer = new VisualElement();
            footer.AddToClassList("civ-quest-footer");
            Rewards(footer, reward, 0);

            // Velký cíl odměňuje pomníkem — hráč má vidět, za čím jde.
            if (questId != null)
            {
                foreach (var building in content.Buildings.All)
                {
                    if (building.UnlockedBy == $"quest:{questId}")
                    {
                        var unlock = new VisualElement();
                        unlock.AddToClassList("civ-quest-unlock");
                        unlock.Add(UiKit.Icon(Ui.Icon(building.Id) ?? Ui.Icon("ui.trophy"), 20f));
                        unlock.Add(UiKit.Label(loc.Format("panel.unlocks", loc[building.NameKey]), "civ-quest-unlock-text"));
                        footer.Add(unlock);
                    }
                }
            }

            if (footer.childCount > 0)
            {
                card.Add(footer);
            }
        }

        /// <summary>Karta cíle s barevným proužkem vlevo podle druhu (úkol, velký cíl, zakázka).</summary>
        private static VisualElement QuestCard(VisualElement list, string kind)
        {
            var card = new VisualElement();
            card.AddToClassList("civ-quest-card");
            card.AddToClassList(kind);
            list.Add(card);
            return card;
        }

        private static VisualElement TitleRow(VisualElement card, string title)
        {
            var row = new VisualElement();
            row.AddToClassList("civ-quest-title-row");
            row.Add(UiKit.Label(title, "civ-quest-title"));
            card.Add(row);
            return row;
        }

        /// <summary>Pruh postupu přes celou kartu a číslo vpravo (volitelně ikona a jméno suroviny).</summary>
        private void ProgressRow(VisualElement card, string? iconId, string? label, double fraction, string value)
        {
            var row = new VisualElement();
            row.AddToClassList("civ-quest-progress");
            if (iconId != null)
            {
                row.Add(UiKit.Icon(Ui.Icon(iconId), 18f));
            }

            if (label != null)
            {
                row.Add(UiKit.Label(label, "civ-quest-progress-label"));
            }

            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("civ-quest-bar");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("civ-quest-bar-fill");
            fill.style.width = Length.Percent((float)(Math.Max(0, Math.Min(1, fraction)) * 100.0));
            bar.Add(fill);
            row.Add(bar);
            var number = UiKit.Label(value, "civ-quest-progress-value");
            number.EnableInClassList("civ-quest-progress-full", fraction >= 1.0);
            row.Add(number);
            card.Add(row);
        }

        /// <summary>Odměna jako štítky s ikonou suroviny (a body Odkazu).</summary>
        private void Rewards(VisualElement parent, IReadOnlyList<ResourceAmount> reward, int legacyPoints)
        {
            if (reward.Count == 0 && legacyPoints <= 0)
            {
                return;
            }

            var row = new VisualElement();
            row.AddToClassList("civ-quest-rewards");
            foreach (var amount in reward)
            {
                var resource = Ui.Content.Resources[amount.ResourceIndex];
                var chip = new VisualElement();
                chip.AddToClassList("civ-quest-reward");
                chip.Add(UiKit.Icon(Ui.Icon($"icon.{resource.Id}"), 16f));
                chip.Add(UiKit.Label("+" + Numbers.Format(amount.Amount), "civ-quest-reward-amount"));
                Ui.Tooltips.Attach(chip, Ui.Loc[resource.NameKey]);
                row.Add(chip);
            }

            if (legacyPoints > 0)
            {
                var chip = new VisualElement();
                chip.AddToClassList("civ-quest-reward");
                chip.Add(UiKit.Icon(Ui.Icon("ui.legacy"), 16f));
                chip.Add(UiKit.Label(Ui.Loc.Format("contract.legacyReward", legacyPoints), "civ-quest-reward-amount"));
                row.Add(chip);
            }

            parent.Add(row);
        }

        private static void Chip(VisualElement parent, string text, string kind)
        {
            var chip = UiKit.Label(text, "civ-quest-chip");
            chip.AddToClassList(kind);
            parent.Add(chip);
        }

        private static Label Header(VisualElement list, string text)
        {
            var label = UiKit.Label(text, "civ-quest-header");
            list.Add(label);
            return label;
        }
    }
}
