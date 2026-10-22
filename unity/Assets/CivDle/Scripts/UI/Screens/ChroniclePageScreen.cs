#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.UI.Capture;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Kronika běhu (převod MonoGame <c>ChroniclePageScreen</c>): pár vět
    /// o tom, jak město vzniklo. Graf odpovídá na „kolik", kronika na „co se
    /// stalo".
    ///
    /// <para>Věty skládá <see cref="ChronicleWriter"/> v simulaci jednou při
    /// otevření, překládá je <see cref="ChronicleText"/> — tentýž překlad
    /// použije stránka-obrázek (<see cref="ChroniclePageView"/>), aby se
    /// obrázek nerozešel s tím, co hráč četl. Do simulace nesahá.</para>
    /// </summary>
    public sealed class ChroniclePageScreen : DialogScreen
    {
        private readonly Simulation _simulation;
        private readonly IReadOnlyList<ChronicleLine> _lines;
        private string _note = string.Empty;
        private Rgba _noteColor = UiPalette.Text;

        public ChroniclePageScreen(UiContext ui, Simulation simulation)
            : base(ui, 720f)
        {
            _simulation = simulation;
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

            if (_note.Length > 0)
            {
                Line(Body, _note, _noteColor);
            }

            // Stránka jako obrázek: hráč po Vzestupu nemá z hodin stavění nic,
            // co by šlo poslat dál — tohle je ta jediná přenosná věc.
            if (Ui.Images != null)
            {
                AddButton(loc["chronicle.page.save"], SavePage);
            }

            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Vyrobí stránku jako PNG do složky sdílení (výsledek ukáže řádek pod větami).</summary>
        public void SavePage()
        {
            if (Ui.Images is not { } images)
            {
                return;
            }

            var loc = Ui.Loc;
            var page = ChroniclePageView.Build(_simulation.History, _lines, ShareCardText.Headline(_simulation, loc), loc, Ui.Content);
            string path = Path.Combine(Ui.Saves.ShareDirectory, ChroniclePageLayout.FileName(DateTime.Now));
            images.Export(page, ChroniclePageLayout.Width, ChroniclePageLayout.Height, path, (saved, error) =>
            {
                LastSaved = saved;

                // Plný disk ani zamčená složka nemají shodit rozehranou hru.
                _note = saved != null ? loc.Format("chronicle.page.saved", Path.GetFileName(saved)) : loc["chronicle.page.saveFailed"];
                _noteColor = saved != null ? UiPalette.Good : UiPalette.Bad;
                Rebuild();
            });
        }

        /// <summary>Cesta k poslední uložené stránce (testy).</summary>
        public string? LastSaved { get; private set; }
    }
}
