#nullable enable
using System.Collections;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Terrain;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.App
{
    /// <summary>
    /// Kořen herní scény (<c>Game</c>): převezme služby a simulaci, tiká ji
    /// a nechává svět promítnout do scény.
    ///
    /// <para><b>Stav F1:</b> terén po chuncích, kamera s provizorním ovládáním.
    /// Budovy, silnice a další synchronizátory <c>WorldPresenter</c> přibývají
    /// ve F2, HUD ve F3 (docs/unity/04-roadmapa.md).</para>
    ///
    /// <para>Spuštěná rovnou (Play ve scéně Game) si načte <c>Boot</c> — služby
    /// skládá jen kompoziční kořen.</para>
    /// </summary>
    public sealed class GameScene : MonoBehaviour, IGameSceneEntry
    {
        /// <summary>Vrstva řazení terénu (založí ji <c>ProjectSetup</c>).</summary>
        private const string GroundLayer = "Ground";

        private readonly Camera2D _camera = new Camera2D();
        private SimulationRunner? _runner;
        private TerrainChunkSync? _terrain;
        private Camera? _unityCamera;
        private bool _entered;

        public void Enter(GameServices services, GameLaunch launch)
        {
            _entered = true;
            var simulation = launch.Simulation;
            _runner = new SimulationRunner(simulation);
            _unityCamera = Camera.main;

            var terrainRoot = new GameObject("Terrain").transform;
            terrainRoot.SetParent(transform, worldPositionStays: false);
            _terrain = new TerrainChunkSync(simulation.Content.Biomes, simulation.Seed, terrainRoot, GroundLayer);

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
            DevCameraInput.Update(_camera, Time.unscaledDeltaTime);
            _camera.UpdateShake(Time.unscaledDeltaTime);
        }

        private void LateUpdate()
        {
            if (_runner == null || _terrain == null || _unityCamera == null)
            {
                return;
            }

            var simulation = _runner.Simulation;
            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
            _terrain.Present(
                simulation.Terrain,
                simulation.BiomeOverrideMap,
                simulation.TerrainRevision,
                SeasonGround.From(simulation.CurrentSeason),
                CameraRig.VisibleTiles(_camera));
        }

        /// <summary>
        /// Vyrenderuje svět do textury v <b>jejím</b> rozlišení — výřez se počítá
        /// pro rozměr textury, ne okna (fotky, testy; plné focení ve F7).
        /// Po vykreslení vrátí kameru oknu.
        /// </summary>
        public void RenderTo(RenderTexture target)
        {
            if (_runner == null || _terrain == null || _unityCamera == null)
            {
                return;
            }

            var simulation = _runner.Simulation;
            _camera.SetViewport(target.width, target.height);
            CameraRig.Apply(_camera, _unityCamera);
            _terrain.Present(
                simulation.Terrain, simulation.BiomeOverrideMap, simulation.TerrainRevision,
                SeasonGround.From(simulation.CurrentSeason), CameraRig.VisibleTiles(_camera));

            var previous = _unityCamera.targetTexture;
            _unityCamera.targetTexture = target;
            _unityCamera.Render();
            _unityCamera.targetTexture = previous;

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
        }

        private void OnDestroy() => _terrain?.Dispose();
    }
}
