#nullable enable
using System.Collections;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Buildings;
using CivDle.World.Terrain;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CivDle.App
{
    /// <summary>
    /// Kořen herní scény (<c>Game</c>): převezme služby a simulaci, tiká ji
    /// a nechává svět promítnout do scény.
    ///
    /// <para><b>Stav F2:</b> terén po chuncích, budovy (hráčovy i cizích měst),
    /// kamera s provizorním ovládáním. Silnice a další synchronizátory přibývají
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
        private BuildingSync? _buildings;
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

            // Kolonie má budovy, které knihovna kreslí z dat až při vstupu na svět.
            services.Sprites.EnsureContent(simulation.Content);
            services.Atlas.Sync();
            var buildingRoot = new GameObject("Buildings").transform;
            buildingRoot.SetParent(transform, worldPositionStays: false);
            _buildings = new BuildingSync(simulation.Content, services.Atlas, buildingRoot);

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
            if (_runner == null || _unityCamera == null)
            {
                return;
            }

            _camera.SetViewport(Screen.width, Screen.height);
            CameraRig.Apply(_camera, _unityCamera);
            PresentWorld(Time.unscaledDeltaTime);
        }

        /// <summary>Srovná synchronizátory světa s kamerou (jednou za snímek).</summary>
        private void PresentWorld(float deltaTime)
        {
            var simulation = _runner!.Simulation;
            _terrain?.Present(
                simulation.Terrain,
                simulation.BiomeOverrideMap,
                simulation.TerrainRevision,
                SeasonGround.From(simulation.CurrentSeason),
                CameraRig.VisibleTiles(_camera));
            _buildings?.Present(simulation, _camera, deltaTime);
        }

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

        private void OnDestroy()
        {
            _terrain?.Dispose();
            _buildings?.Dispose();
        }
    }
}
