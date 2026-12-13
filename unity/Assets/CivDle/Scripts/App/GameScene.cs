#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.UI;
using CivDle.UI.Hud;
using CivDle.UI.Screens;
using CivDle.World;
using CivDle.World.Audio;
using CivDle.World.Interaction;
using CivDle.World.Lighting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.App
{
    /// <summary>
    /// Kořen herní scény (<c>Game</c>) — obdoba MonoGame <c>GameplayScreen</c>
    /// bez kreslení: převezme služby a simulaci, tiká ji podle rychlosti času,
    /// promítá svět, skládá HUD, nástroje, průvodce a vstup a stará se o to,
    /// co se kolem hry děje (oznámení, ředitel obsahu, autosave, profil).
    ///
    /// <para><b>Obrazovka nad hrou hru zastaví</b> — jako v MonoGame, kde
    /// tikala jen vrchní obrazovka: s otevřeným výzkumem nebo pauzou simulace
    /// stojí, svět se dál kreslí. Bez UI (PlayMode testy, focení) běží hra
    /// bez HUD a vstupu.</para>
    ///
    /// <para>Spuštěná rovnou (Play ve scéně Game) si načte <c>Boot</c> — služby
    /// skládá jen kompoziční kořen.</para>
    /// </summary>
    public sealed class GameScene : MonoBehaviour, IGameSceneEntry, IHudHost
    {
        /// <summary>Jak často se hra uloží sama — idle hru nesmí sežrat pád.</summary>
        public const float AutosaveIntervalSeconds = 120f;

        private readonly Camera2D _camera = new Camera2D();
        private readonly GameSpeed _speed = new GameSpeed();
        private bool _photoModeWithoutInput;
        private readonly Queue<Func<IUiScreen>> _pendingIntros = new Queue<Func<IUiScreen>>();
        private SimulationRunner? _runner;
        private WorldPresenter? _world;
        private InteractionSync? _interaction;
        private LightingController? _lighting;
        private GameServices? _services;
        private GameLaunch? _launch;
        private Camera? _unityCamera;
        private MapTools? _tools;
        private OnboardingGuide? _guide;
        private HudController? _hud;
        private HudScreens? _hudScreens;
        private WorldInteraction? _input;
        private ProfileSync? _profileSync;
        private GameNotifications? _notifications;
        private ContentDirector? _director;
        private IntroFlight? _intro;

        /// <summary>Natáčená jízda kamery (F9); <c>null</c>, když se nenatáčí.</summary>
        private Logic.Capture.CameraTake? _take;
        private double _takeTime;

        /// <summary>Nejkratší záběr, který má smysl renderovat.</summary>
        private const double MinTakeSeconds = 0.5;
        private GameSoundscape? _soundscape;

        /// <summary>Cheaty na natáčení (ladicí menu); vlastnost relace, ne savu.</summary>
        private readonly CheatMode _cheats = new CheatMode();

        /// <summary>Průlet nad město po otevření brány / sjednocení galaxie; pak závěrečná sekvence.</summary>
        private IntroFlight? _gateFlight;

        /// <summary>Konec, který průlet uvede: false = brána, true = epilog galaxie.</summary>
        private bool _galaxyEnding;
        private float _autosaveTimer = AutosaveIntervalSeconds;

        /// <summary>Jak často se přátelům na Steamu posílá, co hráč dělá (Rich Presence).</summary>
        private const float PresenceIntervalSeconds = 10f;

        private float _presenceTimer;
        private float _dayTimer;
        private float _time;
        private int _guideSelectedBuilding = -1;
        private bool _wasBlocked;
        private bool _entered;

        public void Enter(GameServices services, GameLaunch launch)
        {
            _entered = true;
            _services = services;
            _launch = launch;
            var simulation = launch.Simulation;
            var content = simulation.Content;
            _runner = new SimulationRunner(simulation);
            _unityCamera = Camera.main;

            // Kolonie má budovy, které knihovna kreslí z dat až při vstupu na svět.
            services.Sprites.EnsureContent(content);
            services.Atlas.Sync();
            _world = new WorldPresenter(
                simulation, services.Sprites, services.Atlas, services.Materials, transform,
                services.Ui?.WorldLabels, services.Loc);
            _soundscape = new GameSoundscape(services.Audio, simulation);
            if (_world.Juice is { } juice)
            {
                juice.Effects.Sounds = services.Audio;
            }

            _world.Life.Caravans.Friends = services.Friends; // karavany vozí kamarádi ze Steamu

            _interaction = new InteractionSync(content, services.Sprites, services.Atlas, services.Materials, transform);
            if (_unityCamera != null)
            {
                _lighting = new LightingController(transform, _unityCamera);
            }
            _tools = new MapTools(simulation, _camera, services.Input, content);
            _guide = new OnboardingGuide(content, simulation, services.Profile.Current);

            _camera.SetViewport(Screen.width, Screen.height);
            _camera.CenterOn(StartFocus(), zoom: 2.2f);

            if (services.UiContext is { } ui)
            {
                AttachHud(services, ui, launch);
            }

            services.Flow.Saving += OnSaving;
            services.OverlayChanged += OnOverlay;
            Debug.Log($"CivDle: hraje se {launch.Description} — {simulation.Buildings.Length} budov, {simulation.Population:0} obyvatel.");

            if (services.CommandLine.ShotPath != null)
            {
                StartCoroutine(DevShot.Take(services.CommandLine.ShotPath, services.CommandLine.ShotFrames));
            }
        }

        /// <summary>Promítnutí světa (testy).</summary>
        public WorldPresenter? World => _world;

        /// <summary>Logická kamera scény (testy).</summary>
        public Camera2D ViewCamera => _camera;

        /// <summary>HUD; <c>null</c> bez UI (testy, focení).</summary>
        public HudController? Hud => _hud;

        /// <summary>Simulace, kterou scéna hraje (testy cestování mezi světy); <c>null</c> před vstupem.</summary>
        public Simulation? Simulation => _runner?.Simulation;

        /// <summary>Nástroje mapy (testy).</summary>
        public MapTools? Tools => _tools;

        /// <summary>Rychlost času (testy).</summary>
        public GameSpeed Speed => _speed;

        /// <summary>Denní světlo a záře (testy, kontrolní snímky vzhledu).</summary>
        public LightingController? Lighting => _lighting;

        public bool PhotoMode => _input?.PhotoMode ?? _photoModeWithoutInput;

        /// <summary>
        /// Zapne nebo vypne fotorežim jako F11 (fotky, testy). Bez UI (testy,
        /// smoke) scéna ovládání nemá, tak si příznak drží sama.
        /// </summary>
        public void SetPhotoMode(bool on)
        {
            _photoModeWithoutInput = on;
            if (_input != null)
            {
                _input.PhotoMode = on;
            }
        }

        /// <summary>Hru řídí nástroj focení — bez zpráv, oslav a uvítacích oken.</summary>
        public bool CaptureMode => _services?.CaptureMode ?? false;

        public bool PointerOverUi => _services?.Ui?.IsPointerOverUi(_services.Input.MousePosition) ?? false;

        private void AttachHud(GameServices services, UiContext ui, GameLaunch launch)
        {
            var simulation = launch.Simulation;
            var hudContext = new HudContext(ui, simulation, _tools!, _camera, _world!.OverlayState, _speed, _guide!, services.Input, this, launch.Session);
            _hudScreens = new HudScreens(ui, simulation, _camera, SaveTimelapse, launch.Session, _soundscape?.Carillon);
            _hud = new HudController(hudContext, _hudScreens);
            _input = new WorldInteraction(services, ui, simulation, _camera, _tools!, _hud, _hudScreens, _world, hudContext.Prayer, _cheats, launch.Session)
            {
                ShareCardRequested = fullDetail => StartCoroutine(SaveShareCard(fullDetail)),
                VideoToggleRequested = ToggleTakeRecording,
            };
            _profileSync = new ProfileSync(ui, simulation, () => launch.Session, () => _world?.Life.Fauna.SeenSpecies);
            _profileSync.Begin();
            _notifications = new GameNotifications(hudContext, _hud, _profileSync);
            _notifications.EndingReached += StartGateFlight;
            _director = new ContentDirector(simulation.Content, simulation.Seed);

            // Offline postup je hotový (načítací obrazovka) — zaúčtovat a ukázat.
            if (launch.Offline is { } summary)
            {
                _profileSync.SyncAchievements();
                if (summary.Worthwhile)
                {
                    _pendingIntros.Enqueue(() => new OfflineSummaryScreen(ui, simulation.Content, summary));
                }
            }

            if (!services.CaptureMode && _profileSync.GrantDailyReward(DateTime.UtcNow) is { } daily)
            {
                _pendingIntros.Enqueue(() => new DailyRewardScreen(ui, simulation.Content, daily.Streak, daily.Reward));
            }

            // Nová hra začíná náletem k táboráku a větou „tohle bude tvoje město".
            if (simulation.TickCount == 0 && simulation.Buildings.Length == 0 && launch.Offline == null && !services.CommandLine.IsAutomated)
            {
                StartIntro(ui.Loc);
            }
        }

        private IEnumerator Start()
        {
            // Bootstrap předá služby hned po načtení scény; když do prvního
            // snímku nic nepřišlo, byl Play spuštěný rovnou ve scéně Game.
            yield return null;
            if (!_entered)
            {
                SceneManager.LoadScene("Boot");
            }
        }

        private void Update()
        {
            if (_runner == null || _services == null)
            {
                return;
            }

            // Cesta na jiný svět: tok hry už hraje jinou simulaci a tahle scéna
            // čeká, až ji nahradí nová. Netiká, neukládá a HUD nemíchá obsah
            // nového světa se starou simulací.
            if (_services.Flow.Current is { } current && !ReferenceEquals(current.Simulation, _runner.Simulation))
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _time += dt;
            var ui = _services.UiContext;
            var simulation = _runner.Simulation;
            _services.Music.SetContext(ui != null && ui.Screens.Contains<GalaxyScreen>()
                ? MusicCatalog.GalaxyContext
                : simulation.Content.World.Id);
            _launch?.Session?.Update();
            RefreshChallengeDay(dt);
            _profileSync?.AddPlayTime(dt);

            _autosaveTimer -= dt;
            if (_autosaveTimer <= 0f)
            {
                _autosaveTimer = AutosaveIntervalSeconds;
                _services.Flow.SaveNow();
            }

            // Co hráč dělá, pro přátele na Steamu — stačí jednou za pár sekund
            // (posílá se jen změna).
            _presenceTimer -= dt;
            if (_presenceTimer <= 0f)
            {
                _presenceTimer = PresenceIntervalSeconds;
                _services.ShowPresence(Core.Platform.RichPresence.Of(simulation));
            }

            // Uvítací okna (offline, denní odměna) po jednom na první snímky.
            if (ui != null && !ui.Screens.IsBlocking && _pendingIntros.Count > 0)
            {
                ui.Screens.Push(_pendingIntros.Dequeue()());
            }

            bool blocked = ui != null && ui.Screens.IsBlocking;
            if (blocked)
            {
                // Obrazovka nad hrou hru zastaví (MonoGame tikal jen vrchní obrazovku).
                // Zkratka panelu ho týmž písmenem zavře — jen když hráč nepíše do pole.
                bool toggled = !ui!.IsTyping() && _hudScreens != null
                    && _hudScreens.TryTogglePanel(_services.Profile.Keys, _services.Input);
                if (!toggled)
                {
                    ui.Screens.Update(dt);
                }

                _wasBlocked = true;
            }
            else
            {
                if (_wasBlocked)
                {
                    OnResumed();
                }

                bool active = _input?.HandleKeys() ?? true;
                bool cameraTaken = UpdateGateFlight(dt) || UpdateIntro(dt);
                if (active && !(ui?.Screens.IsBlocking ?? false))
                {
                    if (_input != null)
                    {
                        _input.Update(dt, PointerOverUi, cameraTaken);
                    }
                    else if (!cameraTaken)
                    {
                        CameraControl(dt);
                    }
                }

                _runner.Speed = _speed.IsPaused ? 0 : _speed.Multiplier;
                _runner.Advance(dt);
                RecordTake(_speed.IsPaused ? 0f : dt * (float)_speed.Multiplier);
                _cheats.Apply(simulation, _speed.IsPaused ? 0.0 : dt); // v pauze se nic nedosypává
                UpdateDirector(dt);
                UpdateGuide(dt);
            }

            ConsumeVisualEvents(simulation);
            CollectCaravan(simulation);
            _notifications?.Drain();
            _hud?.Update(dt);
            _camera.UpdateShake(dt);

            // Zvuk běží reálným časem i v pauze a nad dialogy — ukázku zvonohry
            // musí hráč slyšet, i když má otevřený notový editor.
            _soundscape?.Update(dt, simulation, _camera);
        }

        private void LateUpdate()
        {
            if (_runner == null || _unityCamera == null)
            {
                return;
            }

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
            PresentWorld(_camera, Time.unscaledDeltaTime);
        }

        /// <summary>Srovná svět s kamerou (jednou za snímek).</summary>
        private void PresentWorld(Camera2D camera, float deltaTime)
        {
            var simulation = _runner!.Simulation;
            // Svět běží rychlostí hry a při pauze stojí (MonoGame worldDt): mraky
            // a mlha plují jen s hrou, jinak by pauza nevypadala jako pauza.
            float worldDeltaTime = _speed.IsPaused ? 0f : deltaTime * (float)_speed.Multiplier;
            if (_world?.Labels is { } labels)
            {
                labels.Blocked.Clear();
                _hud?.CollectPanels(labels.Blocked); // jména nepůjdou pod panely HUD
            }

            if (_world != null)
            {
                // Ve fotorežimu patří na snímek svět, ne tma nad neprozkoumaným
                // (WorldOverlays.FogOfWar to slibovalo, ale nic ji nevypínalo).
                _world.OverlayState.FogOfWar = !PhotoMode;
                _world.OverlayState.Districts = !PhotoMode;
            }

            _world?.Present(simulation, camera, deltaTime, _services?.Ui?.Scale ?? 1f, worldDeltaTime);
            _lighting?.Present(simulation, simulation.Content, simulation.TimeOfDay01);

            // Ve fotorežimu se okraje rozostří: město se změní v model na stole.
            // Za hry by to překáželo — hráč se dívá po celé ploše.
            TiltShiftFeature.Active = PhotoMode ? TiltShiftOptions.Gentle : null;
            if (_interaction != null && _tools != null)
            {
                bool showGuide = _services?.UiContext != null && !PhotoMode;
                _interaction.Present(simulation, camera, _tools, showGuide ? _guide : null,
                    showPointer: !simulation.IsTutorialFinished,
                    calm: _services?.Settings.Current.ReduceMotion ?? false,
                    time: _time);
            }
        }

        /// <summary>
        /// Vyrenderuje svět do textury v <b>jejím</b> rozlišení — výřez se počítá
        /// pro rozměr textury, ne okna (testy, kontrolní snímky). Po vykreslení
        /// vrátí kameru oknu.
        /// </summary>
        public void RenderTo(RenderTexture target) => RenderTo(target, view: null, fullDetail: false, tiltShift: null);

        /// <summary>
        /// Vyrenderuje svět do textury vlastní kamerou (sdílecí karta, fotky do
        /// obchodu, video): stejný záběr jako hráčův, jen v pixelech textury.
        /// </summary>
        /// <param name="view">Kamera záběru (viewport = rozměr textury); <c>null</c> = hráčova kamera.</param>
        /// <param name="fullDetail">Bez LOD — se vším, co je při daném oddálení schované.</param>
        /// <param name="tiltShift">Rozostření okrajů (město jako model na stole); <c>null</c> = bez.</param>
        public void RenderTo(RenderTexture target, Camera2D? view, bool fullDetail, TiltShiftOptions? tiltShift)
        {
            if (_runner == null || _unityCamera == null)
            {
                return;
            }

            var camera = view ?? _camera;
            camera.SetViewport(target.width, target.height);

            // Snímek vlastní kamerou (karta) je svět po jednotlivcích i z výšky,
            // jako MonoGame WorldScene; hráčova kamera (fotky do obchodu) ne.
            using (view != null ? WorldLod.Individuals() : null)
            using (fullDetail ? DetailLevel.FullDetail() : null)
            {
                CameraRig.Apply(camera, _unityCamera);
                PresentWorld(camera, deltaTime: 0f);
                if (view != null)
                {
                    TiltShiftFeature.Active = tiltShift; // fotka si rozostření volí sama, ne podle fotorežimu
                    if (_interaction != null)
                    {
                        _interaction.Visible = false; // do fotky nepatří duch budovy ani šipka průvodce
                    }
                }

                // Nové SortingGroup Unity registruje až v herní smyčce — ruční render je musí obnovit sám.
                UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();

                var previous = _unityCamera.targetTexture;
                _unityCamera.targetTexture = target;
                _unityCamera.Render();
                _unityCamera.targetTexture = previous;
            }

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
            TiltShiftFeature.Active = PhotoMode ? TiltShiftOptions.Gentle : null;
            if (_interaction != null)
            {
                _interaction.Visible = true;
            }
        }

        /// <summary>Natáčí se právě jízda kamery (F9)?</summary>
        public bool IsRecordingTake => _take != null;

        /// <summary>Přidá do natáčené jízdy pozici kamery (herní čas — pauza stojí).</summary>
        private void RecordTake(float worldDeltaTime)
        {
            if (_take == null)
            {
                return;
            }

            _takeTime += worldDeltaTime;
            _take.Record(_takeTime, _camera.Position, _camera.Zoom);
        }

        /// <summary>
        /// F9: začne, nebo ukončí natáčení jízdy kamery (převod MonoGame
        /// <c>ToggleTakeRecording</c>). Při ukončení se svět <b>zkopíruje</b>
        /// a video se renderuje nad kopií — natočit si záběr nesmí znamenat
        /// posunout si rozehranou partii o délku videa.
        /// </summary>
        public void ToggleTakeRecording()
        {
            if (_services?.UiContext is not { } ui || _runner == null || _launch == null)
            {
                return;
            }

            var loc = _services.Loc;
            if (_take == null)
            {
                _take = new Logic.Capture.CameraTake();
                _takeTime = 0;
                SetPhotoMode(true); // do videa HUD nepatří
                _tools?.Clear();
                _hud?.Toasts.Add(loc["video.recording"], UiPalette.Warn);
                return;
            }

            var take = _take;
            _take = null;
            if (take.Duration < MinTakeSeconds)
            {
                _hud?.Toasts.Add(loc["video.tooShort"], UiPalette.TextDim);
                return;
            }

            try
            {
                var settings = _services.Settings.Current;
                var options = Logic.Capture.ShareCardOptions.For(
                    settings.CaptureResolution, withStrip: false, fullDetail: true, tiltShift: settings.CaptureTiltShift);
                string directory = System.IO.Path.Combine(_services.Saves.ShareDirectory, $"video-{DateTime.Now:yyyyMMdd-HHmmss}");
                var metadata = new Core.Save.SaveMetadata(_launch.Metadata.Seed, _launch.Metadata.SizeId, _launch.Metadata.PresetId, DateTime.UtcNow);
                var copy = VideoRender.Copy(_runner.Simulation, metadata);
                var render = new VideoRender(this, copy, take, options, directory, Screen.height);
                ui.Screens.Push(new UI.Capture.VideoRenderScreen(ui, render, OnVideoRendered));
            }
            catch (Exception error) when (error is System.IO.IOException || error is InvalidOperationException || error is UnauthorizedAccessException)
            {
                _hud?.Toasts.Add(loc.Format("video.failed", error.Message), UiPalette.Bad);
            }
        }

        /// <summary>
        /// Render doběhl: cesta a příkaz pro ffmpeg — bez nich by autor našel
        /// složku plnou PNG a nevěděl, co s nimi (kódovat video = přibalit kodek).
        /// </summary>
        private void OnVideoRendered(UI.Capture.IFrameJob job)
        {
            LastVideo = job.Directory;
            Debug.Log($"CivDle: video {job.DoneFrames} snímků v {job.Directory}\n{job.FfmpegCommand}");
            _hud?.Toasts.Add($"{job.DoneFrames} × PNG → {System.IO.Path.GetFileName(job.Directory)}", UiPalette.TextBright);
        }

        /// <summary>Složka posledního renderu videa (testy); <c>null</c>, dokud žádný není.</summary>
        public string? LastVideo { get; private set; }

        /// <summary>
        /// Druhý svět pro kopii simulace (render videa): stejné sprity
        /// a materiály jako hra, ale schovaný — kreslí se jen do textury
        /// (<see cref="RenderOther"/>). Uvolní ho volající.
        /// </summary>
        public WorldPresenter CreateOffscreenWorld(Simulation simulation, Localization? loc = null)
        {
            // S lokalizací i efekty (meteorit, blesk, ohňostroj) — bez popisků, ty patří k obrazovce.
            var world = new WorldPresenter(simulation, _services!.Sprites, _services.Atlas, _services.Materials, transform, labelLayer: null, loc: loc)
            {
                Visible = false,
            };
            return world;
        }

        /// <summary>
        /// Vykreslí jiný svět (kopii simulace) do textury: hráčův svět se na
        /// ten okamžik schová a světlo se nastaví podle kopie. Další snímek hry
        /// si svět i světlo vrátí sám.
        /// </summary>
        /// <param name="worldDeltaTime">Čas světa od minulého snímku videa (mraky, provoz, kouř).</param>
        public void RenderOther(
            WorldPresenter other, Simulation simulation, Camera2D view, RenderTexture target,
            TiltShiftOptions? tiltShift, float worldDeltaTime)
        {
            if (_unityCamera == null)
            {
                return;
            }

            view.SetViewport(target.width, target.height);
            CameraRig.Apply(view, _unityCamera);
            if (_world != null)
            {
                _world.Visible = false;
            }

            if (_interaction != null)
            {
                _interaction.Visible = false;
            }

            other.Visible = true;
            using var individuals = WorldLod.Individuals(); // video a trailer: jednotlivé budovy i z výšky
            other.Present(simulation, view, worldDeltaTime, 1f, worldDeltaTime);
            _lighting?.Present(simulation, simulation.Content, simulation.TimeOfDay01);
            TiltShiftFeature.Active = tiltShift;
            UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();

            var previous = _unityCamera.targetTexture;
            _unityCamera.targetTexture = target;
            _unityCamera.Render();
            _unityCamera.targetTexture = previous;

            other.Visible = false;
            if (_world != null)
            {
                _world.Visible = true;
            }

            if (_interaction != null)
            {
                _interaction.Visible = true;
            }

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
            TiltShiftFeature.Active = PhotoMode ? TiltShiftOptions.Gentle : null;
        }

        /// <summary>
        /// Sdílecí karta (F12) v rozlišení a s volbami z nastavení; výsledek
        /// ohlásí zpráva v HUD (bez cesty by obrázek vznikl tam, kde ho nikdo nenajde).
        /// </summary>
        public IEnumerator SaveShareCard(bool fullDetail)
        {
            if (_services == null || _runner == null)
            {
                yield break;
            }

            var settings = _services.Settings.Current;
            var options = Logic.Capture.ShareCardOptions.For(
                settings.CaptureResolution, settings.CaptureStrip, fullDetail, settings.CaptureTiltShift);
            var loc = _services.Loc;
            yield return ShareCardWriter.Save(this, _services.Ui, _runner.Simulation, loc, options, _services.Saves.ShareDirectory, (path, error) =>
            {
                LastShareCard = path;
                if (path != null)
                {
                    string text = loc.Format(fullDetail ? "share.savedFullDetail" : "share.saved", System.IO.Path.GetFileName(path));
                    _hud?.Toasts.Add($"{text} ({options.Width}×{options.Height})", UiPalette.TextBright);
                }
                else
                {
                    _hud?.Toasts.Add(loc.Format("share.failed", error?.Message ?? string.Empty), UiPalette.Bad);
                }
            });
        }

        /// <summary>
        /// Postaví kameru pro focení (nástroj <c>--capture</c>, převod MonoGame
        /// <c>FocusForCapture</c>): střed v pixelech světa a zoom i mimo hráčův
        /// rozsah — fotka aglomerace chce oddálit víc, než dovolí kolečko.
        /// </summary>
        public void FocusForCapture(System.Numerics.Vector2 world, float zoom)
        {
            _camera.SetViewport(Screen.width, Screen.height);
            _camera.CenterOn(world, zoom);
            _camera.SetCaptureZoom(zoom);
        }

        /// <summary>Cesta k poslední uložené kartě (testy); <c>null</c>, dokud žádná není.</summary>
        public string? LastShareCard { get; private set; }

        /// <summary>Kamera pro snímek: hráčův záběr přepočtený na rozměr a zoom snímku.</summary>
        public Camera2D CaptureCamera(Logic.Capture.ShareCardOptions options)
        {
            var camera = new Camera2D();
            camera.SetViewport(options.Width, options.SceneHeight);
            camera.Position = _camera.Position;
            camera.SetCaptureZoom(options.ZoomFor(_camera.Zoom, Screen.height));
            return camera;
        }

        private void OnDestroy()
        {
            if (_services != null)
            {
                _services.Flow.Saving -= OnSaving;
                _services.OverlayChanged -= OnOverlay;
            }

            TiltShiftFeature.Active = null;
            _soundscape?.Dispose();
            _hud?.Dispose();
            _lighting?.Dispose();
            _interaction?.Dispose();
            _world?.Dispose();
        }

        /// <summary>Uložení (autosave, ruční, zavření okna): napřed kronika do profilu.</summary>
        private void OnSaving() => _profileSync?.SyncChronicle();

        /// <summary>
        /// Steam overlay se otevřel: pauza, jako by hráč stiskl Escape — overlay
        /// je přes celou obrazovku a idle hra nemá běžet bez dozoru. Zavření
        /// overlaye pauzu nechá; hráč pokračuje sám, až se podívá na město.
        /// </summary>
        private void OnOverlay(bool active)
        {
            if (active && _services?.UiContext is { } ui && !ui.Screens.IsBlocking && _services.Flow.Current != null)
            {
                ui.Screens.Push(new PauseScreen(ui));
            }
        }

        /// <summary>
        /// Návrat z obrazovky nad hrou (výzkum, detail budovy, Vzestup): mohlo se
        /// odemknout nebo zresetovat — katalog a cíle se přestaví.
        /// </summary>
        private void OnResumed()
        {
            _wasBlocked = false;
            _services?.Input.Resync();
            _hud?.RefreshBuildMenu();
            _hud?.Objectives.MarkDirty();
        }

        /// <summary>Kamera bez UI (PlayMode testy): jen klávesnice a myš.</summary>
        private void CameraControl(float dt) =>
            Logic.Input.CameraControl.Update(_camera, _services!.Profile.Keys, _services.Input, _services.Input, dt, pointerOverUi: false, _services.Input.Pad);

        /// <summary>Kde začít: u první budovy, jinak na místě startu, které vybral průvodce.</summary>
        private System.Numerics.Vector2 StartFocus()
        {
            var simulation = _runner!.Simulation;
            var buildings = simulation.Buildings;
            float tile = BuildingGeometry.TileSize;
            if (buildings.Length > 0)
            {
                return new System.Numerics.Vector2((buildings[0].X + 0.5f) * tile, (buildings[0].Y + 0.5f) * tile);
            }

            var (x, y) = _guide!.StartTile;
            return new System.Numerics.Vector2((x + 0.5f) * tile, (y + 0.5f) * tile);
        }

        /// <summary>
        /// Brána je otevřená (nebo stojí Souhvězdí): kamera se oddálí nad celé
        /// město a pak začne závěrečná sekvence (endgame.md C2, svety-design.md
        /// 2.7). Průlet je jen obraz — simulace běží dál a nic se nemění.
        /// </summary>
        private void StartGateFlight(bool galaxy)
        {
            if (_launch == null || _services?.UiContext is not { } ui)
            {
                return;
            }

            _galaxyEnding = galaxy && _launch.Session is { IsOpen: true };
            var simulation = _launch.Simulation;
            var target = ProjectCenter(simulation, galaxy ? Core.Content.ProjectRule.GalaxyUnited : Core.Content.ProjectRule.GateOpened)
                ?? _camera.Position;
            _gateFlight = new IntroFlight(target, _camera.Position - target, fromZoom: _camera.Zoom, toZoom: 0.3f, seconds: 6f);
            string banner = galaxy ? "ending.galaxy.flight" : "ending.gate";
            _hud?.Banner.Show(ui.Loc[banner + ".title"], ui.Loc[banner + ".subtitle"], UiPalette.Accent, seconds: 6f);
        }

        /// <summary>Posune průlet; po doletu otevře závěrečnou sekvenci. Vrací, jestli kameru drží.</summary>
        private bool UpdateGateFlight(float dt)
        {
            if (_gateFlight == null || _launch == null || _services?.UiContext is not { } ui)
            {
                return false;
            }

            _gateFlight.Update(dt);
            _camera.CenterOn(_gateFlight.Position, _gateFlight.Zoom);
            if (!_gateFlight.IsDone)
            {
                return true;
            }

            _gateFlight = null;
            OpenEnding(ui, _launch);
            return true;
        }

        /// <summary>
        /// Závěrečná sekvence po doletu. Zvlášť kvůli lambdě: zachycené proměnné
        /// v <see cref="UpdateGateFlight"/> by překladač zakládal při každém
        /// volání (každý snímek), i když průlet neběží.
        /// </summary>
        private void OpenEnding(UiContext ui, GameLaunch launch)
        {
            var simulation = launch.Simulation;
            ui.Screens.Push(_galaxyEnding
                ? new EndingScreen(ui, simulation, replay: false, newGamePlus: null, galaxy: launch.Session)
                : new EndingScreen(ui, simulation, replay: false, newGamePlus: () => ui.Screens.Push(new NewGamePlusScreen(ui, simulation))));
        }

        /// <summary>Střed dokončeného projektu s daným efektem (brána, Souhvězdí); <c>null</c> = nestojí.</summary>
        private static System.Numerics.Vector2? ProjectCenter(Simulation simulation, string effect)
        {
            var buildings = simulation.Buildings;
            float tile = BuildingGeometry.TileSize;
            for (int i = 0; i < buildings.Length; i++)
            {
                var def = simulation.Content.Buildings[buildings[i].DefIndex];
                if (buildings[i].IsComplete && def.ProjectOrNull?.OnComplete == effect)
                {
                    return new System.Numerics.Vector2((buildings[i].X + def.FootprintWidth / 2f) * tile, (buildings[i].Y + def.FootprintHeight / 2f) * tile);
                }
            }

            return null;
        }

        /// <summary>Nálet kamery z výšky k táboráku a uvítací věta.</summary>
        private void StartIntro(Localization loc)
        {
            var target = StartFocus();
            float tile = BuildingGeometry.TileSize;
            _intro = new IntroFlight(target, new System.Numerics.Vector2(-18f * tile, 14f * tile), fromZoom: 0.7f, toZoom: 2.2f, seconds: 3.2f);
            _camera.CenterOn(_intro.Position, _intro.Zoom);
            _hud?.Banner.Show(loc["onboarding.welcome.title"], loc["onboarding.welcome.subtitle"], UiPalette.Accent, seconds: 6f);
        }

        /// <summary>Posune nálet; kdo sáhne na myš nebo klávesnici, převezme kameru hned. Vrací, jestli kameru drží.</summary>
        private bool UpdateIntro(float dt)
        {
            if (_intro == null || _services == null)
            {
                return false;
            }

            var input = _services.Input;
            if (input.WasLeftPressed || input.IsRightDown || input.IsMiddleDown || input.ScrollDelta != 0 || input.AnyKeyPressed)
            {
                _intro.Finish();
            }
            else
            {
                _intro.Update(dt);
            }

            _camera.CenterOn(_intro.Position, _intro.Zoom);
            if (_intro.IsDone)
            {
                _intro = null;
            }

            return true;
        }

        /// <summary>Ředitel obsahu: jestli je zrovna na řadě událost nebo rada.</summary>
        private void UpdateDirector(float dt)
        {
            if (_director == null || _services?.UiContext is not { } ui)
            {
                return;
            }

            var decision = _director.Advance(_runner!.Simulation, dt);
            switch (decision.Cue)
            {
                case DirectorCue.Event when decision.EventIndex >= 0:
                    ui.Screens.Push(new EventScreen(ui, _runner.Simulation, decision.EventIndex));
                    break;

                case DirectorCue.Hint:
                    _hud?.Toasts.Add(ui.Loc[decision.HintKey], UiPalette.TextBright);
                    break;
            }
        }

        /// <summary>Průvodce: krok (výběr budovy), velké okamžiky.</summary>
        private void UpdateGuide(float dt)
        {
            var simulation = _runner!.Simulation;
            if (_guide == null || _hud == null || simulation.IsTutorialFinished)
            {
                return;
            }

            _guide.Update(dt, DayNightCycle.NightFactor(simulation.TimeOfDay01));
            if (_guide.TryTakeStepChange(out var step))
            {
                OnGuideStep(step);
            }

            if (!_hud.Banner.IsShowing && _guide.TryTakeMoment(out var moment))
            {
                ShowMoment(moment);
            }
        }

        /// <summary>Nový krok průvodce: chce-li stavbu, budova se rovnou vybere — hráč jen klikne na vyznačené místo.</summary>
        private void OnGuideStep(TutorialStepDef step)
        {
            // Budovu, kterou vybral průvodce, po sobě i uklidí — jinak by další klik na strom stavěl.
            if (_guideSelectedBuilding >= 0 && _tools!.SelectedBuilding == _guideSelectedBuilding)
            {
                _tools.ToggleBuilding(_guideSelectedBuilding);
                _hud!.SetBuildMenuOpen(false);
            }

            _guideSelectedBuilding = -1;
            if (step.Focus.Kind == FocusKind.Build)
            {
                _hud!.Focus(step.Focus);
                _guideSelectedBuilding = _tools!.SelectedBuilding == step.Focus.BuildingIndex ? step.Focus.BuildingIndex : -1;
            }
        }

        /// <summary>Velký okamžik: nápis přes obrazovku, cinknutí a u prvního samostatného díla ohňostroj.</summary>
        private void ShowMoment(OnboardingMoment moment)
        {
            var loc = _services!.Loc;
            var banner = _hud!.Banner;
            switch (moment)
            {
                case OnboardingMoment.WorksAlone:
                    int resource = _guide!.WorksAloneResource;
                    string subtitle = resource >= 0
                        ? loc.Format("onboarding.worksAlone.subtitle", loc[_runner!.Simulation.Content.Resources[resource].NameKey])
                        : loc["onboarding.worksAlone.subtitleAny"];
                    banner.Show(loc["onboarding.worksAlone.title"], subtitle, UiPalette.Good, seconds: 6.5f);
                    var focus = StartFocus();
                    _world?.Juice?.Effects.Fireworks.Burst(focus.X, focus.Y, HashCode.Combine(_runner!.Simulation.TickCount, resource));
                    break;

                case OnboardingMoment.FirstNight:
                    banner.Show(loc["onboarding.firstNight.title"], loc["onboarding.firstNight.subtitle"], UiPalette.Accent, seconds: 6f);
                    break;

                default:
                    banner.Show(loc["onboarding.safeToClose.title"], loc["onboarding.safeToClose.subtitle"], UiPalette.TextBright, seconds: 7f);
                    break;
            }

            _services.Audio.PlayChime();
            _services.Profile.Save(); // viděný okamžik se nemá vrátit, ani když hra spadne
        }

        /// <summary>
        /// Fronta vizuálních událostí simulace: první výroba bez kliku je háček
        /// úvodu (průvodce si ji vezme odtud). Frontu jinak vybírá pulz města —
        /// ten přijde s F4, do té doby se tady vyprazdňuje.
        /// </summary>
        private void ConsumeVisualEvents(Simulation simulation)
        {
            // Prach nových staveb — ruční i guvernérových (pozná se růstem počtu budov).
            if (_world?.Juice is { } juice)
            {
                // Ve focení bez efektů: snímek vzniká hned po hromadné dostavbě
                // vypěstovaného města a z desítek „lupnutí" naráz by byl ohňostroj.
                juice.Effects.Enabled = !(_services?.Settings.Current.ReduceMotion ?? false) && !CaptureMode;
                juice.Effects.OnBuildingsChanged(simulation);
            }

            var queue = simulation.VisualEvents;
            if (queue.Count == 0)
            {
                return;
            }

            _world?.Juice?.Effects.OnVisualEvents(queue);

            if (!simulation.IsTutorialFinished && _guide != null)
            {
                for (int i = 0; i < queue.Count; i++)
                {
                    if (queue[i].Kind == VisualEventKind.Produced && queue[i].ResourceIndex >= 0)
                    {
                        _guide.OnProduced(queue[i].ResourceIndex);
                    }
                }
            }

            queue.Clear();
        }

        /// <summary>
        /// Karavana dojela: výplatu a vztah s městem zapíše simulace, scéna ukáže
        /// výsledek a na návsi otevře trh (MonoGame <c>UpdateCaravan</c>).
        /// </summary>
        private void CollectCaravan(Simulation simulation)
        {
            if (_world?.Life is not { } life
                || !life.Caravans.TryCollectArrival(simulation, out int resource, out int amount, out long cityKey))
            {
                return;
            }

            int paid = simulation.CompleteCaravan(cityKey, resource, amount);
            _world.Juice?.Effects.OnCollected(life.Caravans.X, life.Caravans.Y, resource, paid);
            life.Market.Open(life.Caravans.TileX, life.Caravans.TileY);
        }

        /// <summary>Den pro denní výzvy (simulace si na hodiny nesahá, datum je vstup).</summary>
        private void RefreshChallengeDay(float dt)
        {
            _dayTimer -= dt;
            if (_dayTimer > 0f)
            {
                return;
            }

            _dayTimer = 1f;
            _runner!.Simulation.SetChallengeDay(DailyReward.TodayKey(DateTime.UtcNow));
        }

        /// <summary>Časosběr běhu do sbírky před Vzestupem (Vzestup ho smaže).</summary>
        private void SaveTimelapse()
        {
            if (_runner == null || _services == null || _launch == null)
            {
                return;
            }

            var simulation = _runner.Simulation;
            simulation.CaptureHistoryNow();
            _services.Saves.Timelapses.TrySave(simulation.History, simulation.Seed, _launch.Metadata.SizeId, _launch.Metadata.PresetId);
        }
    }
}
