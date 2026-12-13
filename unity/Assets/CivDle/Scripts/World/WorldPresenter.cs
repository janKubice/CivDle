#nullable enable
using System;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using CivDle.World.Aggregate;
using CivDle.World.Buildings;
using CivDle.World.Effects;
using CivDle.World.Features;
using CivDle.World.Ground;
using CivDle.World.Labels;
using CivDle.World.Life;
using CivDle.World.Lighting;
using CivDle.World.Meshes;
using CivDle.World.Overlays;
using CivDle.World.Roads;
using CivDle.World.Sky;
using CivDle.World.Terrain;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.World
{
    /// <summary>
    /// Promítnutí jedné simulace do scény (docs/unity/02-architektura.md §7.2) —
    /// drží všechny synchronizátory světa a jednou za snímek je srovná
    /// s kamerou. Simulaci jen čte.
    ///
    /// <para><b>Úrovně pohledu</b> (MonoGame <c>GameplayScreen.Draw</c>):
    /// zblízka jednotlivci (budovy, stromy, silnice po dlaždicích, značky),
    /// pod <see cref="WorldLod.AggregateZoom"/> pohled z výšky (upečená
    /// hustota a síť silnic). Zem, překryvy a mlha se kreslí vždycky.</para>
    ///
    /// <para>Jeden presenter = jeden svět. Přepnutí světa (galaxie) staví nový
    /// — obsah, seed i terén se liší.</para>
    /// </summary>
    public sealed class WorldPresenter : IDisposable
    {
        private readonly Transform _root;
        private readonly QuadBatch _batch;
        private float _time;

        /// <param name="simulation">Simulace, kterou bude kreslit (obsah a seed světa).</param>
        /// <param name="sprites">Knihovna kresby (malíři z ní berou rozměry spritů).</param>
        /// <param name="atlas">Sprity v texturách (sdílené celou hrou).</param>
        /// <param name="materials">Materiály sítí (sdílené celou hrou).</param>
        /// <param name="parent">Rodič všech objektů světa ve scéně.</param>
        /// <param name="labelLayer">Vrstva UI pro popisky; <c>null</c> = bez popisků (testy bez UI).</param>
        /// <param name="loc">Texty popisků (s <paramref name="labelLayer"/>).</param>
        public WorldPresenter(
            Simulation simulation, SpriteCatalog sprites, RuntimeSpriteAtlas atlas, WorldMaterials materials, Transform parent,
            VisualElement? labelLayer = null, Localization? loc = null)
        {
            _root = new GameObject("World").transform;
            _root.SetParent(parent, worldPositionStays: false);
            _batch = new QuadBatch(atlas);
            var content = simulation.Content;

            Terrain = new TerrainChunkSync(content.Biomes, simulation.Seed, Child("Terrain"), SortingLayers.Ground);
            Ground = new GroundSync(content, simulation.Seed, sprites, Child("Ground"), _batch, materials);
            Props = new PropSync(content, sprites, Child("Props"), _batch, materials);
            Roads = new RoadSync(content, Child("Roads"), SortingLayers.Roads, _batch, materials);
            Buildings = new BuildingSync(content, atlas, Child("Buildings"), _batch, materials);
            Overlays = new OverlaySync(content, sprites, Child("Overlays"), _batch, materials);
            Aggregate = new AggregateViewSync(content, Child("Aggregate"), materials);
            NightLights = new NightLightsSync(content, sprites, Child("Night lights"), _batch, materials);
            Sky = new SkySync(content, simulation.Seed, Child("Sky"), _batch, materials);
            Water = new WaterShimmerSync(Child("Water"), _batch, materials);
            Life = new LifeSync(content, sprites, Child("Life"), _batch, materials, simulation.Seed);
            Features = new FeaturesSync(content, sprites, Child("Features"), _batch, materials);
            if (labelLayer != null && loc != null)
            {
                Labels = new LabelSync(content, loc, atlas, labelLayer);
            }

            if (loc != null)
            {
                Juice = new JuiceSync(content, loc, Child("Juice"), _batch, materials, labelLayer);
            }
        }

        /// <summary>Které překryvy hráč zapnul (nastavuje ovládání).</summary>
        public WorldOverlays OverlayState { get; } = new WorldOverlays();

        public TerrainChunkSync Terrain { get; }

        public GroundSync Ground { get; }

        public PropSync Props { get; }

        public RoadSync Roads { get; }

        public BuildingSync Buildings { get; }

        public OverlaySync Overlays { get; }

        public AggregateViewSync Aggregate { get; }

        /// <summary>Okna, zář a lampy v noci.</summary>
        public NightLightsSync NightLights { get; }

        /// <summary>Mraky, mlha, drobnosti ve vzduchu, záře a paprsky, papír z výšky.</summary>
        public SkySync Sky { get; }

        /// <summary>Třpyt na hladině.</summary>
        public WaterShimmerSync Water { get; }

        /// <summary>Ambientní život — provoz, kouř, ptáci, letadla (a s dalšími body F4 chodci a zvěř).</summary>
        public LifeSync Life { get; }

        /// <summary>Stopa sítí na zemi, klády na řece, UFO (a další mechaniky světů).</summary>
        public FeaturesSync Features { get; }

        /// <summary>Popisky světa; <c>null</c> bez vrstvy UI.</summary>
        public LabelSync? Labels { get; }

        /// <summary>Třísky, prach, pulz města a „+2"; <c>null</c> bez textů (testy bez UI).</summary>
        public JuiceSync? Juice { get; }

        /// <summary>Srovná svět s kamerou; volat jednou za snímek po posunu simulace.</summary>
        /// <param name="deltaTime">Skutečný čas od minula (animace běží i při pauze).</param>
        /// <param name="uiScale">Měřítko UI (pixely obrazovky na pixely panelu) pro popisky.</param>
        /// <param name="worldDeltaTime">
        /// Herní čas od minula (rychlost hry, 0 při pauze) pro to, co je součástí
        /// světa — mraky, mlha, poletující drobnosti. <c>null</c> = skutečný čas (menu).
        /// </param>
        public void Present(Simulation simulation, Camera2D camera, float deltaTime, float uiScale = 1f, float? worldDeltaTime = null)
        {
            _time += deltaTime;
            OverlayState.Advance(deltaTime);

            Terrain.Present(
                simulation.Terrain,
                simulation.BiomeOverrideMap,
                simulation.TerrainRevision,
                SeasonBlend.Of(simulation).Ground, // na začátku období se zem přelévá z předchozího
                CameraRig.VisibleTiles(camera));
            Ground.Present(simulation, camera, deltaTime);
            Overlays.Present(simulation, camera, OverlayState);
            Props.Present(simulation, camera, _time, deltaTime);
            Roads.Present(simulation, camera);
            Buildings.Present(simulation, camera, deltaTime);

            float night = DayNightCycle.NightFactor(simulation.TimeOfDay01);
            if (WorldLod.ShowsIndividuals(camera.Zoom))
            {
                Aggregate.Hide();
            }
            else
            {
                Aggregate.Present(simulation, camera, night);
            }

            NightLights.Present(simulation, camera, night, _time);
            Sky.Present(simulation, camera, worldDeltaTime ?? deltaTime);
            Water.Present(simulation, camera, worldDeltaTime ?? deltaTime);
            Life.Present(simulation, camera, worldDeltaTime ?? deltaTime);
            Features.Present(simulation, camera, worldDeltaTime ?? deltaTime);

            Labels?.Present(simulation, camera, uiScale);
            Juice?.Present(simulation, camera, worldDeltaTime ?? deltaTime, uiScale);
        }

        /// <summary>
        /// Svět vidět, nebo ne. Video se renderuje nad kopií simulace druhým
        /// světem — kamera kreslí všechno ve scéně, takže zatímco jeden svět
        /// kreslí do textury, druhý musí být schovaný.
        /// </summary>
        public bool Visible
        {
            get => _root.gameObject.activeSelf;
            set => _root.gameObject.SetActive(value);
        }

        public void Dispose()
        {
            Terrain.Dispose();
            Ground.Dispose();
            Props.Dispose();
            Roads.Dispose();
            Buildings.Dispose();
            Overlays.Dispose();
            Aggregate.Dispose();
            NightLights.Dispose();
            Sky.Dispose();
            Water.Dispose();
            Life.Dispose();
            Features.Dispose();
            Labels?.Dispose();
            Juice?.Dispose();
            UnityObjects.Release(_root.gameObject);
        }

        private Transform Child(string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(_root, worldPositionStays: false);
            return child;
        }
    }
}
