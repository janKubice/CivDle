#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using CivDle.Art;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Save;
using CivDle.Logic.Input;
using CivDle.UI;
using CivDle.UI.Controls;
using CivDle.UI.Screens;
using CivDle.World;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Šablony a obrazovky UI (F3): každá šablona je v katalogu, každý klíč
    /// textu v ní existuje ve všech jazycích a každá obrazovka se otevře bez
    /// chybějícího textu (<c>~klíč~</c>) a bez chybějícího prvku šablony.
    /// </summary>
    public sealed class UiScreensTests
    {
        private const string CatalogPath = "Assets/CivDle/UI/CivDleUiCatalog.asset";

        private static readonly string[] ScreenTemplates =
        {
            "MainMenu", "Pause", "NewGame", "Loading", "Settings", "HowToPlay", "Error",
        };

        [Test]
        public void EveryTemplateKeyExistsInEveryLanguage()
        {
            var catalog = LoadCatalog();
            var content = new ContentLoader().LoadFrom(DataDirectory);
            foreach (string name in ScreenTemplates)
            {
                Assert.DoesNotThrow(() => catalog.Get(name), $"šablona {name} v katalogu");
            }

            var missing = new List<string>();
            foreach (var tree in catalog.Trees)
            {
                var root = tree.Instantiate();
                root.Query<LocLabel>().ForEach(label => Check(content, tree.name, label.Key, missing));
                root.Query<LocButton>().ForEach(button =>
                {
                    Check(content, tree.name, button.Key, missing);
                    if (!string.IsNullOrEmpty(button.TooltipKey))
                    {
                        Check(content, tree.name, button.TooltipKey, missing);
                    }
                });
            }

            Assert.IsEmpty(missing, string.Join("\n", missing));
        }

        [Test]
        public void EveryScreenOpensWithAllItsTexts()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var flow = new RecordingFlow();
                var ui = Context(content, sprites, atlas, savePath, flow);
                var screens = new Func<IUiScreen>[]
                {
                    () => new MainMenuScreen(ui, "status"),
                    () => new NewGameScreen(ui),
                    () => new PauseScreen(ui),
                    () => new SettingsScreen(ui),
                    () => new HowToPlayScreen(ui),
                    () => new LoadingScreen(ui, "loading.newWorld", null, _ => { }),
                    () => new ErrorScreen(ui, "title", "message", "advice", "log", null, "quit"),
                };

                foreach (var open in screens)
                {
                    var screen = open();
                    ui.Screens.ReplaceAll(screen);
                    var untranslated = new List<string>();
                    screen.Root.Query<TextElement>().ForEach(text =>
                    {
                        if (text.text != null && text.text.Contains("~"))
                        {
                            untranslated.Add(text.text);
                        }
                    });

                    Assert.IsEmpty(untranslated, $"{screen.Root.name}: {string.Join(", ", untranslated)}");
                }

                // Hlavní menu bez savu nabízí Hrát; se savem Pokračovat.
                flow.HasSave = true;
                ui.Screens.ReplaceAll(new MainMenuScreen(ui));
                var first = ui.Screens.Top!.Root.Q<VisualElement>("buttons").Q<Button>();
                Assert.AreEqual(ui.Loc["menu.continue"], first.text);
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        [Test]
        public void EscapeClosesAnOverlayButNotTheMainMenu()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var keyboard = new ScriptedKeyboard();
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow(), keyboard);
                ui.Screens.ReplaceAll(new MainMenuScreen(ui));
                ui.Screens.Push(new HowToPlayScreen(ui));
                Assert.AreEqual(2, ui.Screens.Count);

                keyboard.Pressed = GameKey.Escape;
                ui.Screens.Update(0.016f);
                Assert.AreEqual(1, ui.Screens.Count, "Escape zavře návod");
                Assert.IsTrue(ui.Screens.IsTop<MainMenuScreen>());

                ui.Screens.Update(0.016f);
                Assert.AreEqual(1, ui.Screens.Count, "menu Escape nezavře");
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        private static UiContext Context(
            GameContent content, SpriteCatalog sprites, RuntimeSpriteAtlas atlas, string savePath, IGameFlow flow, IKeyboardInput? keyboard = null)
        {
            var galaxy = new GalaxyContent(DataDirectory, Array.Empty<ModPackage>(), content);
            var root = new VisualElement();
            var hud = new VisualElement();
            var screens = new VisualElement();
            var popups = new VisualElement();
            root.Add(hud);
            root.Add(screens);
            root.Add(popups);
            var profile = new PlayerProfile();
            return new UiContext(
                LoadCatalog(), content, galaxy, new Localization(content.Languages, "cs"),
                new FixedSettings(), new FixedProfile(profile), new SaveStore(savePath), sprites, atlas,
                keyboard ?? new ScriptedKeyboard(), flow, hud, screens, popups, isDemo: false);
        }

        private static void Check(GameContent content, string template, string key, List<string> missing)
        {
            if (string.IsNullOrEmpty(key))
            {
                missing.Add($"{template}: prvek bez klíče");
                return;
            }

            foreach (var language in content.Languages.All)
            {
                if (!language.Strings.ContainsKey(key))
                {
                    missing.Add($"{template}: '{key}' chybí v jazyce {language.Id}");
                }
            }
        }

        private static UiCatalog LoadCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UiCatalog>(CatalogPath);
            Assert.IsNotNull(catalog, "katalog UI — spusť CivDle ▸ Nastavit projekt");
            return catalog;
        }

        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));

        private sealed class RecordingFlow : IGameFlow
        {
            public bool HasSave { get; set; }

            public string? Continue() => null;

            public void QuickStart()
            {
            }

            public void StartCustom(long seed, int presetIndex, bool sandbox, bool frontier)
            {
            }

            public bool SaveNow() => true;

            public void QuitToMenu()
            {
            }

            public void Exit()
            {
            }
        }

        private sealed class FixedSettings : ISettingsAccess
        {
            public GameSettings Current { get; private set; } = new GameSettings { Language = "cs" };

            public event Action<GameSettings>? Changed;

            public void Update(GameSettings settings)
            {
                Current = settings;
                Changed?.Invoke(settings);
            }
        }

        private sealed class FixedProfile : IProfileAccess
        {
            public FixedProfile(PlayerProfile profile)
            {
                Current = profile;
                Keys = new KeyMap(profile);
            }

            public PlayerProfile Current { get; }

            public KeyMap Keys { get; }

            public void Save()
            {
            }
        }

        private sealed class ScriptedKeyboard : IKeyboardInput
        {
            public GameKey? Pressed { get; set; }

            public bool IsDown(GameKey key) => false;

            public bool WasPressed(GameKey key) => Pressed == key;
        }
    }
}
