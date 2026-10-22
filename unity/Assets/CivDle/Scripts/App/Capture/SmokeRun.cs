#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using CivDle.Core.Save;
using CivDle.Logic.Capture;
using CivDle.Logic.Ui.Hud;
using CivDle.UI.Screens;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Průjezd hrou v hotovém playeru (<c>--smoke [zpráva]</c>, převod MonoGame
    /// <c>SmokeRun</c>): zapne každý nástroj, otevře každou odbočku HUD,
    /// pauzu, uloží kartu a pár snímků videa, uloží a znovu načte hru.
    /// Pády, které se objeví až po kliknutí, testy simulace nechytí a ruční
    /// hraní je nespolehlivé; tohle projde všechno za chvíli a skončí hlasitě.
    ///
    /// <para>Selhání = výjimka nebo chyba v logu během kroku (Unity výjimky
    /// z herní smyčky jen loguje, proto se poslouchá log), nebo krok, který
    /// nedoběhne. Běží v dočasném profilu — ukládání nesahá na hráčův save.</para>
    /// </summary>
    public sealed class SmokeRun
    {
        /// <summary>Kolik snímků nechat žít obrazovku či nástroj mezi kroky.</summary>
        private const int FramesPerStep = 6;

        private readonly GameServices _services;
        private readonly List<string> _passed = new List<string>();
        private string? _failure;

        private SmokeRun(GameServices services) => _services = services;

        /// <summary>Projede hru; <paramref name="finished"/> dostane 0 = vše prošlo, 1 = selhání.</summary>
        public static IEnumerator Run(GameServices services, string? reportPath, Action<int> finished, double minutes = 6)
        {
            var smoke = new SmokeRun(services);
            Application.logMessageReceived += smoke.OnLog;
            try
            {
                yield return smoke.Tour(minutes);
            }
            finally
            {
                Application.logMessageReceived -= smoke.OnLog;
            }

            string report = smoke._failure == null
                ? $"smoke OK ({smoke._passed.Count} kroků): {string.Join(", ", smoke._passed)}"
                : $"smoke SELHAL: {smoke._failure}\nprošlo ({smoke._passed.Count}): {string.Join(", ", smoke._passed)}";
            if (smoke._failure == null)
            {
                Debug.Log("CivDle: " + report);
            }
            else
            {
                Debug.LogError("CivDle: " + report);
            }

            if (reportPath != null)
            {
                try
                {
                    File.WriteAllText(reportPath, report);
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Debug.LogError($"CivDle: zprávu smoke nejde zapsat: {error.Message}");
                }
            }

            finished(smoke._failure == null ? 0 : 1);
        }

        /// <summary>Kroky, které prošly (testy).</summary>
        public IReadOnlyList<string> Passed => _passed;

        private IEnumerator Tour(double minutes)
        {
            var services = _services;
            var ui = services.UiContext;
            var content = services.Content;
            var city = CityFixture.Grow(content, seed: 20260728, minutes: minutes);
            var metadata = new SaveMetadata(city.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id, DateTime.UtcNow);
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, new GameLaunch(city, metadata, "smoke"), found => scene = found);
            if (!Check("hra: vstup do města", scene != null && scene.Hud != null && ui != null) || scene == null || ui == null)
            {
                yield break;
            }

            ui.Screens.Clear(); // uvítací okna (denní odměna) by hru zastavila
            var tools = scene.Tools!;
            var hud = scene.Hud!;

            // Nástroje mapy: každý zapnout a nechat chvíli žít (duchové, hledání místa).
            foreach (var (name, toggle) in new (string, Action)[]
            {
                ("silnice", tools.ToggleRoad),
                ("sloučení", tools.ToggleMerge),
                ("sázení", tools.TogglePlant),
                ("snímání šablony", tools.ToggleTemplateCapture),
            })
            {
                toggle();
                yield return Frames();
                if (!Check($"nástroj: {name}"))
                {
                    yield break;
                }

                tools.Clear();
            }

            // Každá odbočka HUD, za kterou je obrazovka (překryvy se přepnou tam a zpět).
            foreach (HudScreenButton button in Enum.GetValues(typeof(HudScreenButton)))
            {
                if (button is HudScreenButton.Speed or HudScreenButton.Home)
                {
                    continue;
                }

                hud.PressScreenButton(button);
                yield return Frames();
                bool opened = ui.Screens.Top != null;
                if (button is HudScreenButton.Bottlenecks or HudScreenButton.Network or HudScreenButton.Subsea)
                {
                    hud.PressScreenButton(button); // přepínač pohledu — vypnout
                }

                ui.Screens.Clear();
                yield return Frames();
                if (!Check($"odbočka: {button}{(opened ? string.Empty : " (bez obrazovky)")}"))
                {
                    yield break;
                }
            }

            ui.Screens.Push(new PauseScreen(ui));
            yield return Frames();
            ui.Screens.Clear();
            if (!Check("pauza: otevřít a zavřít"))
            {
                yield break;
            }

            yield return scene.SaveShareCard(fullDetail: false);
            if (!Check("fotka: karta", scene.LastShareCard != null && File.Exists(scene.LastShareCard)))
            {
                yield break;
            }

            // Video: pár snímků jízdy kamery nad kopií světa.
            scene.ToggleTakeRecording();
            float start = Time.unscaledTime;
            while (Time.unscaledTime - start < 0.6f)
            {
                scene.ViewCamera.Position += new System.Numerics.Vector2(3f, 0f);
                yield return null;
            }

            scene.ToggleTakeRecording();
            for (int frame = 0; frame < 20000 && scene.LastVideo == null && _failure == null; frame++)
            {
                yield return null;
            }

            scene.SetPhotoMode(false);
            if (!Check("video: pár snímků", scene.LastVideo != null))
            {
                yield break;
            }

            // Uložit a znovu načíst přes „Pokračovat" (dočasný profil).
            bool saved = services.Flow.SaveNow();
            if (!Check("save: uložit", saved))
            {
                yield break;
            }

            string? error = services.Flow.Continue();
            GameScene? reloaded = null;
            for (int frame = 0; frame < CaptureScenes.TimeoutFrames && reloaded == null && error == null; frame++)
            {
                yield return null;
                if (services.Flow.Current is { } current && !ReferenceEquals(current.Simulation, city))
                {
                    reloaded = CaptureScenes.SceneOf(current.Simulation);
                }
            }

            yield return Frames();
            Check("save: načíst přes Pokračovat", error == null && reloaded?.Simulation?.Buildings.Length == city.Buildings.Length);
        }

        private bool Check(string step, bool ok = true)
        {
            if (_failure != null)
            {
                return false;
            }

            if (!ok)
            {
                _failure = step;
                return false;
            }

            _passed.Add(step);
            return true;
        }

        private static IEnumerator Frames()
        {
            for (int i = 0; i < FramesPerStep; i++)
            {
                yield return null;
            }
        }

        /// <summary>Výjimka nebo chyba v logu během kroku je selhání (Unity výjimky ze smyčky jen loguje).</summary>
        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (_failure == null && (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                && !message.StartsWith("CivDle: smoke", StringComparison.Ordinal))
            {
                string after = _passed.Count > 0 ? _passed[_passed.Count - 1] : "start";
                _failure = $"chyba v logu po kroku „{after}“: {message}\n{stackTrace}";
            }
        }
    }
}
