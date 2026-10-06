#nullable enable
using System.Collections;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using CivDle.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.App
{
    /// <summary>
    /// Kořen herní scény (<c>Game</c>): převezme služby a simulaci, tiká ji
    /// a nechává svět promítnout do scény.
    ///
    /// <para>Svět promítá <see cref="WorldPresenter"/> (terén, zem, silnice,
    /// budovy, překryvy, pohled z výšky); kamera má zatím provizorní ovládání,
    /// HUD a nástroje přijdou ve F3 (docs/unity/04-roadmapa.md).</para>
    ///
    /// <para>Spuštěná rovnou (Play ve scéně Game) si načte <c>Boot</c> — služby
    /// skládá jen kompoziční kořen.</para>
    /// </summary>
    public sealed class GameScene : MonoBehaviour, IGameSceneEntry
    {
        private readonly Camera2D _camera = new Camera2D();
        private SimulationRunner? _runner;
        private WorldPresenter? _world;
        private GameServices? _services;
        private Camera? _unityCamera;
        private bool _entered;

        public void Enter(GameServices services, GameLaunch launch)
        {
            _entered = true;
            var simulation = launch.Simulation;
            _runner = new SimulationRunner(simulation);
            _unityCamera = Camera.main;

            // Kolonie má budovy, které knihovna kreslí z dat až při vstupu na svět.
            services.Sprites.EnsureContent(simulation.Content);
            services.Atlas.Sync();
            _services = services;
            _world = new WorldPresenter(
                simulation, services.Sprites, services.Atlas, services.Materials, transform,
                services.Ui?.WorldLabels, services.Loc);

            // Pohled na město (u nové hry na místo startu), přiblížení jako MonoGame verze.
            _camera.SetViewport(Screen.width, Screen.height);
            _camera.CenterOn(
                new System.Numerics.Vector2(
                    (simulation.CityCenterX + 0.5f) * TileSpace.PixelsPerTile,
                    (simulation.CityCenterY + 0.5f) * TileSpace.PixelsPerTile),
                zoom: 1.6f);

            Debug.Log($"CivDle: hraje se {launch.Description} — {simulation.Buildings.Length} budov, {simulation.Population:0} obyvatel.");

            if (services.CommandLine.ShotPath != null)
            {
                StartCoroutine(DevShot.Take(services.CommandLine.ShotPath, services.CommandLine.ShotFrames));
            }
        }

        private IEnumerator Start()
        {
            // Bootstrap předá služby hned po načtení scény; když do prvního
            // snímku nic nepřišlo, byl Play spuštěný rovnou ve scéně Game —
            // služby skládá jen Boot.
            yield return null;
            if (!_entered)
            {
                SceneManager.LoadScene("Boot");
            }
        }

        private void Update()
        {
            if (_runner == null)
            {
                return;
            }

            _runner.Advance(Time.unscaledDeltaTime);
            if (_services != null)
            {
                bool overUi = _services.Ui?.IsPointerOverUi(_services.Input.MousePosition) ?? false;
                CameraControl.Update(_camera, _services.Profile.Keys, _services.Input, _services.Input, Time.unscaledDeltaTime, overUi);
            }
            _camera.UpdateShake(Time.unscaledDeltaTime);
        }

        private void LateUpdate()
        {
            if (_runner == null || _unityCamera == null)
            {
                return;
            }

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
            PresentWorld(Time.unscaledDeltaTime);
        }

        /// <summary>Srovná svět s kamerou (jednou za snímek).</summary>
        private void PresentWorld(float deltaTime) =>
            _world?.Present(_runner!.Simulation, _camera, deltaTime, _services?.Ui?.Scale ?? 1f);

        /// <summary>
        /// Vyrenderuje svět do textury v <b>jejím</b> rozlišení — výřez se počítá
        /// pro rozměr textury, ne okna (fotky, testy; plné focení ve F7).
        /// Po vykreslení vrátí kameru oknu.
        /// </summary>
        public void RenderTo(RenderTexture target)
        {
            if (_runner == null || _unityCamera == null)
            {
                return;
            }

            _camera.SetViewport(target.width, target.height);
            CameraRig.Apply(_camera, _unityCamera);
            PresentWorld(deltaTime: 0f);

            // Pohledy, které vznikly právě teď (fotka je větší než okno), mají
            // nové SortingGroup — ty Unity registruje až v herní smyčce před
            // vykreslením. Bez tohohle by se ruční render bez nich obešel.
            UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();

            var previous = _unityCamera.targetTexture;
            _unityCamera.targetTexture = target;
            _unityCamera.Render();
            _unityCamera.targetTexture = previous;

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
        }

        /// <summary>Promítnutí světa (testy, ovládání ve F3).</summary>
        public WorldPresenter? World => _world;

        /// <summary>Logická kamera scény (testy, ovládání ve F3).</summary>
        public Camera2D ViewCamera => _camera;

        private void OnDestroy() => _world?.Dispose();
    }
}
