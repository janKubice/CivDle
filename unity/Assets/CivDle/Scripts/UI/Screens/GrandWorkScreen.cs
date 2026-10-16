#nullable enable
using CivDle.Core;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Velké dílo (převod MonoGame <c>GrandWorkScreen</c>) — kam hráč sype
    /// přebytky: rozestavěný stupeň, kolik čeho chybí a u každé suroviny
    /// „vsypat vše". Vkládá se ručně a po surovinách schválně: je to
    /// rozhodnutí („tohle mi přebývá"), ne daň z produkce, které by si hráč
    /// nevšiml.
    ///
    /// <para>Jen volá příkazy simulace, žádnou logiku nedrží.</para>
    /// </summary>
    public sealed class GrandWorkScreen : DialogScreen
    {
        private const float PanelWidth = 620f;
        private readonly Simulation _simulation;

        public GrandWorkScreen(UiContext ui, Simulation simulation)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            SetTitle(loc["grandwork.title"]);
            if (!sim.GrandWorkAvailable)
            {
                Line(Body, loc["grandwork.locked"], UiPalette.TextBright);
                AddButton(loc["panel.close"], Close);
                return;
            }

            Line(Body, loc.Format("grandwork.stage", sim.GrandWorkStage + 1), White, center: true);
            Line(Body, loc["grandwork.desc"], LightGray);
            Body.Add(ProgressBar(sim.GrandWorkProgress01(), PanelWidth - 40f, tall: false));

            // Řádek na surovinu: kolik chybí a čím to zasypat.
            foreach (var need in sim.GrandWorkCost())
            {
                int resource = need.ResourceIndex;
                double remaining = sim.GrandWorkRemaining(resource);
                var row = Row(Body);
                Line(row, $"{loc[Ui.Content.Resources[resource].NameKey]}  "
                    + $"{Numbers.Format(need.Amount - remaining)} / {Numbers.Format(need.Amount)}",
                    remaining <= 0 ? UiPalette.Good : White);
                if (remaining > 0)
                {
                    // Zhasnuté tlačítko říká „nemáš co vsypat" beze slov.
                    SmallButton(row, loc["grandwork.invest"], () =>
                    {
                        sim.InvestInGrandWork(resource);
                        Rebuild();
                    }, sim.GetResource(resource) > 0).style.marginLeft = 10f;
                }
            }

            AddButton(loc["panel.close"], Close);
        }
    }
}
