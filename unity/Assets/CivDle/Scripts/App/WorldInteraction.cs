#nullable enable
using System;
using CivDle.Core.Sim;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.UI;
using CivDle.UI.Hud;
using CivDle.UI.Screens;
using CivDle.World;

namespace CivDle.App
{
    /// <summary>
    /// Vstup do světa během hry (převod vstupní části MonoGame
    /// <c>GameplayScreen.Update</c>): Escape (nástroj → menu → pauza),
    /// zkratky (překryvy, zpět, fotorežim, násobič stavby, panely), kamera
    /// a klik do mapy — nástroj si ho vezme, nebo projde na ruční sběr
    /// a rozkliknutí budovy.
    ///
    /// <para>Ovladač jde stejnou cestou (A = klik, B = Escape a pravé tlačítko,
    /// sticky a spouště kamera, Start pauza, Y stavební menu, levá spoušť
    /// kruhová nabídka). Efekty kliků (třísky, „+2", zvuky) spouští
    /// <c>JuiceEffects</c>; pravidla zůstávají v simulaci a v
    /// <see cref="MapTools"/>.</para>
    /// </summary>
    public sealed class WorldInteraction
    {
        private readonly GameServices _services;
        private readonly UiContext _ui;
        private readonly Simulation _simulation;
        private readonly Camera2D _camera;
        private readonly MapTools _tools;
        private readonly HudController _hud;
        private readonly HudScreens _screens;
        private readonly WorldPresenter _world;
        private readonly PrayerTargeting _prayer;
        private readonly CheatMode _cheats;
        private readonly Core.Galaxy.GalaxySession? _session;
        private readonly int _maxVisualHeight;
        private float _laserCooldown;

        public WorldInteraction(
            GameServices services, UiContext ui, Simulation simulation, Camera2D camera, MapTools tools,
            HudController hud, HudScreens screens, WorldPresenter world, PrayerTargeting prayer,
            CheatMode cheats, Core.Galaxy.GalaxySession? session)
        {
            _prayer = prayer;
            _cheats = cheats;
            _session = session;
            _services = services;
            _ui = ui;
            _simulation = simulation;
            _camera = camera;
            _tools = tools;
            _hud = hud;
            _screens = screens;
            _world = world;
            _maxVisualHeight = BuildingGeometry.MaxVisualHeight(simulation.Content);
        }

        /// <summary>Fotorežim (F11): HUD zmizí, okraje se rozostří (tilt-shift), hra běží dál.</summary>
        public bool PhotoMode { get; internal set; }

        /// <summary>Hráč chce sdílecí kartu (F12; <c>true</c> = se Shiftem, bez LOD). Kartu vyrobí scéna.</summary>
        public Action<bool>? ShareCardRequested { get; set; }

        /// <summary>F9: začít, nebo ukončit natáčení jízdy kamery (záběr a render drží scéna).</summary>
        public Action? VideoToggleRequested { get; set; }

        /// <summary>
        /// Klávesy nad hrou. Vrací <c>false</c>, když hráč otevřel obrazovku
        /// (pauzu, panel) — svět ten snímek dál vstup nedostane.
        /// </summary>
        public bool HandleKeys()
        {
            var keyboard = _services.Input;
            var keys = _services.Profile.Keys;
            if (_ui.IsTyping())
            {
                // Hledání v katalogu budov: klávesy patří poli; Escape katalog zavře.
                if (keyboard.WasPressed(GameKey.Escape))
                {
                    _hud.CloseTopmostMenu();
                }

                return true;
            }

            // Escape napřed zruší čekající modlitbu — hráč nesmí zůstat v pasti
            // s kurzorem, který dělá něco jiného, než čeká.
            if (keyboard.WasPressed(GameKey.Escape) && _prayer.Cancel())
            {
                _hud.Toasts.Add(_ui.Loc["faith.targetCancelled"], UiPalette.TextDim);
                return true;
            }

            if (keyboard.WasPressed(GameKey.Escape) && !_tools.CancelTopmost() && !_hud.CloseTopmostMenu())
            {
                _ui.Screens.Push(new PauseScreen(_ui));
                return false;
            }

            if (_screens.TryTogglePanel(keys, keyboard))
            {
                return false;
            }

            // Start otevře pauzu, Y stavební menu — bez nich by ovladač uměl jen
            // chodit po mapě.
            if (keyboard.WasPadPressed(PadButtons.Start))
            {
                _ui.Screens.Push(new PauseScreen(_ui));
                return false;
            }

            if (keyboard.WasPadPressed(PadButtons.Y))
            {
                _hud.ToggleBuildMenu();
            }

            // Skryté ladicí menu: nástroj pro vývoj a natáčení, v žádné nabídce na něj nevede tlačítko.
            if (keyboard.WasPressed(GameKey.D) && _services.Input.IsControlDown && _services.Input.IsShiftDown)
            {
                _ui.Screens.Push(new DebugScreen(_ui, _simulation, _camera, _cheats,
                    () => _world.Life.Golden.ScheduleSoon(0.5f), _session));
                return false;
            }

            if (keys.WasPressed(keyboard, GameAction.HideHud))
            {
                PhotoMode = !PhotoMode;
                _tools.Clear(); // s nástrojem v ruce by ve fotce zůstal duch budovy
            }

            // F12 vyfotí, co je na obrazovce; se Shiftem se scéna překreslí bez
            // LOD, tedy se vším, co je při daném oddálení schované.
            if (keys.WasPressed(keyboard, GameAction.ShareCard))
            {
                ShareCardRequested?.Invoke(_services.Input.IsShiftDown);
            }

            // F8: cheaty pro natáčení — nevyčerpatelné sklady a guvernér na plný
            // plyn, aby uprostřed záběru nedošla prkna a tempo se nepropadlo.
            // (Nástroje, ne obsah: pevné klávesy mimo přemapování, jako v MonoGame.)
            if (keyboard.WasPressed(GameKey.F8))
            {
                _cheats.ToggleAll();
                _hud.Toasts.Add(_ui.Loc[_cheats.Enabled ? "cheat.on" : "cheat.off"], _cheats.Enabled ? UiPalette.Warn : UiPalette.TextDim);
            }

            // F9: natáčení jízdy kamery — nahrává se jen pohyb, scéna se pak
            // vyrenderuje mimo reálný čas v plné kvalitě.
            if (keyboard.WasPressed(GameKey.F9))
            {
                VideoToggleRequested?.Invoke();
            }

            if (keys.WasPressed(keyboard, GameAction.Bottlenecks))
            {
                _hud.PressScreenButton(Logic.Ui.Hud.HudScreenButton.Bottlenecks);
            }

            if (keys.WasPressed(keyboard, GameAction.PowerOverlay) && Logic.Ui.Hud.OverlayNetworks.Count(_simulation.Content) > 0)
            {
                _hud.PressScreenButton(Logic.Ui.Hud.HudScreenButton.Network);
            }

            if (keys.WasPressed(keyboard, GameAction.SubseaOverlay) && _simulation.Subsea.IsEnabled)
            {
                _hud.PressScreenButton(Logic.Ui.Hud.HudScreenButton.Subsea);
            }

            // Ctrl+Z: samotné Z je moc blízko WASD.
            // Rychlost hry: mezerník pauza, 1/2/3 = 1×, 2×, 4× (panel rychlosti pod kartou města).
            if (keys.WasPressed(keyboard, GameAction.PauseGame))
            {
                _hud.TogglePause();
            }

            if (keys.WasPressed(keyboard, GameAction.SpeedNormal))
            {
                _hud.SetSpeedStep(1);
            }

            if (keys.WasPressed(keyboard, GameAction.SpeedFast))
            {
                _hud.SetSpeedStep(2);
            }

            if (keys.WasPressed(keyboard, GameAction.SpeedFastest))
            {
                _hud.SetSpeedStep(3);
            }

            if (keys.WasPressed(keyboard, GameAction.Undo) && _services.Input.IsControlDown)
            {
                Undo();
            }

            // Tab přepíná násobič hromadné stavby — ruka zůstává u WASD.
            if (keys.WasPressed(keyboard, GameAction.CycleBatch) && _tools.SelectedBuilding >= 0)
            {
                _tools.CycleBatchSize();
            }

            return true;
        }

        /// <summary>Kamera, nástroje a klik do mapy.</summary>
        /// <param name="cameraTaken">Kameru drží úvodní nálet — ovládání ji nepohne.</param>
        public void Update(float deltaTime, bool pointerOverUi, bool cameraTaken)
        {
            bool typing = _ui.IsTyping();

            // Držená levá spoušť = kruhová nabídka: levý stick vybírá položku,
            // takže kameru ani zoom (levá spoušť oddaluje) ten snímek nedostane.
            var pad = _services.Input.Pad;
            if (_hud.Radial.Update(pad))
            {
                pad = default;
            }

            if (!cameraTaken)
            {
                CameraControl.Update(_camera, _services.Profile.Keys, typing ? NoKeys.Instance : (IKeyboardInput)_services.Input,
                    _services.Input, deltaTime, pointerOverUi, pad);
            }

            // Modlitba čekající na cíl má přednost přede vším — hráč právě
            // ukazuje, kam má dopadnout. Nástroj nebo laser by klik spolkl
            // a modlitba by zmizela do prázdna.
            if (ResolvePendingPrayer(pointerOverUi))
            {
                return;
            }

            // Nástroj si vstup buď vezme (staví, maluje, přesouvá), nebo ho pustí dál na ruční sběr.
            if (!_tools.Update(pointerOverUi))
            {
                UpdateHarvest(deltaTime, pointerOverUi);
            }

            CollectCapturedTemplate();
        }

        /// <summary>
        /// Klik do mapy bez nástroje: skrýš, budova (detail), ruční sběr — s třískami
        /// a „+2" (<see cref="World.Effects.JuiceSync"/>). Držené tlačítko
        /// s odemčeným paprskem sbírá v rytmu a paprsek je vidět.
        /// </summary>
        private void UpdateHarvest(float deltaTime, bool pointerOverUi)
        {
            var input = _services.Input;
            if (_tools.SelectedBuilding >= 0 || pointerOverUi)
            {
                _laserCooldown = 0f;
                _world.Juice?.Effects.Laser.Clear();
                return;
            }

            var world = _camera.ScreenToWorld(input.MousePosition);
            int tileX = (int)MathF.Floor(world.X / BuildingGeometry.TileSize);
            int tileY = (int)MathF.Floor(world.Y / BuildingGeometry.TileSize);

            if (UpdateLaser(deltaTime, tileX, tileY))
            {
                return;
            }

            if (!input.WasLeftPressed)
            {
                return;
            }

            // Karavana, bubliny a zlatý úlovek mají přednost před budovou i těžbou —
            // je na nich vidět, že se na ně kliká, a hráč po nich kliká záměrně.
            var life = _world.Life;
            if (life.Caravans.TryEscort(world.X, world.Y))
            {
                _world.Juice?.Effects.OnEscort(life.Caravans.X, life.Caravans.Y, life.Caravans.Driver?.Name);
                return;
            }

            if (life.Bubbles.TryCollect(_simulation, world.X, world.Y, out int bubbleResource, out int bubbleAmount, out float bubbleX, out float bubbleY))
            {
                _world.Juice?.Effects.OnCollected(bubbleX, bubbleY, bubbleResource, bubbleAmount);
                return;
            }

            if (life.Golden.TryCollect(_simulation, world.X, world.Y, out int goldResource, out int goldAmount, out float goldX, out float goldY))
            {
                _world.Juice?.Effects.OnCollected(goldX, goldY, goldResource, goldAmount);
                return;
            }

            // Skrýš na mapě — klik ji vyzvedne.
            if (_simulation.TryClaimDiscovery(tileX, tileY, out int resource, out int amount))
            {
                if (_world.Juice is { } juice)
                {
                    juice.Effects.OnCollected((tileX + 0.5f) * BuildingGeometry.TileSize, (tileY + 0.5f) * BuildingGeometry.TileSize, resource, amount);
                }
                else
                {
                    _hud.Toasts.Add($"+{amount} {_ui.Loc[_simulation.Content.Resources[resource].NameKey]}", UiPalette.TextBright);
                }

                return;
            }

            // Anomálie je před budovou i městem: leží mimo zástavbu, takže si
            // s ničím nekonkuruje, a je to jediná věc na mapě, která na hráče čeká.
            if (_simulation.PointsOfInterest.TryPick(tileX, tileY, out var anomaly))
            {
                _ui.Screens.Push(new ExpeditionScreen(_ui, _simulation, anomaly));
                return;
            }

            // Klik na cizí město otevře jeho obrazovku. Je před budovou schválně:
            // město je celek, a když na něj hráč klikne, chce jednat s ním —
            // ne rozklikávat jeden jeho dům.
            if (_simulation.TryNpcCityAt(tileX, tileY, out var city))
            {
                _ui.Screens.Push(new CityScreen(_ui, _simulation, _camera, city));
                return;
            }

            // Klik na budovu ji rozklikne (detail, vylepšení, přesun, zboření).
            if (BuildingGeometry.TryPick(_simulation, _simulation.Content, tileX, tileY, _maxVisualHeight, out int building))
            {
                _ui.Screens.Push(new BuildingInfoScreen(_ui, _simulation, building, _tools.StartMove));
                return;
            }

            // Klik na obyvatele → myšlenka nad hlavou (svět reaguje na dotek).
            if (_world.Juice is { } pokeJuice && _world.Life.Agents.TryPoke(world.X, world.Y, BuildingGeometry.TileSize * 0.6f, out float personX, out float personY))
            {
                pokeJuice.Effects.OnCitizenPoked(personX, personY);
                return;
            }

            if (_simulation.TryHarvest(tileX, tileY, out int harvested, out int yield, out var outcome))
            {
                // Strom se po pár klicích skácí — anticipace a pak velký výbuch třísek.
                bool felled = _world.Props.Chops.RegisterChop(tileX, tileY);
                _world.Juice?.Effects.OnHarvest(_simulation, tileX, tileY, harvested, yield, outcome, felled);
            }
        }

        /// <summary>
        /// Nástroj šablon jen řekne „hráč dotáhl obdélník"; pojmenování
        /// a uložení do profilu je <see cref="TemplateCapture"/>.
        /// </summary>
        private void CollectCapturedTemplate()
        {
            var outcome = TemplateCapture.TryCollect(_tools, _simulation, _simulation.Content, _ui.Loc, _ui.Profile.Current, out string message, out var color);
            if (outcome == TemplateCapture.Outcome.None)
            {
                return;
            }

            if (outcome == TemplateCapture.Outcome.Saved)
            {
                _ui.Profile.Save();
            }

            _hud.Toasts.Add(message, color);
        }

        /// <summary>
        /// Vyřídí modlitbu čekající na cíl. Vrací <c>true</c>, když si vstup
        /// vzala — pak už ho nikdo jiný nedostane.
        /// </summary>
        private bool ResolvePendingPrayer(bool pointerOverUi)
        {
            if (!_prayer.IsActive)
            {
                return false;
            }

            var input = _services.Input;
            if (input.WasRightPressed)
            {
                _prayer.Cancel();
                _hud.Toasts.Add(_ui.Loc["faith.targetCancelled"], UiPalette.TextDim);
                return true;
            }

            if (pointerOverUi || !input.WasLeftPressed)
            {
                return true; // cíl se pořád vybírá — klik nikam jinam nepustíme
            }

            var world = _camera.ScreenToWorld(input.MousePosition);
            int tileX = (int)MathF.Floor(world.X / BuildingGeometry.TileSize);
            int tileY = (int)MathF.Floor(world.Y / BuildingGeometry.TileSize);
            string effect = _simulation.Content.Faith.Prayers[_prayer.PrayerIndex].Effect;
            var outcome = _prayer.Resolve(_simulation, tileX, tileY);
            if (PrayerTargeting.OutcomeToast(outcome, out string key, out var color))
            {
                _hud.Toasts.Add(_ui.Loc[key], color);
            }

            if (_world.Juice is { } juice)
            {
                float shake = juice.Effects.OnPrayer(_simulation, effect, outcome, world.X, world.Y);
                if (shake > 0f)
                {
                    _camera.Shake(shake);
                }
            }

            return true;
        }

        /// <summary>Orbitální paprsek: dokud hráč drží tlačítko, sbírá se pod kurzorem (a v poloměru z dat).</summary>
        private bool UpdateLaser(float deltaTime, int tileX, int tileY)
        {
            var input = _services.Input;
            var config = _simulation.Content.Gameplay.Laser;
            if (!_simulation.LaserUnlocked || !input.IsLeftDown || input.WasLeftPressed)
            {
                _laserCooldown = 0f;
                return false;
            }

            // Paprsek svítí, dokud hráč drží — sbírá se ale jen v rytmu z dat.
            _world.Juice?.Effects.AimLaser(tileX, tileY);
            _laserCooldown -= deltaTime;
            if (_laserCooldown > 0f)
            {
                return true;
            }

            _laserCooldown = (float)config.SecondsPerHarvest;
            int radius = config.RadiusTiles;
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (_simulation.TryHarvest(tileX + dx, tileY + dy, out int harvested, out int yield, out _))
                    {
                        _world.Props.Chops.RegisterChop(tileX + dx, tileY + dy);
                        _world.Juice?.Effects.OnLaserHit(tileX + dx, tileY + dy, harvested, yield);
                    }
                }
            }

            return true;
        }

        /// <summary>Vrátí poslední akci a řekne, jak to dopadlo — mlčení vypadá jako rozbitá hra.</summary>
        private void Undo()
        {
            var loc = _ui.Loc;
            switch (_simulation.TryUndo())
            {
                case UndoResult.Ok:
                    _hud.Toasts.Add(loc["undo.done"], UiPalette.TextBright);
                    _hud.RefreshBuildMenu();
                    break;
                case UndoResult.Empty:
                    _hud.Toasts.Add(loc["undo.empty"], UiPalette.Text);
                    break;
                case UndoResult.WorldChanged:
                    _hud.Toasts.Add(loc["undo.worldChanged"], UiPalette.Warn);
                    break;
                case UndoResult.NotEnoughResources:
                    _hud.Toasts.Add(loc["undo.tooPoor"], UiPalette.Warn);
                    break;
            }
        }

        /// <summary>Klávesnice, na které nic není stisknuté (kamera při psaní do pole).</summary>
        private sealed class NoKeys : IKeyboardInput
        {
            public static readonly NoKeys Instance = new NoKeys();

            public bool IsDown(GameKey key) => false;

            public bool WasPressed(GameKey key) => false;
        }
    }
}
