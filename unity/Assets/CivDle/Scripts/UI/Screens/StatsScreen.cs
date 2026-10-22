#nullable enable
using System.Collections.Generic;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Screens;
using CivDle.UI.Controls;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Moje čísla (převod MonoGame <c>StatsScreen</c>): grafy toho, jak
    /// město rostlo — obyvatelé, zástavba, bydlení, spokojenost, zamoření,
    /// sídla. Křivka ukáže, kdy se růst zastavil a jestli to bylo tehdy, co
    /// hráč postavil hutě; z HUD se tím stane zpětná vazba, ne jen ciferník.
    ///
    /// <para>Čte hotové snímky časosběru (stejný záznam, ze kterého se
    /// přehrává růst) a nic nepočítá navíc. Řady se vytáhnou jednou při
    /// otevření (<see cref="StatsCharts.Collect"/>).</para>
    /// </summary>
    public sealed class StatsScreen : DialogScreen
    {
        private const float CardWidth = 520f;
        /// <summary>Výška karty: tři řady grafů se vejdou i do okna o 900 px.</summary>
        private const float CardHeight = 150f;

        private static readonly Rgba CardBorder = new Rgba(62, 72, 88);

        private readonly CityHistory _history;
        private readonly List<StatsSeries> _series;

        public StatsScreen(UiContext ui, CityHistory history)
            : base(ui, CardWidth * 2f + 70f)
        {
            _history = history;
            _series = StatsCharts.Collect(history);
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;

            // Popisek říká, co ta čísla vlastně jsou — bez něj by graf beze
            // jména vypadal jako ozdoba.
            SetTitle(loc["stats.title"], _history.Count == 0
                ? loc["stats.empty"]
                : loc.Format("stats.covers", DurationFormat.Human(_history.FrameAt(_history.Count - 1).Seconds)));

            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            grid.style.justifyContent = Justify.SpaceBetween;
            foreach (var series in _series)
            {
                grid.Add(ChartCard(series));
            }

            var scroll = RememberScroll(3f * (CardHeight + 10f));
            scroll.Add(grid);
            Body.Add(scroll);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Karta grafu: titulek v barvě řady vlevo, poslední hodnota bíle vpravo
        /// (číslo, které hráč hledá nejdřív), maximum osy u horního okraje
        /// a trend od poloviny záznamu v pravém dolním rohu.
        /// </summary>
        private VisualElement ChartCard(StatsSeries series)
        {
            var loc = Ui.Loc;
            var card = new VisualElement();
            card.AddToClassList("civ-card");
            card.style.width = CardWidth;
            card.style.height = CardHeight;
            card.style.paddingTop = 8f;
            card.style.paddingBottom = 8f;
            card.style.paddingLeft = 14f;
            card.style.paddingRight = 14f;
            card.style.backgroundColor = UiKit.Color(UiPalette.Panel);
            var border = UiKit.Color(CardBorder);
            card.style.borderTopColor = border;
            card.style.borderBottomColor = border;
            card.style.borderLeftColor = border;
            card.style.borderRightColor = border;

            var header = Row(card);
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.marginTop = 0f;
            Line(header, loc[series.TitleKey], series.Color);
            if (series.Values.Count > 0)
            {
                Line(header, StatsCharts.Format(series.TitleKey, series.Values[series.Values.Count - 1]), White);
            }

            var chart = new LineChartElement(series.Values, series.Color);
            chart.style.flexGrow = 1f;
            chart.style.marginTop = 4f;
            card.Add(chart);

            // Maximum osy u horního okraje — bez měřítka je křivka jen ozdoba.
            var (_, max) = StatsCharts.RangeOf(series.Values);
            var axis = UiKit.Label(StatsCharts.Format(series.TitleKey, max), "civ-line");
            axis.style.position = Position.Absolute;
            axis.style.left = 4f;
            axis.style.top = 2f;
            axis.style.color = UiKit.Color(UiPalette.TextDim);
            chart.Add(axis);

            if (StatsCharts.TryTrend(series.Values, out string trend, out var trendColor))
            {
                var label = UiKit.Label(trend, "civ-line");
                label.style.position = Position.Absolute;
                label.style.right = 4f;
                label.style.bottom = 2f;
                label.style.color = UiKit.Color(trendColor);
                chart.Add(label);
            }

            return card;
        }
    }
}
