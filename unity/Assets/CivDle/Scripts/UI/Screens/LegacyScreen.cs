#nullable enable
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Screens;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Odkaz — druhá prestižní vrstva (převod MonoGame <c>LegacyScreen</c>).
    /// Záměrně oddělený od Vzestupu: jako další panel vedle by s ním splynul
    /// a hráč by nepoznal, že je to hlubší řez. Text i potvrzení na dvě
    /// kliknutí říkají nahlas, co se smaže.
    ///
    /// <para>Jen volá příkazy simulace, žádnou logiku nedrží.</para>
    /// </summary>
    public sealed class LegacyScreen : DialogScreen
    {
        private const float PanelWidth = 520f;
        private static readonly Rgba LightGreen = new Rgba(144, 238, 144);

        private readonly Simulation _simulation;

        /// <summary>Kolik úrovní se kupuje jedním kliknutím (upgrady mají až 50 úrovní).</summary>
        private readonly PurchaseBatch _batch = new PurchaseBatch();

        /// <summary>Čeká tlačítko na potvrzení? (Nevratný krok na dvě kliknutí.)</summary>
        private bool _confirming;

        public LegacyScreen(UiContext ui, Simulation simulation)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            SetTitle(loc["legacy.title"]);
            if (!sim.LegacyAvailable)
            {
                Line(Body, loc["legacy.locked"], UiPalette.TextBright);
                AddButton(loc["panel.close"], Close);
                return;
            }

            Line(Body, loc["legacy.desc"], LightGray);
            bool hasPoints = sim.LegacyPoints > 0;
            Line(Body, loc.Format("legacy.points", sim.LegacyPoints), hasPoints ? UiPalette.TextBright : LightGray, center: true);
            if (sim.LegacyDepth > 0)
            {
                Line(Body, loc.Format("legacy.depth", sim.LegacyDepth), UiPalette.Text, center: true);
            }

            if (hasPoints)
            {
                Line(Body, loc["legacy.spendNow"], UiPalette.Good);
            }

            Body.Add(LeaveAction());
            Body.Add(BatchPicker(_batch));

            var list = RememberScroll(300f);
            var upgrades = Ui.Content.LegacyUpgrades;
            for (int i = 0; i < upgrades.Count; i++)
            {
                UpgradeCard(list, i);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private VisualElement LeaveAction()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var box = new VisualElement();
            if (!sim.CanLeaveLegacy())
            {
                _confirming = false;
                long current = sim.LegacyProgress();
                long target = sim.LegacyRequirement();
                Line(box, loc.Format("legacy.requirement", current, target), UiPalette.TextDim, center: true);
                box.Add(ProgressBar(target > 0 ? current / (double)target : 1.0, PanelWidth - 40f, tall: false));
                return box;
            }

            box.Add(PreviewCard());

            // Dvě kliknutí: Odkaz maže víc než Vzestup a vrátit se nedá.
            var button = new Button(PressLeave)
            {
                text = _confirming ? loc["legacy.confirm"] : loc.Format("legacy.leave", sim.PendingLegacyPoints()),
            };
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-big-button");
            button.AddToClassList("civ-confirm");
            box.Add(button);
            return box;
        }

        /// <summary>Stisk tlačítka Odkazu (i z testů): napoprvé potvrzení, podruhé odchod.</summary>
        internal void PressLeave()
        {
            if (!_confirming)
            {
                _confirming = true;
                Rebuild();
                return;
            }

            _confirming = false;
            _simulation.TryLeaveLegacy();
            Rebuild();
        }

        /// <summary>Rozvaha před nevratným krokem: co přibude, co zmizí, co zůstane.</summary>
        private VisualElement PreviewCard()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var card = new VisualElement();
            card.AddToClassList("civ-card");
            long points = sim.PendingLegacyPoints();
            Line(card, loc.Format("legacy.preview.gain", points, sim.LegacyPoints + points), UiPalette.TextBright);

            int upgradeLevels = 0;
            for (int i = 0; i < Ui.Content.PrestigeUpgrades.Count; i++)
            {
                upgradeLevels += sim.UpgradeLevel(i);
            }

            Line(card, loc.Format("legacy.preview.loses", sim.AscensionLevel, sim.PrestigePoints, upgradeLevels), UiPalette.Warn);
            Line(card, loc["legacy.preview.keeps"], UiPalette.Good);
            Line(card, loc.Format("legacy.preview.next", sim.LegacyRequirement()), UiPalette.TextDim);
            return card;
        }

        private void UpgradeCard(VisualElement list, int upgradeIndex)
        {
            var loc = Ui.Loc;
            var upgrade = Ui.Content.LegacyUpgrades[upgradeIndex];
            var card = Card(list);
            Line(card, loc[upgrade.NameKey], UiPalette.TextBright);
            Line(card, loc[upgrade.DescriptionKey], LightGray);

            // Úroveň se ukazuje vždy, i u nekoupených: hráč hned vidí, že jde
            // o opakovatelný upgrade, a ne o jednorázový uzel.
            Line(card, loc.Format("legacy.level", _simulation.LegacyLevel(upgradeIndex), upgrade.MaxLevel), UiPalette.TextDim);

            // Akce v pevně vysokém pouzdře, ať seznam po koupi neposkakuje.
            var action = new VisualElement();
            action.AddToClassList("civ-action-row");
            card.Add(action);
            UpgradeAction(action, upgradeIndex);
        }

        private void UpgradeAction(VisualElement parent, int upgradeIndex)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            if (sim.IsLegacyUpgradeMaxed(upgradeIndex))
            {
                Line(parent, loc["legacy.maxed"], LightGreen);
                return;
            }

            var status = sim.CanBuyLegacyUpgrade(upgradeIndex);
            if (status == PlacementResult.NotUnlocked)
            {
                Line(parent, loc["legacy.lockedUpgrade"], UiPalette.TextDim);
                return;
            }

            int levels = sim.AffordableLegacyLevels(upgradeIndex, _batch.Size);
            string label = PurchaseBatch.BuyLabel(
                loc, "legacy.buy", levels, sim.LegacyCost(upgradeIndex), sim.LegacyBatchCost(upgradeIndex, levels));
            SmallButton(parent, label, () => BuyBatch(upgradeIndex), status == PlacementResult.Ok);
        }

        /// <summary>
        /// Koupí až <see cref="PurchaseBatch.Size"/> úrovní jedním kliknutím —
        /// každou za její (rostoucí) cenu. Dávka šetří klikání, ne body.
        /// </summary>
        private void BuyBatch(int upgradeIndex)
        {
            if (_simulation.TryBuyLegacyUpgrades(upgradeIndex, _batch.Size) > 0)
            {
                Rebuild();
            }
        }
    }
}
