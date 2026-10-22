#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CivDle.Core.Content.Mods;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Tvůrce obsahu (převod MonoGame <c>ModEditorScreen</c>): hráč si přímo
    /// ve hře poskládá budovu, surovinu, událost, výzkum, faunu, úkol nebo
    /// jméno města, nakreslí k tomu obrázek, nechá si to zkontrolovat
    /// a uloží jako mod.
    ///
    /// <para>Formulář je <b>obecný</b>: co se dá vyplnit, říká katalog typů
    /// z <c>data/mod-types.json</c>, ne tenhle soubor — další typ obsahu je
    /// záznam v datech, ne nová obrazovka.</para>
    ///
    /// <para>Klíčová je <b>kontrola</b>: „Zkontrolovat" pustí mod skutečným
    /// <see cref="ModValidator"/>, tedy tímtéž loaderem, kterým se spouští
    /// hra — autor vidí chybu hned, ne až mu příště nenaběhne hra. Model,
    /// zápis i katalog jsou v jádře.</para>
    /// </summary>
    public sealed class ModEditorScreen : DialogScreen
    {
        private const float FieldWidth = 260f;

        private readonly ModDraft _draft;
        private readonly ModTypeCatalog _catalog;

        /// <summary>Typ, který hráč zrovna přidává (index do katalogu).</summary>
        private int _typeIndex;

        /// <summary>Rozepsaný záznam — vzniká prázdný a přidá se tlačítkem.</summary>
        private ModEntry _entry;

        private string _status = string.Empty;
        private bool _statusOk;

        public ModEditorScreen(UiContext ui)
            : base(ui, 880f)
        {
            _catalog = ModTypeCatalog.LoadFrom(Path.Combine(ui.DataDirectory, "mod-types.json"));
            _draft = new ModDraft("muj_mod", "Můj mod") { Types = _catalog };
            _entry = new ModEntry(CurrentType?.Id ?? string.Empty);
            Rebuild();
        }

        /// <summary>Rozepsaný mod (testy).</summary>
        internal ModDraft Draft => _draft;

        private ModTypeDef? CurrentType =>
            _catalog.Types.Count == 0 ? null : _catalog.Types[Math.Max(0, Math.Min(_typeIndex, _catalog.Types.Count - 1))];

        /// <summary>Návrat z kreslítka: obrázek mohl vzniknout, seznam se překreslí.</summary>
        public override void OnActivated()
        {
            base.OnActivated();
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["modedit.title"], loc["modedit.intro"]);
            var body = RememberScroll(460f);
            ModSection(body);
            if (_catalog.IsEnabled)
            {
                TypePicker(body);
                EntryForm(body);
                ContentList(body);
            }
            else
            {
                Line(body, loc["modedit.noTypes"], UiPalette.Warn);
            }

            Body.Add(body);
            if (_status.Length > 0)
            {
                Line(Body, _status, _statusOk ? UiPalette.Good : UiPalette.Warn);
            }

            AddButton(loc["modedit.check"], CheckMod);
            AddButton(loc["modedit.save"], SaveMod);
            AddButton(loc["panel.close"], Close);
        }

        // ----- sekce -----

        private void ModSection(VisualElement parent)
        {
            var loc = Ui.Loc;
            var box = Section(parent, loc["modedit.modSection"]);
            TextRow(box, loc["modedit.id"], _draft.Id, v => _draft.Id = Slug(v));
            TextRow(box, loc["modedit.name"], _draft.Name, v => _draft.Name = v);
            TextRow(box, loc["modedit.version"], _draft.Version, v => _draft.Version = v);
        }

        /// <summary>Volba typu obsahu — jedno tlačítko na typ, „naklikat".</summary>
        private void TypePicker(VisualElement parent)
        {
            var loc = Ui.Loc;
            var box = Section(parent, loc["modedit.typeSection"]);
            var row = ChipRow(box);
            for (int i = 0; i < _catalog.Types.Count; i++)
            {
                var type = _catalog.Types[i];
                int captured = i;
                var button = Chip(row, loc[type.NameKey], false, () =>
                {
                    _typeIndex = captured;
                    _entry = new ModEntry(type.Id); // jiný typ = jiná pole, začíná se načisto
                    Rebuild();
                }, 150f);
                if (i == _typeIndex)
                {
                    button.style.backgroundColor = UiKit.Color(UiPalette.PanelAccent);
                }
            }
        }

        /// <summary>Formulář vykreslený podle katalogu — jedno pole na řádek.</summary>
        private void EntryForm(VisualElement parent)
        {
            var loc = Ui.Loc;
            var type = CurrentType!;
            var box = Section(parent, loc[type.NameKey]);
            foreach (var field in type.Fields)
            {
                FieldRow(box, type, field);
            }

            SmallButton(box, loc["modedit.add"], () =>
            {
                if (!type.PlainList && _entry.IdOf(type).Length == 0)
                {
                    Fail(loc["modedit.needIdAndName"]);
                    return;
                }

                _draft.Entries.Add(_entry);
                _entry = new ModEntry(type.Id);
                _status = string.Empty;
                Rebuild();
            }).style.alignSelf = Align.FlexStart;
        }

        /// <summary>Jeden řádek formuláře; jak se vyplňuje, určuje druh pole z katalogu.</summary>
        private void FieldRow(VisualElement box, ModTypeDef type, ModFieldDef field)
        {
            var loc = Ui.Loc;
            var row = Row(box);
            Cell(row, loc[field.LabelKey], 160f, UiPalette.Text);
            switch (field.Kind)
            {
                case ModFieldKind.Toggle:
                {
                    bool on = _entry.Value(field).Equals("true", StringComparison.OrdinalIgnoreCase);
                    SmallButton(row, on ? loc["modedit.yes"] : loc["modedit.no"], () =>
                    {
                        _entry.With(field.Key, on ? "false" : "true");
                        Rebuild();
                    });
                    break;
                }

                case ModFieldKind.Choice:
                {
                    // Cyklující tlačítko místo rozbalovacího seznamu: nabídky jsou
                    // krátké a klikat se má dát bez míření do vyskakovacího okna.
                    string current = _entry.Value(field);
                    SmallButton(row, current.Length == 0 ? loc["modedit.none"] : current, () =>
                    {
                        var options = field.Options ?? Array.Empty<string>();
                        if (options.Count == 0)
                        {
                            return;
                        }

                        int index = 0;
                        for (int i = 0; i < options.Count; i++)
                        {
                            if (options[i] == current)
                            {
                                index = i;
                                break;
                            }
                        }

                        _entry.With(field.Key, options[(index + 1) % options.Count]);
                        Rebuild();
                    });
                    break;
                }

                case ModFieldKind.Sprite:
                {
                    SmallButton(row, loc["modedit.draw"], () =>
                    {
                        string id = _entry.IdOf(type);
                        if (id.Length == 0)
                        {
                            Fail(loc["modedit.needIdAndName"]);
                            return;
                        }

                        // Kreslí se rovnou do složky modu pod ID: hra obrázek najde sama.
                        _entry.With(field.Key, id);
                        Ui.Screens.Push(new SpriteEditorScreen(Ui, Path.Combine(Ui.ModsDirectory, _draft.Id, "sprites", id + ".png")));
                    });
                    break;
                }

                default:
                {
                    var input = new TextField { value = _entry.Value(field) };
                    input.style.width = FieldWidth;
                    input.RegisterValueChangedCallback(evt => _entry.With(field.Key,
                        field.Kind == ModFieldKind.Id ? Slug(evt.newValue ?? string.Empty) : evt.newValue ?? string.Empty));
                    row.Add(input);
                    break;
                }
            }

            // Nápověda: u odkazů vypíše, z čeho se vybírá — hráč nemusí hádat ID.
            string hint = Hint(field);
            if (hint.Length > 0)
            {
                Line(row, hint, UiPalette.TextDim).style.marginLeft = 8f;
            }
        }

        /// <summary>Nápověda k poli: u odkazů skutečná ID z obsahu, u čísel meze.</summary>
        private string Hint(ModFieldDef field)
        {
            var loc = Ui.Loc;
            if (field.Kind is ModFieldKind.Reference or ModFieldKind.References or ModFieldKind.Amounts)
            {
                var ids = ReferenceIds(field.Reference);
                if (ids.Count == 0)
                {
                    return string.Empty;
                }

                string prefix = field.Kind == ModFieldKind.Amounts ? loc["modedit.amountsHint"] : loc["modedit.refHint"];
                return $"{prefix} {string.Join(", ", ids.Take(6))}{(ids.Count > 6 ? "…" : string.Empty)}";
            }

            if (field.Kind is ModFieldKind.Number or ModFieldKind.Decimal && field.Min > double.MinValue && field.Max < double.MaxValue)
            {
                return $"{field.Min:0.##}–{field.Max:0.##}";
            }

            return string.Empty;
        }

        /// <summary>ID, ze kterých se u daného odkazu vybírá (skutečný obsah hry).</summary>
        private IReadOnlyList<string> ReferenceIds(string reference)
        {
            var content = Ui.HomeContent;
            return reference switch
            {
                "resource" => content.Resources.All.Select(r => r.Id).ToList(),
                "building" => content.Buildings.All.Select(b => b.Id).ToList(),
                "biome" => content.Biomes.All.Select(b => b.Id).ToList(),
                "tech" => content.Techs.All.Select(t => t.Id).ToList(),
                _ => Array.Empty<string>(),
            };
        }

        /// <summary>Co už mod obsahuje; mazat jde po jednom — mod se skládá postupně.</summary>
        private void ContentList(VisualElement parent)
        {
            var loc = Ui.Loc;
            var box = Section(parent, loc.Format("modedit.contentSection", _draft.Entries.Count));
            if (_draft.Entries.Count == 0)
            {
                Line(box, loc["modedit.contentEmpty"], UiPalette.TextDim);
                return;
            }

            foreach (var entry in _draft.Entries.ToList())
            {
                var type = _catalog.Find(entry.TypeId);
                var row = Row(box);
                Cell(row, type == null ? entry.TypeId : $"{loc[type.NameKey]}: {Describe(entry, type)}", 680f, White);
                var captured = entry;
                SmallButton(row, loc["modedit.remove"], () =>
                {
                    _draft.Entries.Remove(captured);
                    Rebuild();
                });
            }
        }

        private static string Describe(ModEntry entry, ModTypeDef type)
        {
            if (type.PlainList)
            {
                return entry.Values.Values.FirstOrDefault() ?? string.Empty;
            }

            string id = entry.IdOf(type);
            foreach (var field in type.Fields)
            {
                if (field.Kind == ModFieldKind.Lang)
                {
                    string name = entry.Value(field);
                    return name.Length > 0 ? $"{name} ({id})" : id;
                }
            }

            return id;
        }

        // ----- akce -----

        /// <summary>
        /// Kontrola do dočasné složky, ne do mods/: hráč si má moct zkusit i mod,
        /// který se nenačte, aniž by tím rozbil příští start hry.
        /// </summary>
        internal void CheckMod()
        {
            var loc = Ui.Loc;
            if (_draft.Id.Length == 0)
            {
                Fail(loc["modedit.needIdAndName"]);
                return;
            }

            string temporary = Path.Combine(Path.GetTempPath(), "civdle-modcheck-" + Guid.NewGuid().ToString("N"));
            try
            {
                string directory = _draft.WriteTo(temporary);
                var check = ModValidator.Check(Ui.DataDirectory, directory);
                _statusOk = check.Ok;
                _status = check.Message;
            }
            finally
            {
                TryDelete(temporary);
            }

            Rebuild();
        }

        /// <summary>Uložit se smí až to, co projde kontrolou — vadný mod v mods/ znamená, že hra příště nenaběhne.</summary>
        private void SaveMod()
        {
            CheckMod();
            if (!_statusOk)
            {
                return;
            }

            try
            {
                string directory = _draft.WriteTo(Ui.ModsDirectory);
                _status = Ui.Loc.Format("modedit.saved", directory);
                _statusOk = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Fail(ex.Message);
                return;
            }

            Rebuild();
        }

        private void Fail(string message)
        {
            _status = message;
            _statusOk = false;
            Rebuild();
        }

        private static void TryDelete(string directory)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (IOException)
            {
                // Dočasná složka v temp nikomu nevadí; smaže ji systém.
            }
        }

        // ----- drobné stavební kameny -----

        private static VisualElement Section(VisualElement parent, string title)
        {
            var box = Card(parent);
            Header(box, title).style.marginTop = 0f;
            return box;
        }

        private static void TextRow(VisualElement box, string label, string value, Action<string> onChange)
        {
            var row = Row(box);
            Cell(row, label, 160f, UiPalette.Text);
            var input = new TextField { value = value };
            input.style.width = FieldWidth;
            input.RegisterValueChangedCallback(evt => onChange(evt.newValue ?? string.Empty));
            row.Add(input);
        }

        /// <summary>
        /// Udělá z uživatelského textu použitelné ID. Mezery a velká písmena v ID
        /// jsou nejčastější důvod, proč se mod nenačte — tohle je ušetří.
        /// </summary>
        internal static string Slug(string text)
        {
            var chars = new List<char>(text.Length);
            foreach (char c in text.Trim().ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c) || c == '_')
                {
                    chars.Add(c);
                }
                else if (c is ' ' or '-')
                {
                    chars.Add('_');
                }
            }

            return new string(chars.ToArray());
        }
    }
}
