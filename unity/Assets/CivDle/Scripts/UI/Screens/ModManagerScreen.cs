#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content.Mods;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Správce modů (převod MonoGame <c>ModManagerScreen</c>): co je
    /// nainstalované, co zapnuté a co rozbité — i s důvodem, proč se vadný mod
    /// nenačte. Bez toho se hráč o špatném modu dozví jedině tak, že mu hra
    /// nenaběhne.
    ///
    /// <para>Změny se projeví až po restartu a je to napsané nahoře: načítat
    /// obsah za běhu by přestavělo indexy, na které se odkazuje rozehraná
    /// simulace. Na soubory sahá <see cref="ModInspector"/>. Publikace do
    /// Workshopu přijde se Steamem (F6).</para>
    /// </summary>
    public sealed class ModManagerScreen : DialogScreen
    {
        private IReadOnlyList<ModInspection> _mods = Array.Empty<ModInspection>();

        /// <summary>Změnil hráč něco, co se projeví až po restartu?</summary>
        private bool _dirty;

        public ModManagerScreen(UiContext ui)
            : base(ui, 780f)
        {
            Refresh();
        }

        private void Refresh()
        {
            _mods = ModInspector.Inspect(Ui.ModsDirectory, Ui.Platform.SubscribedModDirectories());
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["mods.title"]);
            if (_dirty)
            {
                Line(Body, loc["mods.restartNeeded"], UiPalette.TextBright);
            }

            if (_mods.Count == 0)
            {
                Line(Body, loc.Format("mods.empty", Ui.ModsDirectory), LightGray);
            }
            else
            {
                var list = RememberScroll(340f);
                foreach (var mod in _mods)
                {
                    ModCard(list, mod);
                }

                Body.Add(list);
            }

            // Pořadí načítání je vidět, protože je to nejčastější zdroj
            // nedorozumění: dva mody sáhnou na tutéž budovu a vyhraje pozdější.
            Line(Body, loc["mods.orderHint"], UiPalette.TextDim);
            AddButton(loc["mods.refresh"], Refresh);
            AddButton(loc["mods.newMod"], () => Ui.Screens.Push(new ModEditorScreen(Ui)));
            AddButton(loc["panel.close"], Close);
        }

        private void ModCard(VisualElement list, ModInspection mod)
        {
            var loc = Ui.Loc;
            var card = Card(list);
            var header = Row(card);
            Line(header, $"{mod.Name}  {mod.Version}", mod.Status switch
            {
                ModStatus.Enabled => UiPalette.Good,
                ModStatus.Disabled => UiPalette.Text,
                _ => UiPalette.Warn,
            }).style.marginRight = 8f;
            if (mod.FromWorkshop)
            {
                Line(header, loc["mods.fromWorkshop"], UiPalette.Accent);
            }

            if (mod.Status == ModStatus.Broken || mod.Problem.Length > 0)
            {
                Line(card, mod.Problem, UiPalette.Warn);
            }

            if (mod.DataFiles.Count > 0)
            {
                Line(card, loc.Format("mods.overrides", string.Join(", ", mod.DataFiles)), UiPalette.TextDim);
            }

            // Vadný mod nemá co zapínat — tlačítko by slibovalo něco, co se nenačte.
            if (mod.Status != ModStatus.Broken)
            {
                bool enabled = mod.Status == ModStatus.Enabled;
                SmallButton(card, loc[enabled ? "mods.disable" : "mods.enable"], () =>
                {
                    if (ModInspector.SetEnabled(mod, !enabled))
                    {
                        _dirty = true;
                        Refresh();
                    }
                }).style.alignSelf = Align.FlexStart;
            }
        }
    }
}
