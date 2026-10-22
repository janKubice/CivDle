#nullable enable
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Konec ukázky (převod MonoGame <c>DemoFinaleScreen</c>): co hráč
    /// postavil, jak to rostlo a co ho čeká dál. Přichází po druhém Vzestupu
    /// — je to odměna, na kterou si došel, a nejlepší chvíle říct „a takhle
    /// to pokračuje". Vzestup se opravdu provede; obrazovka hru nezavírá.
    /// Nejdřív jeho město, teprve potom nabídka — obráceně by to byl leták.
    /// </summary>
    public sealed class DemoFinaleScreen : DialogScreen
    {
        private readonly RunSummary _summary;
        private readonly DemoScope _scope;

        public DemoFinaleScreen(UiContext ui, GameContent content, RunSummary summary)
            : base(ui, 560f)
        {
            _summary = summary;
            _scope = DemoScope.Measure(content);
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["demo.finale.title"], loc["demo.finale.subtitle"]);
            Header(Body, loc["demo.finale.yourCity"]).style.color = UiKit.Color(UiPalette.TextBright);
            Line(Body, loc.Format("run.peak", Numbers.Format(_summary.PeakPopulation)), LightGray, center: true);
            Line(Body, loc.Format("run.buildings", _summary.Buildings), LightGray, center: true);
            if (_summary.Techs > 0)
            {
                Line(Body, loc.Format("run.techs", _summary.Techs), LightGray, center: true);
            }

            Line(Body, loc.Format("run.duration", DurationFormat.Human(_summary.DurationSeconds)), LightGray, center: true);
            Header(Body, loc["demo.finale.whatsNext"]).style.color = UiKit.Color(UiPalette.TextBright);
            Line(Body, loc.Format("demo.finale.techs", _scope.Techs, _scope.TotalTechs), LightGray, center: true);
            Line(Body, loc.Format("demo.finale.buildings", _scope.Buildings, _scope.TotalBuildings), LightGray, center: true);
            Line(Body, loc["demo.finale.layers"], LightGray, center: true);
            Line(Body, loc["demo.ascendEnd"], UiPalette.TextDim, center: true);

            // Časosběr se při Vzestupu právě uložil do sbírky — nejsilnější
            // vzpomínka, jakou si hráč z ukázky může odnést.
            AddButton(loc["demo.finale.timelapse"], () => Ui.Screens.Push(new TimelapseListScreen(Ui)));
            AddButton(loc["demo.finale.keepPlaying"], Close);
        }
    }
}
