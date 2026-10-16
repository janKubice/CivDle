#nullable enable
using System;
using CivDle.Art;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Life
{
    /// <summary>
    /// Ambientní život města (docs/unity/04-roadmapa.md, F4 bod 6) — co se
    /// hýbe, i když hráč nic nedělá. Mozky jsou v <c>CivDle.Logic.Life</c>
    /// (bez enginu, testované), kresba v Art, tady jen vrstvy:
    ///
    /// <list type="bullet">
    /// <item><description>vyšlapané stezky (<see cref="WornPathPainter"/>) na zemi;</description></item>
    /// <item><description>provoz na silnicích (<see cref="Traffic"/>) — ve
    /// vrstvě silnic, takže auto zajede za dům;</description></item>
    /// <item><description>lidé (<see cref="Agents"/>) — pochůzky podle denní
    /// doby, postávání, rybáři, loďky, vozíky; dav se sbíhá k události;</description></item>
    /// <item><description>kouř z komínů, chvění nad hutěmi a hejna ptáků
    /// (<see cref="AmbientLifePainter"/>) — bez stavu, nad střechami;</description></item>
    /// <item><description>zvěř ve stádech (<see cref="Fauna"/>) — plaší utíkají
    /// před lidmi a šelmami;</description></item>
    /// <item><description>balony, vzducholodě a letadla (<see cref="AirTraffic"/>)
    /// nad vším, se stínem na zemi;</description></item>
    /// <item><description>události: sběrné bubliny (<see cref="Bubbles"/>),
    /// zlatý úlovek (<see cref="GoldenSpawn"/>), karavana a trh po ní
    /// (<see cref="Caravans"/>, <see cref="Market"/>), slavnost s lampiony
    /// (<see cref="Festival"/>).</description></item>
    /// </list>
    ///
    /// <para>Čas běží herní rychlostí — v pauze město stojí (MonoGame
    /// <c>worldDt</c>). Simulaci jen čte: sebrání bubliny, úlovku a výplatu
    /// karavany zapisuje herní scéna (klik, příjezd), ne tahle vrstva.</para>
    /// </summary>
    public sealed class LifeSync : IDisposable
    {
        /// <summary>Řazení kouře a ptáků ve vrstvě vzduchu — nad střechami, pod třískami.</summary>
        public const int AmbientOrder = 10;

        /// <summary>Řazení lidí ve vrstvě vzduchu — nad kouřem, pod zvěří (jako v MonoGame nad zástavbou).</summary>
        public const int AgentOrder = 12;

        /// <summary>Řazení stezek ve vrstvě země — nad zpevněnou zemí, pod vším, co stojí.</summary>
        public const int WornPathOrder = 25;

        /// <summary>Řazení zvěře ve vrstvě vzduchu — nad lidmi.</summary>
        public const int FaunaOrder = 15;

        /// <summary>Řazení letadel ve vrstvě vzduchu — nad zvěří.</summary>
        public const int AirOrder = 20;

        /// <summary>Řazení provozu ve vrstvě silnic — nad silnicí, pod budovami.</summary>
        public const int TrafficOrder = 50;

        /// <summary>Řazení trhu a karavany ve vrstvě silnic — nad provozem, pod budovami.</summary>
        public const int TradeOrder = 55;

        /// <summary>Okraj výřezu kouře v pixelech světa (skupiny se překreslují po snímcích).</summary>
        private const int SmokeMarginPixels = 64;

        /// <summary>Řazení bublin a zlatého úlovku ve vrstvě vzduchu — nad zvěří, pod letadly.</summary>
        public const int CollectiblesOrder = 18;

        /// <summary>Řazení slavnosti (aditivní světýlka) ve vrstvě vzduchu.</summary>
        public const int FestivalOrder = 47;

        private readonly AmbientLifePainter _ambient;
        private readonly ImmediateLayer _ambientLayer;
        private readonly ImmediateLayer[] _smokeLayers;
        private readonly TrafficPainter _trafficPainter;
        private readonly ImmediateLayer _trafficLayer;
        private readonly AirTrafficPainter _airPainter;
        private readonly ImmediateLayer _airLayer;
        private readonly FaunaPainter _faunaPainter;
        private readonly ImmediateLayer _faunaLayer;
        private readonly AgentPainter _agentPainter;
        private readonly ImmediateLayer _agentLayer;
        private readonly ImmediateLayer _pathLayer;
        private readonly TownEventsPainter _eventsPainter;
        private readonly ImmediateLayer _tradeLayer;
        private readonly ImmediateLayer _collectiblesLayer;
        private readonly ImmediateLayer _festivalLayer;
        private float _time;
        private int _frame;
        private bool _smokeShown;

        public LifeSync(GameContent content, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials, long seed)
        {
            _ambient = new AmbientLifePainter(content);
            _ambientLayer = new ImmediateLayer("Birds", parent, SortingLayers.Air, AmbientOrder, batch, materials);
            _smokeLayers = new ImmediateLayer[AmbientLifePainter.SmokeGroups];
            for (int i = 0; i < _smokeLayers.Length; i++)
            {
                _smokeLayers[i] = new ImmediateLayer("Smoke " + i, parent, SortingLayers.Air, AmbientOrder, batch, materials);
            }
            Traffic = new Traffic(content, unchecked((int)seed ^ 0x7AFF1C));
            _trafficPainter = new TrafficPainter(content, sprites);
            _trafficLayer = new ImmediateLayer("Traffic", parent, SortingLayers.Roads, TrafficOrder, batch, materials);
            Air = new AirTraffic(content, unchecked((int)seed ^ 0xA1F));
            _airPainter = new AirTrafficPainter(content, sprites);
            _airLayer = new ImmediateLayer("Air traffic", parent, SortingLayers.Air, AirOrder, batch, materials);
            Fauna = new Fauna(content, unchecked((int)seed ^ 0xFA0A));
            _faunaPainter = new FaunaPainter(content, sprites);
            _faunaLayer = new ImmediateLayer("Fauna", parent, SortingLayers.Air, FaunaOrder, batch, materials);
            Agents = new Agents(content, unchecked((int)seed ^ 0xA6E));
            _agentPainter = new AgentPainter(sprites);
            _agentLayer = new ImmediateLayer("People", parent, SortingLayers.Air, AgentOrder, batch, materials);
            _pathLayer = new ImmediateLayer("Worn paths", parent, SortingLayers.Ground, WornPathOrder, batch, materials);

            // Plachá zvěř utíká před lidmi — oba mozky spolu mluví jen přes rozhraní.
            Fauna.People = Agents;

            Bubbles = new Bubbles(content, unchecked((int)seed ^ 0xB0B));
            Golden = new GoldenSpawn(content, unchecked((int)seed ^ 0x601D));
            Caravans = new Caravans(unchecked((int)seed ^ 0xCA7A));
            Festival = new Festival(unchecked((int)seed ^ 0xFE57));
            _eventsPainter = new TownEventsPainter(content, sprites);
            _tradeLayer = new ImmediateLayer("Caravan and market", parent, SortingLayers.Roads, TradeOrder, batch, materials);
            _collectiblesLayer = new ImmediateLayer("Bubbles and golden", parent, SortingLayers.Air, CollectiblesOrder, batch, materials);
            _festivalLayer = new ImmediateLayer("Festival", parent, SortingLayers.Air, FestivalOrder, batch, materials, additive: true);
        }

        /// <summary>Provoz na silnicích.</summary>
        public Traffic Traffic { get; }

        /// <summary>Letadla a balony.</summary>
        public AirTraffic Air { get; }

        /// <summary>Zvěř (i viděné druhy pro Muzeum světů).</summary>
        public Fauna Fauna { get; }

        /// <summary>Lidé ve městě (i vyšlapané stezky).</summary>
        public Agents Agents { get; }

        /// <summary>Sběrné bubliny nad výrobou.</summary>
        public Bubbles Bubbles { get; }

        /// <summary>Zlatý úlovek.</summary>
        public GoldenSpawn Golden { get; }

        /// <summary>Kupecká karavana.</summary>
        public Caravans Caravans { get; }

        /// <summary>Trh po karavaně.</summary>
        public Market Market { get; } = new Market();

        /// <summary>Slavnost — lampiony a girlandy.</summary>
        public Festival Festival { get; }

        /// <summary>Obdélníků kouře a ptáků, které jsou právě vidět (testy).</summary>
        public int AmbientQuads
        {
            get
            {
                int quads = _ambientLayer.QuadCount;
                for (int i = 0; i < _smokeLayers.Length; i++)
                {
                    quads += _smokeLayers[i].QuadCount;
                }

                return quads;
            }
        }

        /// <param name="worldDeltaTime">Herní čas od minula (0 při pauze).</param>
        public void Present(Simulation simulation, Camera2D camera, float worldDeltaTime)
        {
            _time += worldDeltaTime;
            var (min, max) = camera.VisibleWorldBounds();
            var view = new RectI(
                (int)Math.Floor(min.X), (int)Math.Floor(min.Y),
                (int)Math.Ceiling(max.X - min.X), (int)Math.Ceiling(max.Y - min.Y));
            var tiles = CameraRig.VisibleTiles(camera);
            var center = new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2);

            // Karavana jezdí jen po síti, kterou hráč smí stavět; lidé se chodí podívat na trh.
            if (simulation.IsFeatureUnlocked("roads"))
            {
                Caravans.Update(worldDeltaTime, simulation);
            }

            Market.Update(worldDeltaTime);
            Agents.Attraction = Market.DrawsCrowd ? Market.Position : null;

            Agents.Update(worldDeltaTime, simulation, camera.Zoom, min.X, min.Y, max.X, max.Y);
            if (Agents.Footfall.Count > 0 && WornPathPainter.Paint(Agents.Footfall, simulation, view, _pathLayer.Begin(center)) > 0)
            {
                _pathLayer.End();
            }
            else
            {
                _pathLayer.End();
                _pathLayer.Hide();
            }

            if (Agents.Count > 0)
            {
                _agentPainter.Paint(Agents, _agentLayer.Begin(center));
                _agentLayer.End();
            }
            else
            {
                _agentLayer.Hide();
            }

            Traffic.Update(worldDeltaTime, simulation, camera.Zoom, min.X, min.Y, max.X, max.Y);
            if (Traffic.Count > 0)
            {
                _trafficPainter.Paint(Traffic, DayNightCycle.NightFactor(simulation.TimeOfDay01), _trafficLayer.Begin(center));
                _trafficLayer.End();
            }
            else
            {
                _trafficLayer.Hide();
            }

            PresentAmbient(simulation, camera.Zoom, view, center);

            Fauna.Update(worldDeltaTime, simulation, camera.Zoom, min.X, min.Y, max.X, max.Y);
            if (Fauna.Count > 0)
            {
                _faunaPainter.Paint(Fauna, _faunaLayer.Begin(center));
                _faunaLayer.End();
            }
            else
            {
                _faunaLayer.Hide();
            }

            Air.Update(worldDeltaTime, simulation, camera.Zoom, min.X, min.Y, max.X, max.Y);
            if (Air.Count > 0)
            {
                _airPainter.Paint(Air, _airLayer.Begin(center));
                _airLayer.End();
            }
            else
            {
                _airLayer.Hide();
            }

            PresentEvents(simulation, camera.Zoom, worldDeltaTime, view, center, min.X, min.Y, max.X, max.Y);
        }

        /// <summary>
        /// Ptáci každý snímek; kouř po skupinách komínů, každý snímek jedna
        /// (<see cref="AmbientLifePainter.SmokeGroups"/>) — obláčky stojí na
        /// celých pixelech světa a pohnou se jen pár krát za sekundu, takže to
        /// nejde poznat, a kresba kouře nad tisíci domy stojí čtvrtinu. Po
        /// návratu z dálky se nakreslí všechny skupiny naráz, ať kouř
        /// nenaskakuje po čtvrtinách. Výřez kouře má okraj, aby při posunu
        /// kamery u kraje nechyběl.
        /// </summary>
        private void PresentAmbient(Simulation simulation, float zoom, RectI view, Vector2Int center)
        {
            _frame++;
            if (!AmbientLifePainter.IsVisible(zoom))
            {
                _ambientLayer.Hide();
                HideSmoke();
                return;
            }

            _ambient.PaintBirds(view, zoom, _time, _ambientLayer.Begin(center));
            _ambientLayer.End();
            if (_ambientLayer.QuadCount == 0)
            {
                _ambientLayer.Hide();
            }

            var smokeView = new RectI(view.X - SmokeMarginPixels, view.Y - SmokeMarginPixels,
                view.Width + 2 * SmokeMarginPixels, view.Height + 2 * SmokeMarginPixels);
            int groups = _smokeLayers.Length;
            int first = _smokeShown ? _frame % groups : 0;
            int count = _smokeShown ? 1 : groups;
            for (int i = 0; i < count; i++)
            {
                int group = (first + i) % groups;
                var layer = _smokeLayers[group];
                _ambient.PaintSmoke(simulation, smokeView, zoom, _time, group, layer.Begin(center));
                layer.End();
                if (layer.QuadCount == 0)
                {
                    layer.Hide();
                }
            }

            _smokeShown = true;
        }

        private void HideSmoke()
        {
            _smokeShown = false;
            for (int i = 0; i < _smokeLayers.Length; i++)
            {
                _smokeLayers[i].Hide();
            }
        }

        private void PresentEvents(
            Simulation simulation, float zoom, float worldDeltaTime, RectI view, Vector2Int center,
            float minX, float minY, float maxX, float maxY)
        {
            Bubbles.Update(worldDeltaTime, simulation);
            Golden.Update(worldDeltaTime, simulation, zoom, minX, minY, maxX, maxY);
            Festival.Update(worldDeltaTime, simulation, minX, maxX, maxY);

            if (Caravans.IsActive || Market.IsOpen)
            {
                _eventsPainter.PaintTrade(Caravans, Market, _tradeLayer.Begin(center));
                _tradeLayer.End();
            }
            else
            {
                _tradeLayer.Hide();
            }

            if (Bubbles.Count > 0 || Golden.IsActive)
            {
                _eventsPainter.PaintCollectibles(Bubbles, Golden, zoom, _collectiblesLayer.Begin(center));
                _collectiblesLayer.End();
                if (_collectiblesLayer.QuadCount == 0)
                {
                    _collectiblesLayer.Hide();
                }
            }
            else
            {
                _collectiblesLayer.Hide();
            }

            if (Festival.IsVisible)
            {
                FestivalPainter.Paint(Festival, simulation, view, _festivalLayer.Begin(center));
                _festivalLayer.End();
            }
            else
            {
                _festivalLayer.Hide();
            }
        }

        public void Dispose()
        {
            _ambientLayer.Dispose();
            for (int i = 0; i < _smokeLayers.Length; i++)
            {
                _smokeLayers[i].Dispose();
            }
            _trafficLayer.Dispose();
            _airLayer.Dispose();
            _faunaLayer.Dispose();
            _agentLayer.Dispose();
            _pathLayer.Dispose();
            _tradeLayer.Dispose();
            _collectiblesLayer.Dispose();
            _festivalLayer.Dispose();
        }
    }
}
