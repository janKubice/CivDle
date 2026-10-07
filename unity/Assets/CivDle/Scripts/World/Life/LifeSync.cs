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
    /// nad vším, se stínem na zemi.</description></item>
    /// </list>
    ///
    /// <para>Čas běží herní rychlostí — v pauze město stojí (MonoGame
    /// <c>worldDt</c>). Simulaci jen čte.</para>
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

        private readonly AmbientLifePainter _ambient;
        private readonly ImmediateLayer _ambientLayer;
        private readonly TrafficPainter _trafficPainter;
        private readonly ImmediateLayer _trafficLayer;
        private readonly AirTrafficPainter _airPainter;
        private readonly ImmediateLayer _airLayer;
        private readonly FaunaPainter _faunaPainter;
        private readonly ImmediateLayer _faunaLayer;
        private readonly AgentPainter _agentPainter;
        private readonly ImmediateLayer _agentLayer;
        private readonly ImmediateLayer _pathLayer;
        private float _time;

        public LifeSync(GameContent content, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials, long seed)
        {
            _ambient = new AmbientLifePainter(content);
            _ambientLayer = new ImmediateLayer("Smoke and birds", parent, SortingLayers.Air, AmbientOrder, batch, materials);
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
        }

        /// <summary>Provoz na silnicích.</summary>
        public Traffic Traffic { get; }

        /// <summary>Letadla a balony.</summary>
        public AirTraffic Air { get; }

        /// <summary>Zvěř (i viděné druhy pro Muzeum světů).</summary>
        public Fauna Fauna { get; }

        /// <summary>Lidé ve městě (i vyšlapané stezky).</summary>
        public Agents Agents { get; }

        /// <summary>Obdélníků kouře a ptáků v posledním snímku (testy).</summary>
        public int AmbientQuads => _ambientLayer.QuadCount;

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

            if (AmbientLifePainter.IsVisible(camera.Zoom))
            {
                _ambient.Paint(simulation, view, camera.Zoom, _time, _ambientLayer.Begin(center));
                _ambientLayer.End();
                if (_ambientLayer.QuadCount == 0)
                {
                    _ambientLayer.Hide();
                }
            }
            else
            {
                _ambientLayer.Hide();
            }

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
        }

        public void Dispose()
        {
            _ambientLayer.Dispose();
            _trafficLayer.Dispose();
            _airLayer.Dispose();
            _faunaLayer.Dispose();
            _agentLayer.Dispose();
            _pathLayer.Dispose();
        }
    }
}
