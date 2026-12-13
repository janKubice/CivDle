#nullable enable
using CivDle.Core;
using CivDle.Core.Platform;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Screens;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Vzestup (prestiž) jako panel nad hrou — převod MonoGame
    /// <c>AscensionScreen</c>: body, podmínka, rozvaha před nevratným krokem,
    /// tlačítko na dvě kliknutí a strom trvalých vylepšení za body.
    /// Simulace mezitím stojí (panel nad hrou ji zastaví jako v MonoGame).
    ///
    /// <para>Po Vzestupu se panel přestaví hned (hráč dostal body a chce je
    /// utratit) a nad něj přijde bilance běhu. Odkaz se otevírá z ukazatele
    /// pod tlačítkem, časosběr z rozvahy před Vzestupem.</para>
    /// </summary>
    public sealed class AscensionScreen : DialogScreen
    {
        private const float PanelWidth = 760f;

        /// <summary>Kolikátý Vzestup ukončí ukázku (MonoGame <c>DemoFinaleLevel</c>).</summary>
        private const int DemoFinaleLevel = 2;
        private readonly Simulation _simulation;
        private readonly System.Action? _saveTimelapse;
        private readonly Logic.Scene.Camera2D? _camera;
        private readonly PurchaseBatch _batch = new PurchaseBatch();

        /// <summary>Čeká tlačítko Vzestupu na potvrzení? (Nevratný krok na dvě kliknutí.)</summary>
        private bool _confirming;

        /// <param name="saveTimelapse">
        /// Uloží časosběr běhu do sbírky — Vzestup ho za okamžik smaže a „měl sis
        /// ho uložit" je věta, kterou hráč nemá nikdy slyšet. Dodává herní scéna.
        /// </param>
        /// <param name="camera">Kamera hry pro animaci Vzestupu; bez ní (focení obchodu) proběhne Vzestup hned.</param>
        public AscensionScreen(UiContext ui, Simulation simulation, System.Action? saveTimelapse = null, Logic.Scene.Camera2D? camera = null)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            _saveTimelapse = saveTimelapse;
            _camera = camera;
            Rebuild();
        }

        /// <summary>Po Vzestupu (testy, smoke).</summary>
        public event System.Action? Ascended;

        protected override void Build()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            SetTitle(loc["prestige.title"]);

            // Nevyužité body svítí — je to jediná věc, kterou má hráč po Vzestupu udělat.
            bool hasPoints = sim.PrestigePoints > 0;
            Line(Body, loc.Format("prestige.points", sim.PrestigePoints), hasPoints ? UiPalette.TextBright : new Rgba(211, 211, 211), center: true);
            if (hasPoints)
            {
                Line(Body, loc["prestige.spendNow"], UiPalette.Good, center: true);
            }

            Body.Add(AscendAction());
            Body.Add(BatchPicker(_batch));
            Line(Body, AscensionText.Inheritance(loc, sim), center: true);
            Body.Add(LegacyTeaser());

            var list = RememberScroll(440f);
            var upgrades = Ui.Content.PrestigeUpgrades;
            for (int i = 0; i < upgrades.Count; i++)
            {
                list.Add(UpgradeRow(i));
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private VisualElement AscendAction()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var box = new VisualElement();
            if (!sim.CanAscend())
            {
                _confirming = false;

                // Práh roste s každým Vzestupem — ukazuje se ten aktuální, ne základní z dat.
                long current = sim.AscensionProgress();
                long target = sim.AscensionRequirement();
                Line(box, loc.Format("prestige.requirement", current, target), UiPalette.TextDim, center: true);
                box.Add(ProgressBar(target > 0 ? current / (double)target : 1.0, 412f));
                return box;
            }

            box.Add(PreviewPanel(sim.PreviewAscension()));

            // Poslední pohled na to, co Vzestup smaže — tady hráč o zmizení
            // světa opravdu ví.
            if (sim.History.Count > 1)
            {
                var look = UiKit.SmallButton(loc["timelapse.beforeAscend"], () => Ui.Screens.Push(
                    new TimelapseScreen(Ui, sim.Content, sim.History, sim.Terrain, sim.Seed, _saveTimelapse)));
                look.style.alignSelf = Align.Center;
                box.Add(look);
            }
            var button = new Button(OnAscendClicked)
            {
                text = _confirming
                    ? loc["prestige.confirm"]
                    : loc.Format("prestige.ascend", sim.PendingAscensionPoints()),
            };
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-big-button");
            button.AddToClassList(_confirming ? "civ-confirm" : "civ-go");
            box.Add(button);
            return box;
        }

        /// <summary>Stisk tlačítka Vzestupu bez myši (testy): napoprvé potvrzení, podruhé Vzestup.</summary>
        internal void PressAscend() => OnAscendClicked();

        private void OnAscendClicked()
        {
            // Dvě kliknutí, ne jedno: Vzestup je jediná nevratná akce ve hře.
            if (!_confirming)
            {
                _confirming = true;
                Rebuild();
                return;
            }

            _confirming = false;
            _saveTimelapse?.Invoke();
            if (_camera == null)
            {
                // Bez kamery (focení obchodu, testy dialogu) Vzestup hned, jako dřív.
                if (PerformAscend())
                {
                    ShowRunSummary();
                }

                return;
            }

            // Animace: dialog se schová, město vystoupá do světla a pod zábleskem
            // proběhne Vzestup. Po doznění se dialog vrátí (body se dají utratit)
            // a nad ním bilance běhu.
            Root.style.visibility = Visibility.Hidden;
            Ui.Screens.Push(new AscensionCinematic(Ui, _simulation, _camera, PerformAscend, () =>
            {
                Root.style.visibility = Visibility.Visible;
                Rebuild();
                ShowRunSummary();
            }));
        }

        /// <summary>Vzestup v simulaci a platformě; <c>false</c> = nepovedl se (dialog se obnoví).</summary>
        private bool PerformAscend()
        {
            long runMilliseconds = PlatformCatalog.GameMilliseconds(_simulation); // Vzestup tiky nuluje
            if (_simulation.TryAscend() != PlacementResult.Ok)
            {
                Root.style.visibility = Visibility.Visible;
                Rebuild();
                return false;
            }

            PlatformCatalog.SubmitFirstAscension(Ui.Platform, _simulation, runMilliseconds);

            // Panel hned znovu: hráč právě dostal body a chce je utratit.
            Rebuild();
            Ascended?.Invoke();
            return true;
        }

        /// <summary>
        /// Bilance běhu jako tečka za kapitolou — bez ní je Vzestup jen „smazat město".
        /// V ukázce je druhý Vzestup její tečka: místo bilance závěr dema.
        /// </summary>
        private void ShowRunSummary() =>
            Ui.Screens.Push(Ui.IsDemo && _simulation.AscensionLevel >= DemoFinaleLevel
                ? new DemoFinaleScreen(Ui, Ui.Content, _simulation.LastRun)
                : new RunSummaryScreen(Ui, Ui.Content, _simulation.LastRun));

        /// <summary>Rozvaha před nevratným krokem: co zůstane a co zmizí (informovaný souhlas).</summary>
        private VisualElement PreviewPanel(AscensionPreview preview)
        {
            var loc = Ui.Loc;
            var card = new VisualElement();
            card.AddToClassList("civ-card");
            Line(card, loc.Format("prestige.preview.gain", preview.PointsGained, preview.PointsAfter), UiPalette.Accent);
            Line(card, loc.Format("prestige.preview.keeps", preview.UpgradesOwned, preview.LevelAfter), UiPalette.Good);

            // Co nové měřítko odemkne — cesta k megastrukturám a Hvězdné bráně.
            string unlocks = AscensionText.TierUnlocks(Ui.Content, loc, _simulation, preview.LevelAfter);
            if (unlocks.Length > 0)
            {
                Line(card, unlocks, UiPalette.TextBright);
            }

            // „Přijdeš o" jen tehdy, když je o co přijít.
            if (preview.LosesAnything)
            {
                Line(card, loc.Format("prestige.preview.loses",
                    preview.Buildings, preview.Population, preview.RoadTiles, preview.Techs), UiPalette.Warn);
            }

            Line(card, loc.Format("prestige.preview.next", preview.NextRequirement), UiPalette.TextDim);
            return card;
        }

        /// <summary>
        /// Ukazatel na vrstvu nad Vzestupem — Odkaz je vidět od začátku a vždycky
        /// říká jednu další věc: kolik Vzestupů chybí, nebo že už jde zanechat.
        /// </summary>
        private VisualElement LegacyTeaser()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var box = new VisualElement();
            box.AddToClassList("civ-card");
            Line(box, loc["hud.legacy"], UiPalette.Accent, center: true);
            Line(box, loc["legacy.teaser"], new Rgba(211, 211, 211));
            if (!sim.LegacyAvailable)
            {
                Line(box, loc["legacy.teaser.locked"], UiPalette.TextDim);
                return box;
            }

            bool ready = sim.CanLeaveLegacy();
            Line(box, ready
                    ? loc.Format("legacy.teaser.ready", sim.PendingLegacyPoints())
                    : loc.Format("legacy.teaser.progress", sim.LegacyProgress(), sim.LegacyRequirement()),
                ready ? UiPalette.Good : UiPalette.Text);
            var open = UiKit.SmallButton(loc["legacy.teaser.open"], () => Ui.Screens.Push(new LegacyScreen(Ui, sim)), null, Ui.Tooltips);
            open.style.alignSelf = Align.Center;
            box.Add(open);
            return box;
        }

        private VisualElement UpgradeRow(int upgradeIndex)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var upgrade = Ui.Content.PrestigeUpgrades[upgradeIndex];

            // Podklad nese stav uzlu — hráč nemusí číst tlačítko, aby poznal, co si může koupit.
            bool maxed = sim.IsUpgradeMaxed(upgradeIndex);
            var state = sim.CanBuyUpgrade(upgradeIndex);
            var row = new VisualElement();
            row.AddToClassList("civ-card");
            if (maxed)
            {
                row.AddToClassList("civ-card-done");
            }
            else if (state == PlacementResult.Ok)
            {
                row.AddToClassList("civ-card-accent");
            }
            else if (state == PlacementResult.NotUnlocked)
            {
                row.AddToClassList("civ-card-locked");
            }

            var header = new VisualElement();
            header.AddToClassList("civ-card-header");
            Line(header, loc[upgrade.NameKey], maxed ? UiPalette.Good : UiPalette.Accent);
            if (upgrade.IsRepeatable)
            {
                Line(header, loc.Format("prestige.level", sim.UpgradeLevel(upgradeIndex), upgrade.MaxLevel), UiPalette.Text);
            }

            row.Add(header);
            Line(row, loc[upgrade.DescriptionKey], state == PlacementResult.NotUnlocked ? UiPalette.TextDim : new Rgba(211, 211, 211));

            // Akce v pevně vysokém pouzdře, ať seznam po koupi neposkakuje.
            var action = new VisualElement();
            action.AddToClassList("civ-action-row");
            action.Add(UpgradeAction(upgradeIndex));
            row.Add(action);
            return row;
        }

        private VisualElement UpgradeAction(int upgradeIndex)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var upgrade = Ui.Content.PrestigeUpgrades[upgradeIndex];

            // „Vlastněno" jen u jednorázových — opakovatelný se kupuje dál.
            if (sim.IsUpgradeMaxed(upgradeIndex))
            {
                var done = UiKit.Label(loc[upgrade.IsRepeatable ? "prestige.maxed" : "prestige.owned"]);
                done.style.color = UiKit.Color(new Rgba(144, 238, 144));
                return done;
            }

            var status = sim.CanBuyUpgrade(upgradeIndex);
            if (status == PlacementResult.NotUnlocked)
            {
                var locked = UiKit.Label(AscensionText.MissingPrerequisites(Ui.Content, loc, sim, upgradeIndex));
                locked.style.color = UiKit.Color(UiPalette.TextDim);
                return locked;
            }

            // Cena další úrovně (u opakovatelných roste); při dávce kolik úrovní opravdu vyjde.
            int levels = sim.AffordableUpgradeLevels(upgradeIndex, _batch.Size);
            string label = PurchaseBatch.BuyLabel(
                loc, "prestige.buy", levels, sim.UpgradeCost(upgradeIndex), sim.UpgradeBatchCost(upgradeIndex, levels));
            var button = UiKit.SmallButton(label, () => BuyBatch(upgradeIndex));
            button.SetEnabled(status == PlacementResult.Ok);
            button.style.backgroundColor = UiKit.Color(UiPalette.PanelAccent);
            return button;
        }

        /// <summary>Koupí až <see cref="PurchaseBatch.Size"/> úrovní — každou za její (rostoucí) cenu.</summary>
        private void BuyBatch(int upgradeIndex)
        {
            int bought = 0;
            while (bought < _batch.Size && _simulation.TryBuyUpgrade(upgradeIndex) == PlacementResult.Ok)
            {
                bought++;
            }

            if (bought > 0)
            {
                Rebuild();
            }
        }
    }

    /// <summary>
    /// Bilance doběhnutého běhu hned po Vzestupu (MonoGame <c>RunSummaryScreen</c>):
    /// jak dlouho trval, kam město došlo a jestli dál než minule. Řádky
    /// skládá <see cref="RunSummaryText"/>; Enter, mezerník i Escape ji zavřou.
    /// </summary>
    public sealed class RunSummaryScreen : DialogScreen
    {
        private readonly Core.Content.GameContent _content;
        private readonly RunSummary _summary;

        public RunSummaryScreen(UiContext ui, Core.Content.GameContent content, RunSummary summary)
            : base(ui, 560f)
        {
            _content = content;
            _summary = summary;
            Rebuild();
        }

        public override void Update(float deltaTime)
        {
            if (Ui.Keyboard.WasPressed(Logic.Input.GameKey.Enter) || Ui.Keyboard.WasPressed(Logic.Input.GameKey.Space))
            {
                Close();
            }
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(RunSummaryText.Title(loc, _summary));
            foreach (var line in RunSummaryText.Lines(_content, loc, _summary))
            {
                Line(Body, line, center: true);
            }

            AddButton(loc["run.continue"], Close);
        }
    }
}
