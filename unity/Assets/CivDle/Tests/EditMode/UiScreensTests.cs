#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CivDle.Art;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.UI;
using CivDle.UI.Controls;
using CivDle.UI.Hud;
using CivDle.UI.Screens;
using CivDle.World;
using CivDle.World.Overlays;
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
            "MainMenu", "Pause", "NewGame", "Loading", "Settings", "HowToPlay", "Error", "Dialog", "Tech", "Hud", "Blank",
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
                var sim = Town(content);
                int eventIndex = content.Events.Count > 0 ? 0 : -1;
                var offline = new OfflineSummary(3600, 3600, new double[content.Resources.Count], 12, 3);
                offline.ResourceGains[0] = 250;
                var screens = new List<Func<IUiScreen>>
                {
                    () => new AscensionScreen(ui, sim),
                    () => new QuestsScreen(ui, sim),
                    () => new TechScreen(ui, sim),
                    () => new BuildingInfoScreen(ui, sim, 0, _ => { }),
                    () => new RunSummaryScreen(ui, content, RunSummary.None),
                    () => new OfflineSummaryScreen(ui, content, offline),
                    () => new DailyRewardScreen(ui, content, 3, new[] { new ResourceAmount(0, 10) }),
                    () => new MainMenuScreen(ui, "status"),
                    () => new NewGameScreen(ui),
                    () => new PauseScreen(ui),
                    () => new SettingsScreen(ui),
                    () => new HowToPlayScreen(ui),
                    () => new LoadingScreen(ui, "loading.newWorld", null, _ => { }),
                    () => new ErrorScreen(ui, "title", "message", "advice", "log", null, "quit"),
                    () => new AchievementsScreen(ui, sim),
                    () => new LeaderboardScreen(ui, sim),
                    () => new ChronicleScreen(ui),
                    () => new ChroniclePageScreen(ui, sim),
                    () => new GrandWorkScreen(ui, sim),
                    () => new FiguresScreen(ui, sim),
                    () => new DoctrinesScreen(ui, sim),
                    () => new ElectionScreen(ui, sim),
                    () => new CarillonScreen(ui, sim, new Logic.Audio.CarillonPlayer(ui.Sounds, content.Carillon.NoteSeconds)),
                    () => new PrayerScreen(ui, sim, (_, _) => { }),
                    () => new LegacyScreen(ui, sim),
                    () => new StatsScreen(ui, sim.History),
                    () => new SettlementsScreen(ui, sim, new Camera2D()),
                    () => new SettlementPlanScreen(ui, sim, 0),
                    () => new ChainsScreen(ui, sim),
                    () => new FrontierScreen(ui, sim),
                    () => new PoliciesScreen(ui, sim),
                    () => new OrbitScreen(ui, sim),
                    () => new ScenariosScreen(ui),
                    () => new ControlsScreen(ui),
                    () =>
                    {
                        var controls = new ControlsScreen(ui);
                        controls.Listen(GameAction.OpenTech);
                        return controls;
                    },
                    () => new OnlineStatusScreen(ui),
                    () =>
                    {
                        // Ladicí menu: každá páka, která neotevírá okno, se zmáčkne a nespadne.
                        var debug = new DebugScreen(ui, sim, new Camera2D(), new CheatMode(), () => { });
                        ui.Screens.Push(debug);
                        debug.PullEveryLever();
                        Assert.IsNotEmpty(debug.Status, "poslední páka něco ohlásila");
                        return debug;
                    },
                    () => new ModManagerScreen(ui),
                    () => new ModEditorScreen(ui),
                    () => new SpriteEditorScreen(ui, Path.Combine(Path.GetTempPath(), $"civdle-sprite-{Guid.NewGuid():N}.png")),
                    () => new NewGamePlusScreen(ui, sim),
                    () => new ArchiveScreen(ui),
                    () => new DemoFinaleScreen(ui, content, RunSummary.None),
                    () => new TimelapseListScreen(ui),
                    () => new TimelapseScreen(ui, content, sim.History, sim.Terrain, sim.Seed, () => { }),
                    () =>
                    {
                        // Celá sekvence konce: každá stránka bez chybějícího textu.
                        var ending = new EndingScreen(ui, sim, replay: true, newGamePlus: null);
                        ui.Screens.Push(ending);
                        for (int step = 0; step < 20 && !ending.IsOnFinalPage; step++)
                        {
                            if (ui.Screens.Top != ending)
                            {
                                ui.Screens.Pop(); // zavřený časosběr či kronika posunou sekvenci sami
                            }
                            else
                            {
                                ending.Next();
                            }
                        }

                        Assert.IsTrue(ending.IsOnFinalPage, "sekvence konce dojde na poslední stránku");
                        return ending;
                    },
                    () => new TemplatesScreen(ui, () => { }, _ => { }),
                    () =>
                    {
                        // Detail suroviny je druhá polovina obrazovky.
                        var chains = new ChainsScreen(ui, sim);
                        chains.ShowResource(0);
                        return chains;
                    },
                };
                if (eventIndex >= 0)
                {
                    screens.Add(() => new EventScreen(ui, sim, eventIndex));
                }

                if (content.PointsOfInterest.Count > 0)
                {
                    screens.Add(() => new ExpeditionScreen(ui, sim, new PointOfInterest(20, 20, 0)));
                }

                if (content.NpcCities.Archetypes.Count > 0)
                {
                    // Cizí město, se kterým hráč ještě nic nemá — výchozí stav vztahu.
                    screens.Add(() => new CityScreen(ui, sim, new Camera2D(), new NpcCity(1, 40, 40, 0, 0)));
                }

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
        public void TheGalaxyOpensAfterTheGateAndOffersTheShipAndLanding()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            var opened = new List<IUiScreen>();
            try
            {
                var flow = new RecordingFlow();
                var ui = Context(content, sprites, atlas, savePath, flow);
                var sim = Town(content);
                string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
                string presetId = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id;
                var session = Core.Galaxy.GalaxySession.Resume(ui.Galaxy, new LoadedSave(sim, new SaveMetadata(1, sizeId, presetId, DateTime.UtcNow), null));
                var carillon = new Logic.Audio.CarillonPlayer(Logic.Audio.SilentSounds.Instance, content.Carillon.NoteSeconds);
                var screens = new HudScreens(ui, sim, new Camera2D(), null, session, carillon);
                Assert.IsFalse(screens.CanOpen(Logic.Ui.Hud.HudScreenButton.Galaxy), "před bránou se galaxie nenabízí");

                // Brána stejnou cestou jako ladicí menu: dostavěný projekt ji otevře.
                Assert.GreaterOrEqual(sim.DebugBuildNearCity(content.Buildings.IndexOf("star_gate")), 0);
                Assert.IsTrue(sim.IsGateOpened);
                session.State.Refresh(sim); // ve hře to udělá session.Update po pár tikách
                Assert.IsTrue(session.IsOpen);
                Assert.IsTrue(screens.CanOpen(Logic.Ui.Hud.HudScreenButton.Galaxy));

                var galaxy = (GalaxyScreen)screens.Create(Logic.Ui.Hud.HudScreenButton.Galaxy)!;
                opened.Add(galaxy);
                ui.Screens.ReplaceAll(galaxy);
                AssertTranslated(galaxy);
                foreach (var world in session.Catalog.Worlds)
                {
                    galaxy.Select(world.Id);
                    AssertTranslated(galaxy);
                }

                var target = session.DebugReadyShip();
                Assert.IsNotNull(target, "k prvnímu světu jde postavit loď");
                galaxy.Select(target!.Id);
                AssertTranslated(galaxy);

                var landing = new LandingScreen(ui, session);
                opened.Add(landing);
                ui.Screens.Push(landing);
                Assert.IsNotEmpty(landing.Sites, "loď má kam přistát");
                AssertTranslated(landing);

                var museum = new MuseumScreen(ui);
                ui.Screens.Push(museum);
                AssertTranslated(museum);

                var warp = new WarpScreen(ui, target, () => { });
                opened.Add(warp);
                ui.Screens.Push(warp);
                warp.Update(0.5f);
                AssertTranslated(warp);
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }

            static void AssertTranslated(IUiScreen screen)
            {
                var untranslated = new List<string>();
                screen.Root.Query<TextElement>().ForEach(text =>
                {
                    if (text.text != null && text.text.Contains("~"))
                    {
                        untranslated.Add(text.text);
                    }
                });
                Assert.IsEmpty(untranslated, $"{screen.GetType().Name}: {string.Join(", ", untranslated)}");
            }
        }

        /// <summary>
        /// Obdoba MonoGame <c>FeatureReachabilityTests</c> pro rozhraní: každá
        /// odbočka HUD vede na obrazovku, která se otevře bez chybějícího
        /// textu. Tlačítko, za kterým nic není, by slibovalo mechaniku,
        /// ke které se hráč nedostane.
        /// </summary>
        [Test]
        public void EveryHudButtonLeadsToAScreen()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow());
                var sim = Town(content);
                string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
                string presetId = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id;
                var session = Core.Galaxy.GalaxySession.Resume(ui.Galaxy, new LoadedSave(sim, new SaveMetadata(1, sizeId, presetId, DateTime.UtcNow), null));
                sim.DebugBuildNearCity(content.Buildings.IndexOf("star_gate"));
                session.State.Refresh(sim);
                var carillon = new Logic.Audio.CarillonPlayer(Logic.Audio.SilentSounds.Instance, content.Carillon.NoteSeconds);
                var screens = new HudScreens(ui, sim, new Camera2D(), null, session, carillon);
                foreach (Logic.Ui.Hud.HudScreenButton button in Enum.GetValues(typeof(Logic.Ui.Hud.HudScreenButton)))
                {
                    if (button is Logic.Ui.Hud.HudScreenButton.Speed or Logic.Ui.Hud.HudScreenButton.Home
                        or Logic.Ui.Hud.HudScreenButton.Bottlenecks or Logic.Ui.Hud.HudScreenButton.Network
                        or Logic.Ui.Hud.HudScreenButton.Subsea)
                    {
                        continue; // přepínače pohledu, ne obrazovky
                    }

                    Assert.IsTrue(screens.CanOpen(button), $"odbočka {button} nemá obrazovku");
                    var screen = screens.Create(button);
                    Assert.IsNotNull(screen, $"odbočka {button} nic neotevřela");
                    ui.Screens.ReplaceAll(screen);
                    var untranslated = new List<string>();
                    screen!.Root.Query<TextElement>().ForEach(text =>
                    {
                        if (text.text != null && text.text.Contains("~"))
                        {
                            untranslated.Add(text.text);
                        }
                    });
                    Assert.IsEmpty(untranslated, $"{button}: {string.Join(", ", untranslated)}");
                }
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        [Test]
        public void DarkTranslucentPanelsCoverTheGameLikeTheyDidInGamma()
        {
            // Černý panel s gamma alfou 0,8 má v lineárním míchání zakrýt stejně:
            // podklad c → c·0,2 v gammě ⇔ lineární alfa 1 − 0,2^2,2 ≈ 0,971.
            Assert.AreEqual(248, UiKit.LinearBlendAlpha(new Logic.Primitives.Rgba(18, 22, 30, 204)));
            Assert.AreEqual(255, UiKit.LinearBlendAlpha(new Logic.Primitives.Rgba(18, 22, 30, 255)), "neprůhledná zůstává");
            Assert.AreEqual(0, UiKit.LinearBlendAlpha(new Logic.Primitives.Rgba(0, 0, 0, 0)), "průhledná zůstává");

            // Světlé a barevné plochy nemají přesnou náhradu — zůstávají, jak jsou.
            Assert.AreEqual(26, UiKit.LinearBlendAlpha(new Logic.Primitives.Rgba(255, 255, 255, 26)));
            Assert.AreEqual(140, UiKit.LinearBlendAlpha(new Logic.Primitives.Rgba(96, 196, 220, 140)));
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

        [Test]
        public void TheHudBuildsAndSpeaksInEveryRowWithoutMissingTexts()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            HudController? hud = null;
            try
            {
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow());
                var sim = Town(content);
                var camera = new Camera2D();
                camera.SetViewport(1280, 720);
                camera.CenterOn(new System.Numerics.Vector2(3.5f * 16f, 3.5f * 16f), 2f);
                var pointer = new StillPointer();
                var tools = new MapTools(sim, camera, pointer, content);
                var guide = new OnboardingGuide(content, sim, new PlayerProfile());
                var context = new HudContext(ui, sim, tools, camera, new WorldOverlays(), new GameSpeed(), guide, pointer, new StillHost());
                hud = new HudController(context, new HudScreens(ui, sim, camera, null));
                for (int i = 0; i < 4; i++)
                {
                    hud.Update(0.3f);
                }

                Assert.AreSame(hud.Root, ui.HudLayer[0], "HUD leží ve vrstvě HUD");
                hud.SetBuildMenuOpen(true);
                hud.Update(0.3f);
                Assert.IsTrue(hud.BuildMenu.IsOpen);
                Assert.IsNotEmpty(hud.BuildMenu.Items, "v katalogu je co stavět");

                // Výběr budovy z katalogu a Escape: nejdřív nástroj, pak katalog.
                tools.ToggleBuilding(hud.BuildMenu.Items[0]);
                Assert.IsTrue(tools.CancelTopmost());
                Assert.IsTrue(hud.CloseTopmostMenu());
                Assert.IsFalse(hud.BuildMenu.IsOpen);

                hud.Toasts.Add("zpráva", Logic.Ui.UiPalette.Good);
                hud.Banner.Show("titulek", "podtitul", Logic.Ui.UiPalette.Accent, 3f);
                hud.Update(0.3f);

                var untranslated = new List<string>();
                hud.Root.Query<TextElement>().ForEach(text =>
                {
                    if (text.text != null && text.text.Contains("~"))
                    {
                        untranslated.Add(text.text);
                    }
                });
                Assert.IsEmpty(untranslated, string.Join(", ", untranslated));
            }
            finally
            {
                hud?.Dispose();
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        /// <summary>
        /// Notový editor zvonohry (F6): klik posune tón a hned ho zahraje,
        /// ukázka hraje celou melodii přes přehrávač hry.
        /// </summary>
        [Test]
        public void TheCarillonEditorRingsEachNoteAndPlaysTheTune()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = Town(content);
            var sounds = new RecordingSounds();
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow());
                ui.Sounds = sounds;
                var player = new Logic.Audio.CarillonPlayer(sounds, content.Carillon.NoteSeconds);
                var screen = new CarillonScreen(ui, sim, player);
                ui.Screens.ReplaceAll(screen);

                int before = sim.Carillon[0];
                screen.Cycle(0);
                int after = sim.Carillon[0];
                Assert.AreEqual(before + 1 >= Carillon.Degrees ? Carillon.Rest : before + 1, after);
                CollectionAssert.AreEqual(new[] { $"bell{after}" }, sounds.Played, "tón se ozve hned po kliknutí");
                Assert.AreEqual(after == Carillon.Rest ? ui.Loc["carillon.rest"] : (after + 1).ToString(), screen.NoteButton(0)!.text);

                sounds.Played.Clear();
                screen.PlayPreview();
                player.Update(0.0, sim);
                screen.Update(0.01f);
                Assert.AreEqual(1, sounds.Played.Count, "ukázka začne prvním tónem");
                Assert.IsTrue(player.IsPlaying);
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        /// <summary>
        /// Kruhová nabídka ovladače (F6): spoušť ji ukáže, páčka vybere,
        /// puštění spustí položku a nabídka zmizí.
        /// </summary>
        [Test]
        public void TheRadialMenuShowsWhileTheTriggerIsHeld()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow());
                var parent = new VisualElement();
                var view = new RadialMenuView(ui, parent);
                var fired = new List<string>();
                view.SetItems(new[]
                {
                    new Logic.Input.RadialItem("ui.build", "stavět", () => fired.Add("build")),
                    new Logic.Input.RadialItem("ui.road", "cesty", () => fired.Add("road")),
                    new Logic.Input.RadialItem(null, "bez ikony", () => fired.Add("plain")),
                });
                var overlay = parent.Q<VisualElement>("radial-menu");
                Assert.AreEqual(DisplayStyle.None, overlay.style.display.value, "bez spouště není vidět");

                var held = new Logic.Input.PadState(true, new System.Numerics.Vector2(0f, 1f), default, 1f, 0f, Logic.Input.PadButtons.None);
                Assert.IsTrue(view.Update(held));
                Assert.AreEqual(DisplayStyle.Flex, overlay.style.display.value);
                Assert.AreEqual(0, view.Menu.Selected);

                Assert.IsFalse(view.Update(new Logic.Input.PadState(true, default, default, 0f, 0f, Logic.Input.PadButtons.None)));
                Assert.AreEqual(DisplayStyle.None, overlay.style.display.value);
                CollectionAssert.AreEqual(new[] { "build" }, fired);
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        /// <summary>
        /// Publikace modu do Workshopu (F6): tlačítko jen se Steamem, průběh
        /// v procentech, po dokončení věta o pravidlech Workshopu.
        /// </summary>
        [Test]
        public void AModIsPublishedToTheWorkshopOnlyWithSteam()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            string mods = Path.Combine(Path.GetTempPath(), $"civdle-mods-{Guid.NewGuid():N}");
            string mod = Path.Combine(mods, "muj-mod");
            Directory.CreateDirectory(mod);
            File.WriteAllText(Path.Combine(mod, "mod.json"), "{ \"id\": \"muj-mod\", \"name\": \"Můj mod\" }");
            File.WriteAllText(Path.Combine(mod, "resources.json"), "{}");
            try
            {
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow());
                ui.ModsDirectory = mods;
                string publish = ui.Loc["workshop.publish"];

                // Bez Steamu se publikovat nedá a tlačítko se neukáže.
                var withoutSteam = new ModManagerScreen(ui);
                Assert.IsFalse(withoutSteam.Root.Query<Button>().ToList().Any(b => b.text == publish));
                Assert.IsFalse(withoutSteam.Publish("muj-mod"));
                withoutSteam.Dispose();

                var upload = new ScriptedUpload();
                ui.Workshop = () => upload;
                var screen = new ModManagerScreen(ui);
                ui.Screens.ReplaceAll(screen);
                Assert.IsTrue(screen.Root.Query<Button>().ToList().Any(b => b.text == publish));

                Assert.IsTrue(screen.Publish("muj-mod"));
                Assert.AreEqual(mod, upload.Folder);
                Assert.AreEqual("Můj mod", upload.Title);
                Assert.IsFalse(screen.Root.Query<Button>().ToList().Any(b => b.text == publish), "během nahrávání tlačítko zmizí");

                upload.Progress = 0.5;
                screen.Update(0.1f);
                StringAssert.Contains(ui.Loc.Format("workshop.uploading", 50), Texts(screen));

                upload.Stage = UploadStage.Done;
                upload.NeedsLegalAgreement = true;
                screen.Update(0.1f);
                StringAssert.Contains(ui.Loc["workshop.done"], Texts(screen));
                StringAssert.Contains(ui.Loc["workshop.legalAgreement"], Texts(screen));
                Assert.IsTrue(screen.Root.Query<Button>().ToList().Any(b => b.text == publish), "po dokončení jde publikovat znovu");
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
                Directory.Delete(mods, recursive: true);
            }
        }

        private static string Texts(UiScreen screen) =>
            string.Join("\n", screen.Root.Query<Label>().ToList().Select(label => label.text));

        /// <summary>Nahrávání bez Steamu: test posouvá fáze ručně.</summary>
        private sealed class ScriptedUpload : IWorkshopUpload
        {
            public string Folder { get; private set; } = string.Empty;

            public string Title { get; private set; } = string.Empty;

            public UploadStage Stage { get; set; }

            public double Progress { get; set; }

            public ulong PublishedId => 1;

            public string Error => string.Empty;

            public bool NeedsLegalAgreement { get; set; }

            public bool IsRunning => Stage == UploadStage.Creating || Stage == UploadStage.Uploading;

            public bool Begin(string folder, string title, string description, string previewFile)
            {
                Folder = folder;
                Title = title;
                Stage = UploadStage.Uploading;
                return true;
            }

            public void Update()
            {
            }

            public void Dispose()
            {
            }
        }

        /// <summary>Zvuky bez zvukové karty: zapíše, co by zaznělo.</summary>
        private sealed class RecordingSounds : Logic.Audio.IGameSounds
        {
            public List<string> Played { get; } = new List<string>();

            public void PlayChop() => Played.Add("chop");

            public void PlayPlace() => Played.Add("place");

            public void PlayChime() => Played.Add("chime");

            public void PlayBell(int degree) => Played.Add($"bell{degree}");
        }

        /// <summary>Malé město: blok domů, pár odtikaných sekund.</summary>
        private static Simulation Town(GameContent content)
        {
            var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            sim.DebugFillStorages();
            int house = content.Buildings.IndexOf("house");
            for (int y = 1; y < 4; y++)
            {
                for (int x = 1; x < 4; x++)
                {
                    sim.TryPlaceBuildingFree(house, x, y);
                }
            }

            for (int i = 0; i < 50; i++)
            {
                sim.Tick();
            }

            return sim;
        }

        /// <summary>
        /// Žebříčky (F6/Steam): sekce výzev, klik na kategorii ukáže špičku,
        /// hráčovo pořadí i mimo první desítku a obrazovka se překreslí, až
        /// data ze sítě dorazí.
        /// </summary>
        [Test]
        public void TheLeaderboardsShowTheStandingsAndThePlayersRank()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = Town(content);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var platform = new OnlineBoards();
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow(), platform: platform);
                var screen = new LeaderboardScreen(ui, sim);
                ui.Screens.ReplaceAll(screen);
                Assert.That(platform.Refreshed, Does.Contain(screen.Selected.Id), "otevření si řekne o čerstvou špičku");
                StringAssert.Contains(ui.Loc["board.challenges"], Texts(screen));
                StringAssert.Contains(ui.Loc["scenario.first_thousand"], Texts(screen));
                StringAssert.Contains(ui.Loc["board.loading"], Texts(screen), "dokud data nedorazí");

                var board = Core.Platform.PlatformCatalog.ChallengeBoards(content.Scenarios)[0];
                screen.Select(board);
                Assert.That(platform.Refreshed, Does.Contain(board.Id));

                platform.Arrive(board.Id, new[]
                {
                    new Core.Platform.LeaderboardEntry(1, "Petra", 600_000, false),
                    new Core.Platform.LeaderboardEntry(2, "Ota", 900_000, false),
                }, player: new Core.Platform.LeaderboardEntry(57, "Já", 1_500_000, true));
                screen.Update(0.1f);

                string texts = Texts(screen);
                StringAssert.Contains("Petra", texts);
                StringAssert.Contains("#57", texts, "hráč mimo desítku vidí své pořadí");
                StringAssert.Contains(ui.Loc.Format("board.you", "Já"), texts);
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        /// <summary>
        /// Achievementy ve hře mají tytéž odznaky jako na Steamu; spoiler bez
        /// odemčení odznak nemá (prozradil by, o co jde).
        /// </summary>
        [Test]
        public void AchievementsShowTheirBadgesButSpoilersStayHidden()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = Town(content);
            var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
            var atlas = new RuntimeSpriteAtlas(sprites);
            string savePath = Path.Combine(Path.GetTempPath(), $"civdle-ui-test-{Guid.NewGuid():N}.civdle");
            try
            {
                var ui = Context(content, sprites, atlas, savePath, new RecordingFlow());
                var screen = new AchievementsScreen(ui, sim);
                ui.Screens.ReplaceAll(screen);

                int lockedSpoilers = Enumerable.Range(0, content.Achievements.Count)
                    .Count(i => content.Achievements[i].Hidden && !sim.IsAchievementUnlocked(i));
                var badges = screen.Root.Query<Image>().ToList().Where(image => image.image != null).ToList();
                Assert.AreEqual(content.Achievements.Count - lockedSpoilers, badges.Count, "odznak má každý kromě zamčených spoilerů");
                Assert.IsTrue(badges.All(image => image.image.width == 64));

                ui.Screens.Pop(); // zavření uvolní textury
            }
            finally
            {
                atlas.Dispose();
                File.Delete(savePath);
            }
        }

        /// <summary>Platforma se sdílenými žebříčky, kterým data „dorazí" na pokyn testu.</summary>
        private sealed class OnlineBoards : Core.Platform.IPlatformServices, Core.Platform.ILeaderboardFeed
        {
            private readonly Dictionary<string, IReadOnlyList<Core.Platform.LeaderboardEntry>> _top = new Dictionary<string, IReadOnlyList<Core.Platform.LeaderboardEntry>>();
            private readonly Dictionary<string, Core.Platform.LeaderboardEntry> _player = new Dictionary<string, Core.Platform.LeaderboardEntry>();

            public List<string> Refreshed { get; } = new List<string>();

            public int Revision { get; private set; }

            public void Arrive(string id, IReadOnlyList<Core.Platform.LeaderboardEntry> top, Core.Platform.LeaderboardEntry player)
            {
                _top[id] = top;
                _player[id] = player;
                Revision++;
            }

            public Core.Platform.LeaderboardEntry? PlayerEntry(string leaderboardId) =>
                _player.TryGetValue(leaderboardId, out var entry) ? entry : (Core.Platform.LeaderboardEntry?)null;

            public void Refresh(string leaderboardId) => Refreshed.Add(leaderboardId);

            public bool IsAvailable => true;

            public bool HasOnlineLeaderboards => true;

            public string PlayerName => "Já";

            public bool LeaderboardsAllowed => true;

            public void UnlockAchievement(string apiName)
            {
            }

            public bool IsAchievementUnlocked(string apiName) => false;

            public void SetStat(string apiName, long value)
            {
            }

            public void SetStat(string apiName, double value)
            {
            }

            public double GetStat(string apiName) => 0;

            public void SubmitScore(string leaderboardId, long score)
            {
            }

            public IReadOnlyList<Core.Platform.LeaderboardEntry> TopScores(string leaderboardId, int count) =>
                _top.TryGetValue(leaderboardId, out var top) ? top : Array.Empty<Core.Platform.LeaderboardEntry>();

            public long? PersonalBest(string leaderboardId) => null;

            public IReadOnlyList<Core.Platform.WorkshopItem> WorkshopItems() => Array.Empty<Core.Platform.WorkshopItem>();

            public IReadOnlyList<string> SubscribedModDirectories() => Array.Empty<string>();

            public void Flush()
            {
            }
        }

        private static UiContext Context(
            GameContent content, SpriteCatalog sprites, RuntimeSpriteAtlas atlas, string savePath, IGameFlow flow,
            IKeyboardInput? keyboard = null, Core.Platform.IPlatformServices? platform = null)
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
                keyboard ?? new ScriptedKeyboard(), flow, hud, screens, popups, isDemo: false, platform);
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

            public string? TraveledTo { get; private set; }

            public void Travel(Core.Galaxy.GalaxySession session, string worldId) => TraveledTo = worldId;

            public void Land(Core.Galaxy.GalaxySession session, int x, int y)
            {
            }

            public int StartedChallenge { get; private set; } = -1;

            public void StartChallenge(int scenarioIndex) => StartedChallenge = scenarioIndex;

            public string? ContinueChallenge() => null;

            public string? StartNewGamePlus(Simulation current, string cityName, IReadOnlyList<ScenarioRule> rules) => null;

            public string? RestoreArchive(string path) => null;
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

        private sealed class StillPointer : IPointerInput
        {
            public System.Numerics.Vector2 MousePosition => new System.Numerics.Vector2(640, 360);

            public System.Numerics.Vector2 MouseDelta => System.Numerics.Vector2.Zero;

            public bool IsLeftDown => false;

            public bool IsRightDown => false;

            public bool IsMiddleDown => false;

            public int ScrollDelta => 0;

            public bool WasLeftPressed => false;

            public bool WasLeftReleased => false;

            public bool WasRightPressed => false;

            public bool WasRightReleased => false;
        }

        private sealed class StillHost : IHudHost
        {
            public bool PhotoMode => false;

            public bool CaptureMode => false;

            public bool PointerOverUi => false;
        }

        private sealed class ScriptedKeyboard : IKeyboardInput
        {
            public GameKey? Pressed { get; set; }

            public bool IsDown(GameKey key) => false;

            public bool WasPressed(GameKey key) => Pressed == key;
        }
    }
}
