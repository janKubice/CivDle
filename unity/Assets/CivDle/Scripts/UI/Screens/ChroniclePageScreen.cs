#nullable enable
using System.Collections.Generic;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Kronika běhu (převod MonoGame <c>ChroniclePageScreen</c>): pár vět
    /// o tom, jak město vzniklo. Graf odpovídá na „kolik", kronika na „co se
    /// stalo".
    ///
    /// <para>Věty skládá <see cref="ChronicleWriter"/> v simulaci jednou při
    /// otevření, překládá je <see cref="ChronicleText"/> — tentýž překlad
    /// použije stránka-obrázek, až ji přinese zachytávání (F7), aby se
    /// obrázek nerozešel s tím, co hráč četl. Do simulace nesahá.</para>
    /// </summary>
    public sealed class ChroniclePageScreen : DialogScreen
    {
        private readonly IReadOnlyList<ChronicleLine> _lines;

        public ChroniclePageScreen(UiContext ui, Simulation simulation)
            : base(ui, 720f)
        {
            _lines = ChronicleWriter.Write(simulation.History, ui.Content.Chronicle);
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["chronicle.page.title"]);
            if (_lines.Count == 0)
            {
                Line(Body, loc["chronicle.page.empty"], UiPalette.Text);
            }
            else
            {
                var list = RememberScroll(320f);
                for (int i = 0; i < _lines.Count; i++)
                {
                    Line(list, ChronicleText.Of(_lines[i], loc, Ui.Content), UiPalette.Text);
                }

                Body.Add(list);
            }

            AddButton(loc["panel.close"], Close);
        }
    }
}
