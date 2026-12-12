#nullable enable
using System.Collections;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.UI.Screens;
using CivDle.World;
using CivDle.World.Lighting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.App
{
    /// <summary>
    /// Kořen scény <c>Menu</c>: živé město za hlavním menu (MonoGame
    /// <c>MenuBackground</c> — <see cref="MenuTown"/> z logiky, kreslí ho
    /// <see cref="WorldPresenter"/>) a hlavní menu v UI.
    ///
    /// <para>Město roste samo, sklady se dorovnávají a kamera nad ním klidně
    /// krouží. Vlastní simulace — rozehraná hra se tu nenačítá.</para>
    /// </summary>
    public sealed class MenuScene : MonoBehaviour, IMenuSceneEntry
    {
        private readonly Camera2D _camera = new Camera2D();
        private readonly FixedStepLoop _loop = new FixedStepLoop(Simulation.TicksPerSecond);
        private MenuTown? _town;
        private WorldPresenter? _world;
        private LightingController? _lighting;
        private GameServices? _services;
        private Camera? _unityCamera;
        private bool _entered;

        public void Enter(GameServices services, string? status)
        {
            _entered = true;
            _services = services;
            _unityCamera = Camera.main;
            _town = new MenuTown(services.Content, MenuTown.RandomSeed(), new System.Random());
            services.Atlas.Sync();
            _world = new WorldPresenter(
                _town.Simulation, services.Sprites, services.Atlas, services.Materials, transform,
                services.Ui?.WorldLabels, services.Loc);
            if (_unityCamera != null)
            {
                _lighting = new LightingController(transform, _unityCamera);
            }

            _camera.SetViewport(Screen.width, Screen.height);
            _camera.CenterOn(_town.CameraTarget, MenuTown.Zoom);

            if (services.UiContext is { } ui)
            {
                ui.Screens.ReplaceAll(new MainMenuScreen(ui, status));

                // Úvod jen jednou za spuštění - menu už pod ním stojí a odkryje se.
                if (services.ShowSplash)
                {
                    services.ShowSplash = false;
                    ui.Screens.Push(new SplashScreen(ui));
                }
            }
        }

        private IEnumerator Start()
        {
            // Spuštěná rovnou (Play ve scéně Menu) si načte Boot — služby skládá jen kořen.
            yield return null;
            if (!_entered)
            {
                SceneManager.LoadScene("Boot");
            }
        }

        private void Update()
        {
            if (_town == null || _services == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _services.Music.SetContext(MusicCatalog.MenuContext);
            _town.Update(dt);
            int ticks = _loop.Advance(dt);
            for (int i = 0; i < ticks; i++)
            {
                _town.Simulation.Tick();
            }

            _services.UiContext?.Screens.Update(dt);
        }

        private void LateUpdate()
        {
            if (_town == null || _world == null || _unityCamera == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            _camera.SetViewport(Screen.width, Screen.height);
            _town.Follow(_camera, dt);
            CameraRig.Apply(_camera, _unityCamera);
            _world.Present(_town.Simulation, _camera, dt, _services?.Ui?.Scale ?? 1f);
            _lighting?.Present(_town.Simulation, _town.Simulation.Content, _town.Simulation.TimeOfDay01);
        }

        private void OnDestroy()
        {
            _lighting?.Dispose();
            _world?.Dispose();
        }
    }
}
