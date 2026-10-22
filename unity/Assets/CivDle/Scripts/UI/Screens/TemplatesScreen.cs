#nullable enable
using System;
using CivDle.Core.Config;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Šablony zástavby (převod MonoGame <c>TemplatesScreen</c>): seznam
    /// uložených kusů města, pokládání, přejmenování, sdílení a mazání.
    /// U šablony je potřeba vidět jméno a rozměr — to se do řady ikon
    /// nevejde, proto vlastní obrazovka a v liště jedna ikona.
    ///
    /// <para>Čte a mění profil hráče, jinak jen volá zpět do nástrojů mapy
    /// (co vzít do ruky, co sejmout). Vlastní logiku nedrží.</para>
    /// </summary>
    public sealed class TemplatesScreen : DialogScreen
    {
        private const float PanelWidth = 640f;

        private readonly Action _startCapture;
        private readonly Action<BuildTemplate> _pickTemplate;

        /// <summary>Poslední hláška ke sdílení (zkopírováno / vloženo / nepovedlo se).</summary>
        private string _shareNote = string.Empty;
        private Rgba _shareColor = UiPalette.Text;

        /// <param name="startCapture">Zapne na mapě snímání nové šablony.</param>
        /// <param name="pickTemplate">Vezme šablonu do ruky, aby ji šlo položit.</param>
        public TemplatesScreen(UiContext ui, Action startCapture, Action<BuildTemplate> pickTemplate)
            : base(ui, PanelWidth)
        {
            _startCapture = startCapture;
            _pickTemplate = pickTemplate;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["templates.title"]);
            Line(Body, loc["templates.desc"], LightGray);
            var actions = Row(Body);
            SmallButton(actions, loc["templates.capture"], () =>
            {
                Close();
                _startCapture();
            }).style.marginRight = 8f;

            // Vložení kódu od kamaráda — jediná cesta, jak se do hry dostane
            // cizí rozvržení; musí být vidět dřív než seznam vlastních šablon.
            SmallButton(actions, loc["templates.paste"], PasteFromClipboard);
            if (_shareNote.Length > 0)
            {
                Line(Body, _shareNote, _shareColor);
            }

            var templates = Ui.Profile.Current.Templates;
            if (templates.Count == 0)
            {
                Line(Body, loc["templates.empty"], UiPalette.Text);
                AddButton(loc["panel.close"], Close);
                return;
            }

            // Seznam ve scrolleru: po dvaceti šablonách by okno přerostlo obrazovku.
            var list = RememberScroll(320f);
            for (int i = 0; i < templates.Count; i++)
            {
                TemplateCard(list, templates[i], i);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Nahoře ovládání, dole co v šabloně je a co stojí. Rozměr sám
        /// nestačil — po týdnu nikdo neví, jestli je „Blok 2" obytná ulice,
        /// nebo řada pil, a jestli na ni má.
        /// </summary>
        private void TemplateCard(VisualElement list, SavedTemplate saved, int index)
        {
            var loc = Ui.Loc;
            var template = saved.ToTemplate();
            var card = Card(list);
            var row = Row(card);

            // Jméno jde přepsat rovnou v řádku — modální okno kvůli jednomu
            // slovu je zbytečné. Pole se při psaní nepřestavuje (kurzor).
            var name = new TextField { value = saved.Name };
            name.style.width = 200f;
            name.RegisterValueChangedCallback(evt =>
            {
                saved.Name = evt.newValue ?? string.Empty;
                Ui.Profile.Save();
            });
            row.Add(name);
            Line(row, loc.Format("templates.size", template.Width, template.Height, template.Buildings.Count), UiPalette.Text).style.marginLeft = 8f;

            var buttons = Row(card);
            SmallButton(buttons, loc["templates.place"], () =>
            {
                Close();
                _pickTemplate(template);
            }).style.marginRight = 6f;

            // Kopírovat je vedle Položit schválně: sdílení má být stejně po
            // ruce jako použití, jinak se na něj přijde jen omylem.
            SmallButton(buttons, loc["templates.copy"], () => Copy(template)).style.marginRight = 6f;
            SmallButton(buttons, loc["templates.delete"], () => Delete(index));

            string contents = TemplateSummary.Contents(Ui.Content, loc, template);
            if (contents.Length > 0)
            {
                Line(card, contents, UiPalette.Text);
            }

            string cost = TemplateSummary.Cost(Ui.Content, loc, template);
            if (cost.Length > 0)
            {
                Line(card, loc.Format("tip.build.cost", cost), UiPalette.TextDim);
            }
        }

        /// <summary>Smaže šablonu z profilu (tlačítko, testy).</summary>
        internal void Delete(int index)
        {
            Ui.Profile.Current.Templates.RemoveAt(index);
            Ui.Profile.Save();
            Rebuild();
        }

        private void Copy(BuildTemplate template)
        {
            bool copied;
            try
            {
                GUIUtility.systemCopyBuffer = TemplateCode.Write(template);
                copied = true;
            }
            catch (Exception)
            {
                copied = false; // schránka obsazená jiným programem — hláška, ne pád
            }

            Note(copied ? "templates.copied" : "templates.clipboardFailed", copied);
        }

        /// <summary>
        /// Vezme kód ze schránky a udělá z něj šablonu. Nesmyslný obsah končí
        /// hláškou, ne pádem — hráč tam vloží, co má zrovna zkopírované.
        /// </summary>
        private void PasteFromClipboard()
        {
            string? code;
            try
            {
                code = GUIUtility.systemCopyBuffer;
            }
            catch (Exception)
            {
                code = null;
            }

            if (!TemplateCode.TryRead(code, out var template) || template.IsEmpty)
            {
                Note("templates.pasteFailed", good: false);
                return;
            }

            var saved = template.ToSaved();
            if (string.IsNullOrWhiteSpace(saved.Name))
            {
                saved.Name = Ui.Loc["templates.pastedName"];
            }

            Ui.Profile.Current.Templates.Add(saved);
            Ui.Profile.Save();
            Note("templates.pasted", good: true);
        }

        private void Note(string key, bool good)
        {
            _shareNote = Ui.Loc[key];
            _shareColor = good ? UiPalette.Good : UiPalette.Warn;
            Rebuild();
        }
    }
}
