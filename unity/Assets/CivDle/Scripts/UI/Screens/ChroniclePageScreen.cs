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

            // Stránka jako kniha: jméno města, tři čísla a pod tím časová osa —
            // čas vlevo, věta vpravo. Dřív holý odstavec řádků.
            var page = new UnityEngine.UIElements.VisualElement();
            page.AddToClassList("civ-chronicle-page");
            page.Add(UiKit.Label(ShareCardText.Headline(_simulation, loc), "civ-chronicle-city"));

            var facts = new UnityEngine.UIElements.VisualElement();
            facts.AddToClassList("civ-chronicle-facts");
            Fact(facts, CivDle.Core.Numbers.Format(_simulation.Population), loc["chronicle.page.people"]);
            Fact(facts, CivDle.Core.Numbers.Format(Math.Max(_simulation.PeakPopulation, (long)_simulation.Population)), loc["chronicle.page.peak"]);
            Fact(facts, DurationFormat.Human(_simulation.TickCount / (double)Simulation.TicksPerSecond), loc["chronicle.page.played"]);
            page.Add(facts);

            if (_lines.Count == 0)
            {
                Line(page, loc["chronicle.page.empty"], UiPalette.Text);
            }
            else
            {
                var list = RememberScroll(360f);
                list.AddToClassList("civ-chronicle-timeline");
                for (int i = 0; i < _lines.Count; i++)
                {
                    var entry = new UnityEngine.UIElements.VisualElement();
                    entry.AddToClassList("civ-chronicle-entry");
                    entry.EnableInClassList("civ-chronicle-last", i == _lines.Count - 1);
                    entry.Add(UiKit.Label(DurationFormat.Human(_lines[i].Seconds), "civ-chronicle-time"));
                    var dot = new UnityEngine.UIElements.VisualElement();
                    dot.AddToClassList("civ-chronicle-dot");
                    entry.Add(dot);
                    entry.Add(UiKit.Label(ChronicleText.Of(_lines[i], loc, Ui.Content), "civ-chronicle-text"));
                    list.Add(entry);
                }

                page.Add(list);
            }

            Body.Add(page);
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

        private static void Fact(UnityEngine.UIElements.VisualElement parent, string value, string caption)
        {
            var box = new UnityEngine.UIElements.VisualElement();
            box.AddToClassList("civ-chronicle-fact");
            box.Add(UiKit.Label(value, "civ-chronicle-fact-value"));
            box.Add(UiKit.Label(caption, "civ-chronicle-fact-caption"));
            parent.Add(box);
        }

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
