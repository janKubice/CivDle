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
    /// simulace. Na soubory sahá <see cref="ModInspector"/>. Vlastní mod jde
    /// publikovat do Workshopu, když běží Steam (<see cref="UiContext.Workshop"/>).</para>
    /// </summary>
    public sealed class ModManagerScreen : DialogScreen
    {
        private IReadOnlyList<ModInspection> _mods = Array.Empty<ModInspection>();

        /// <summary>Změnil hráč něco, co se projeví až po restartu?</summary>
        private bool _dirty;

        /// <summary>
        /// Běžící publikace, nebo <c>null</c>. Drží ji obrazovka, protože jen ta
        /// ví, co hráč publikuje; nahrávání samo běží mezi snímky.
        /// </summary>
        private IWorkshopUpload? _upload;

        /// <summary>Který mod se právě nahrává (hláška u správného řádku).</summary>
        private string _uploadingMod = string.Empty;

        /// <summary>Řádek s procenty nahrávání — mění se jen text, panel se nestaví znovu.</summary>
        private Label? _uploadLine;

        private UploadStage _shownStage;
        private int _shownPercent = -1;

        public ModManagerScreen(UiContext ui)
            : base(ui, 780f)
        {
            Refresh();
        }

        /// <summary>Dočte postup nahrávání; při změně fáze přestaví panel (hláška, tlačítko).</summary>
        public override void Update(float deltaTime)
        {
            base.Update(deltaTime);
            if (_upload == null)
            {
                return;
            }

            _upload.Update();
            if (_upload.Stage != _shownStage)
            {
                _shownStage = _upload.Stage;
                Rebuild();
                return;
            }

            int percent = (int)Math.Round(_upload.Progress * 100);
            if (_upload.Stage == UploadStage.Uploading && percent != _shownPercent && _uploadLine != null)
            {
                _shownPercent = percent;
                _uploadLine.text = Ui.Loc.Format("workshop.uploading", percent);
            }
        }

        public override void Dispose()
        {
            // Zavření obrazovky nahrávání nezruší (Steam pokračuje sám),
            // jen se přestane sledovat.
            _upload?.Dispose();
            _upload = null;
            base.Dispose();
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

            WorkshopControls(card, mod);
        }

        /// <summary>
        /// Tlačítko „Publikovat" a stav nahrávání (MonoGame <c>AddWorkshopControls</c>).
        /// Jen u modů z disku a jen se Steamem: mod z Workshopu patří někomu
        /// jinému a bez Steamu není kam.
        /// </summary>
        private void WorkshopControls(VisualElement card, ModInspection mod)
        {
            if (Ui.Workshop == null || mod.FromWorkshop || mod.Status == ModStatus.Broken)
            {
                return;
            }

            var loc = Ui.Loc;
            if (_upload != null && string.Equals(_uploadingMod, mod.Id, StringComparison.Ordinal))
            {
                _shownStage = _upload.Stage;
                _shownPercent = (int)Math.Round(_upload.Progress * 100);
                _uploadLine = Line(card, _upload.Stage switch
                {
                    UploadStage.Done => loc["workshop.done"],
                    UploadStage.Failed => loc[_upload.Error],
                    _ => loc.Format("workshop.uploading", _shownPercent),
                }, _upload.Stage switch
                {
                    UploadStage.Done => UiPalette.Good,
                    UploadStage.Failed => UiPalette.Bad,
                    _ => UiPalette.Accent,
                });

                // Dokud autor neodsouhlasí pravidla Workshopu v prohlížeči, mod
                // nikdo neuvidí — bez téhle věty by ho marně hledal.
                if (_upload.NeedsLegalAgreement)
                {
                    Line(card, loc["workshop.legalAgreement"], UiPalette.Warn);
                }

                if (_upload.IsRunning)
                {
                    return; // během nahrávání se tlačítko neukazuje
                }
            }

            SmallButton(card, loc["workshop.publish"], () => Publish(mod.Id)).style.alignSelf = Align.FlexStart;
        }

        /// <summary>
        /// Rozjede publikaci modu (tlačítko „Publikovat"). <c>false</c>, když
        /// publikovat nejde: bez Steamu, mod z Workshopu, vadný, nebo už se
        /// nahrává.
        /// </summary>
        public bool Publish(string modId)
        {
            ModInspection? mod = null;
            foreach (var candidate in _mods)
            {
                if (string.Equals(candidate.Id, modId, StringComparison.Ordinal))
                {
                    mod = candidate;
                }
            }

            if (Ui.Workshop == null || mod == null || mod.FromWorkshop || mod.Status == ModStatus.Broken
                || _upload is { IsRunning: true })
            {
                return false;
            }

            _upload?.Dispose();
            _upload = Ui.Workshop!();
            _uploadingMod = mod.Id;
            _upload.Begin(
                mod.Directory,
                mod.Name,
                Ui.Loc.Format("mods.overrides", string.Join(", ", mod.DataFiles)),
                System.IO.Path.Combine(mod.Directory, "preview.png"));
            _shownStage = _upload.Stage;
            Rebuild();
            return true;
        }
    }
}
