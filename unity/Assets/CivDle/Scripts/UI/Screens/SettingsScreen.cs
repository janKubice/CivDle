#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.UI.Controls;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Nastavení (převod MonoGame <c>SettingsScreen</c>): jazyk, rozlišení,
    /// okno, VSync, zvuk, detail (s popisem, co volba dělá), přístupnost
    /// (měřítko UI, méně pohybu, barevná vodítka, stíny) a focení.
    ///
    /// <para>Mění se až tlačítkem Použít — hráč si volby nachystá a pak je
    /// najednou vyzkouší. Uložení a promítnutí (okno, detail, měřítko UI)
    /// dělá <see cref="ISettingsAccess.Update"/>; změna jazyka přeloží všechny
    /// otevřené obrazovky.</para>
    /// </summary>
    public sealed class SettingsScreen : UiScreen
    {
        private static readonly (int Width, int Height)[] BaseResolutions =
        {
            (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160),
        };

        private static readonly float[] UiScales = { 0.8f, 0.9f, 1.0f, 1.15f, 1.3f, 1.45f, 1.6f };

        private static readonly DetailQuality[] DetailSteps =
        {
            DetailQuality.Performance, DetailQuality.Balanced, DetailQuality.Detailed, DetailQuality.Maximum,
        };

        private static readonly CaptureResolution[] CaptureSteps =
        {
            CaptureResolution.Hd1080, CaptureResolution.Qhd1440, CaptureResolution.Uhd4K,
        };

        private static readonly string[] WindowModeKeys =
        {
            "settings.windowMode.windowed", "settings.windowMode.borderless", "settings.windowMode.fullscreen",
        };

        private readonly List<(int Width, int Height)> _resolutions;
        private int _language;
        private int _resolution;
        private int _windowMode;
        private bool _vsync;
        private int _volume;
        private int _music;
        private int _uiScale;
        private bool _reduceMotion;
        private bool _colorCues;
        private int _detail;
        private int _capture;
        private bool _captureStrip;
        private bool _tiltShift;
        private bool _shadows;

        public SettingsScreen(UiContext ui)
            : base(ui, "Settings")
        {
            var settings = ui.Settings.Current;
            _resolutions = new List<(int, int)>(BaseResolutions);
            if (!_resolutions.Contains((settings.ResolutionWidth, settings.ResolutionHeight)))
            {
                // Hráčovo (třeba ručně zapsané) rozlišení v nabídce nesmí zmizet.
                _resolutions.Insert(0, (settings.ResolutionWidth, settings.ResolutionHeight));
            }

            _language = IndexOfLanguage(settings.Language);
            _resolution = _resolutions.IndexOf((settings.ResolutionWidth, settings.ResolutionHeight));
            _windowMode = (int)settings.WindowMode;
            _vsync = settings.VSync;
            _volume = Math.Max(0, Math.Min(10, (int)Math.Round(settings.MasterVolume * 10f)));
            _music = Math.Max(0, Math.Min(10, (int)Math.Round(settings.SafeMusicVolume * 10f)));
            _uiScale = NearestUiScale(settings.SafeUiScale);
            _reduceMotion = settings.ReduceMotion;
            _colorCues = settings.ColorCues;
            _detail = Math.Max(0, Array.IndexOf(DetailSteps, settings.Detail));
            _capture = Math.Max(0, Array.IndexOf(CaptureSteps, settings.CaptureResolution));
            _captureStrip = settings.CaptureStrip;
            _tiltShift = settings.CaptureTiltShift;
            _shadows = settings.Shadows;
            Build();
        }

        public override bool IsOverlay => false;

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        private void Build()
        {
            var loc = Ui.Loc;
            var rows = Q<ScrollView>("rows");
            UiKit.StyleScrollers(rows);
            rows.Clear();

            Row(rows, "settings.language", new CycleSelector(loc.Languages.Count, _language, i => LanguageLabel(loc.Languages[i])), i => _language = i);
            Row(rows, "settings.resolution", new CycleSelector(_resolutions.Count, _resolution, i => $"{_resolutions[i].Width} × {_resolutions[i].Height}"), i => _resolution = i);
            Row(rows, "settings.windowMode", new CycleSelector(WindowModeKeys.Length, _windowMode, i => loc[WindowModeKeys[i]]), i => _windowMode = i);
            Row(rows, "settings.vsync", OnOff(_vsync), i => _vsync = i == 0);
            Row(rows, "settings.sound", new CycleSelector(11, _volume, i => i == 0 ? loc["common.off"] : $"{i * 10} %"), i => _volume = i);
            Row(rows, "settings.music", new CycleSelector(11, _music, i => i == 0 ? loc["common.off"] : $"{i * 10} %"), i => _music = i);

            var detailHint = UiKit.Label(loc[DetailHintKey(_detail)], "civ-wrap");
            detailHint.AddToClassList("civ-hint");
            Row(rows, "settings.detail", new CycleSelector(DetailSteps.Length, _detail, i => loc[DetailNameKey(i)]), i =>
            {
                _detail = i;
                detailHint.text = loc[DetailHintKey(i)];
            });
            rows.Add(detailHint);

            var accessibility = UiKit.Label(loc["settings.accessibility"], "civ-text-accent");
            accessibility.AddToClassList("civ-section-gap");
            accessibility.AddToClassList("civ-center");
            rows.Add(accessibility);
            Row(rows, "settings.uiScale", new CycleSelector(UiScales.Length, _uiScale, i => $"{UiScales[i] * 100f:0} %"), i => _uiScale = i);
            Row(rows, "settings.reduceMotion", OnOff(_reduceMotion), i => _reduceMotion = i == 0);
            Row(rows, "settings.colorCues", OnOff(_colorCues), i => _colorCues = i == 0);
            Row(rows, "settings.shadows", OnOff(_shadows), i => _shadows = i == 0);
            Row(rows, "settings.capture", new CycleSelector(CaptureSteps.Length, _capture, i => loc[CaptureNameKey(i)]), i => _capture = i);
            var captureHint = UiKit.Label(loc["settings.capture.hint"], "civ-text-dim");
            captureHint.AddToClassList("civ-wrap");
            captureHint.AddToClassList("civ-hint");
            rows.Add(captureHint);
            Row(rows, "settings.captureStrip", OnOff(_captureStrip), i => _captureStrip = i == 0);
            Row(rows, "settings.captureTiltShift", OnOff(_tiltShift), i => _tiltShift = i == 0);

            var buttons = Q<VisualElement>("buttons");
            buttons.Clear();
            // Ovládání (přemapování kláves) je tady - z hlavního menu vypadlo, patří k nastavení.
            buttons.Add(UiKit.MenuButton(loc["menu.controls"], () => Ui.Screens.Push(new ControlsScreen(Ui))));
            buttons.Add(UiKit.MenuButton(loc["settings.apply"], Apply));
            buttons.Add(UiKit.MenuButton(loc["settings.back"], Close));
        }

        private CycleSelector OnOff(bool on) => new CycleSelector(2, on ? 0 : 1, i => Ui.Loc[i == 0 ? "common.on" : "common.off"]);

        private void Row(VisualElement parent, string labelKey, CycleSelector selector, Action<int> changed)
        {
            var row = new VisualElement();
            row.AddToClassList("civ-row");
            var label = UiKit.Label(Ui.Loc[labelKey], "civ-row-label");
            row.Add(label);
            row.Add(selector);
            selector.SelectionChanged += changed;
            parent.Add(row);
        }

        private void Apply()
        {
            var resolution = _resolutions[_resolution];
            var settings = Ui.Settings.Current with
            {
                Language = Ui.Loc.Languages[_language].Id,
                ResolutionWidth = resolution.Width,
                ResolutionHeight = resolution.Height,
                WindowMode = (WindowMode)_windowMode,
                VSync = _vsync,
                MasterVolume = _volume / 10f,
                MusicVolume = _music / 10f,
                UiScale = UiScales[_uiScale],
                ReduceMotion = _reduceMotion,
                ColorCues = _colorCues,
                Detail = DetailSteps[_detail],
                CaptureResolution = CaptureSteps[_capture],
                CaptureStrip = _captureStrip,
                CaptureTiltShift = _tiltShift,
                Shadows = _shadows,
            };
            Ui.Settings.Update(settings);

            // Změna jazyka rozešle událost — tahle i spodní obrazovky se přeloží.
            Ui.Loc.SetLanguage(settings.Language);
        }

        private static string CaptureNameKey(int step) => $"settings.capture.{CaptureSteps[step].ToString().ToLowerInvariant()}";

        private static string DetailNameKey(int step) => $"settings.detail.{DetailSteps[step].ToString().ToLowerInvariant()}";

        private static string DetailHintKey(int step) => DetailNameKey(step) + ".hint";

        private static string LanguageLabel(LanguageDef language) =>
            language.IsComplete ? language.NativeName : $"{language.NativeName} ({language.Coverage * 100:0} %)";

        private static int NearestUiScale(float scale)
        {
            int best = 0;
            for (int i = 1; i < UiScales.Length; i++)
            {
                if (Math.Abs(UiScales[i] - scale) < Math.Abs(UiScales[best] - scale))
                {
                    best = i;
                }
            }

            return best;
        }

        private int IndexOfLanguage(string id)
        {
            var languages = Ui.Loc.Languages;
            for (int i = 0; i < languages.Count; i++)
            {
                if (languages[i].Id == id)
                {
                    return i;
                }
            }

            return 0;
        }
    }
}
