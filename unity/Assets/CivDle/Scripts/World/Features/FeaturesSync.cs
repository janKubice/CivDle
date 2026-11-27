#nullable enable
using System;
using CivDle.Art;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Features
{
    /// <summary>
    /// Zvláštnosti mapy a mechaniky světů (docs/unity/04-roadmapa.md, F4 bod 7;
    /// svety-design.md 5.3 „mechanika je vidět") — kresba toho, co drží
    /// simulace:
    ///
    /// <list type="bullet">
    /// <item><description>stopa sítě na zemi (<see cref="NetworkGroundPainter"/>) —
    /// zelená poušť kolem vody, roztátý sníh kolem tepla;</description></item>
    /// <item><description>klády plující po řece (<see cref="RaftPainter"/>);</description></item>
    /// <item><description>přírodní jevy (<see cref="HazardPainter"/>) — kopečky
    /// písku a sněhu na zasypaných budovách, jinovatka, voda po okna, ztuhlá
    /// láva, úponky flóry, pás bouře s blesky — nad střechami;</description></item>
    /// <item><description>světy na zemi: oblačný oceán s palubou
    /// (<see cref="CloudSeaPainter"/>), flóra (<see cref="FloraPainter"/>),
    /// příliv (<see cref="TidePainter"/>), láva (<see cref="LavaPainter"/>);</description></item>
    /// <item><description>obrana — útočníci a zásahy (<see cref="FrontierPainter"/>);</description></item>
    /// <item><description>návštěva UFO (<see cref="UfoPainter"/>) — talíř nad
    /// vším, paprsek aditivně.</description></item>
    /// </list>
    ///
    /// <para>Simulaci jen čte. Čas pohupování běží herní rychlostí.</para>
    /// </summary>
    public sealed class FeaturesSync : IDisposable
    {
        /// <summary>Řazení stopy sítě ve vrstvě země — nad zpevněnou zemí (20), pod světy.</summary>
        public const int NetworkGroundOrder = 21;

        /// <summary>Řazení oblačného oceánu a paluby ve vrstvě země.</summary>
        public const int CloudSeaOrder = 22;

        /// <summary>Řazení flóry ve vrstvě země.</summary>
        public const int FloraOrder = 23;

        /// <summary>Řazení přílivu ve vrstvě země.</summary>
        public const int TideOrder = 24;

        /// <summary>Řazení lávy ve vrstvě země (nad stezkami, 25).</summary>
        public const int LavaOrder = 26;

        /// <summary>Svit lávy ve vrstvě světel (nad okny a lampami, aditivně).</summary>
        public const int LavaGlowOrder = 5;

        /// <summary>Řazení obrany ve vrstvě vzduchu — útočníci chodí po zemi jako lidé (12).</summary>
        public const int FrontierOrder = 13;

        /// <summary>Řazení klád ve vrstvě silnic — nad provozem, pod trhem.</summary>
        public const int RaftOrder = 52;

        /// <summary>Řazení jevů ve vrstvě vzduchu — nad lidmi, pod zvěří (bouře jde přes střechy).</summary>
        public const int HazardOrder = 14;

        /// <summary>Řazení paprsku UFO (aditivně) ve vrstvě vzduchu.</summary>
        public const int UfoBeamOrder = 59;

        /// <summary>Řazení talíře UFO — letí nad vším na mapě.</summary>
        public const int UfoOrder = 60;

        private readonly NetworkGroundPainter _networkGround;
        private readonly HazardPainter _hazards;
        private readonly ImmediateLayer _hazardLayer;
        private readonly CloudSeaPainter _cloudSea;
        private readonly FloraPainter _flora;
        private readonly TidePainter _tide;
        private readonly LavaPainter _lava;
        private readonly FrontierPainter _frontier;
        private readonly ImmediateLayer _cloudSeaLayer;
        private readonly ImmediateLayer _floraLayer;
        private readonly ImmediateLayer _tideLayer;
        private readonly ImmediateLayer _lavaLayer;
        private readonly ImmediateLayer _lavaGlowLayer;
        private readonly ImmediateLayer _frontierLayer;
        private readonly bool _hasNetworkGround;
        private readonly bool _hasLogSprite;
        private readonly ImmediateLayer _groundLayer;
        private readonly ImmediateLayer _raftLayer;
        private readonly ImmediateLayer _ufoLayer;
        private readonly ImmediateLayer _ufoBeamLayer;
        private float _time;

        public FeaturesSync(GameContent content, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _networkGround = new NetworkGroundPainter(content);
            _hasNetworkGround = _networkGround.HasAny;
            _hasLogSprite = sprites.Get("fx.log") != null;
            _hazards = new HazardPainter(content);
            _hazardLayer = new ImmediateLayer("Hazards", parent, SortingLayers.Air, HazardOrder, batch, materials);
            _cloudSea = new CloudSeaPainter(content);
            _flora = new FloraPainter(content);
            _tide = new TidePainter(content);
            _lava = new LavaPainter(content);
            _frontier = new FrontierPainter(content);
            _cloudSeaLayer = new ImmediateLayer("Cloud sea", parent, SortingLayers.Ground, CloudSeaOrder, batch, materials);
            _floraLayer = new ImmediateLayer("Flora", parent, SortingLayers.Ground, FloraOrder, batch, materials);
            _tideLayer = new ImmediateLayer("Tide", parent, SortingLayers.Ground, TideOrder, batch, materials);
            _lavaLayer = new ImmediateLayer("Lava", parent, SortingLayers.Ground, LavaOrder, batch, materials);

            // Svit lávy je světlo, ne povrch: aditivně nad nocí jako okna (noc by ho ztmavila).
            _lavaGlowLayer = new ImmediateLayer("Lava glow", parent, SortingLayers.Lights, LavaGlowOrder, batch, materials, additive: true);
            _frontierLayer = new ImmediateLayer("Frontier", parent, SortingLayers.Air, FrontierOrder, batch, materials);
            _groundLayer = new ImmediateLayer("Network ground", parent, SortingLayers.Ground, NetworkGroundOrder, batch, materials);
            _raftLayer = new ImmediateLayer("Rafts", parent, SortingLayers.Roads, RaftOrder, batch, materials);
            _ufoLayer = new ImmediateLayer("UFO", parent, SortingLayers.Air, UfoOrder, batch, materials);
            _ufoBeamLayer = new ImmediateLayer("UFO beam", parent, SortingLayers.Air, UfoBeamOrder, batch, materials, additive: true);
        }

        /// <summary>Kreslila se v posledním snímku stopa sítě? (Testy.)</summary>
        public bool NetworkGroundShown { get; private set; }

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

            NetworkGroundShown = false;
            if (_hasNetworkGround)
            {
                NetworkGroundShown = _networkGround.Paint(simulation, view, camera.Zoom, _groundLayer.Begin(center));
                _groundLayer.End();
            }

            if (!NetworkGroundShown)
            {
                _groundLayer.Hide();
            }

            if (_cloudSea.HasAny)
            {
                _cloudSea.Paint(simulation, view, camera.Zoom, camera.Position.X, camera.Position.Y, _time, _cloudSeaLayer.Begin(center));
            }

            Finish(_cloudSeaLayer, _cloudSea.HasAny);
            if (_flora.HasAny)
            {
                _flora.Paint(simulation, view, _time, _floraLayer.Begin(center));
            }

            Finish(_floraLayer, _flora.HasAny);
            if (_tide.HasAny)
            {
                _tide.Paint(simulation, view, _time, _tideLayer.Begin(center));
            }

            Finish(_tideLayer, _tide.HasAny);
            if (_lava.HasAny)
            {
                _lava.Paint(simulation, view, _time, _lavaLayer.Begin(center));
            }

            Finish(_lavaLayer, _lava.HasAny);
            if (_lava.HasAny)
            {
                _lava.PaintGlow(simulation, view, _time, _lavaGlowLayer.Begin(center));
            }

            Finish(_lavaGlowLayer, _lava.HasAny);
            bool frontier = simulation.FrontierDefense;
            if (frontier)
            {
                _frontier.Paint(simulation, view, camera.Zoom, _frontierLayer.Begin(center));
            }

            Finish(_frontierLayer, frontier);

            if (_hazards.HasAny)
            {
                _hazards.Paint(simulation, view, _time, _hazardLayer.Begin(center));
                _hazardLayer.End();
            }

            if (_hazardLayer.QuadCount == 0)
            {
                _hazardLayer.Hide();
            }

            if (simulation.Rafts.Count > 0 && RaftPainter.Paint(simulation, view, camera.Zoom, _hasLogSprite, _raftLayer.Begin(center)) > 0)
            {
                _raftLayer.End();
            }
            else
            {
                _raftLayer.End();
                _raftLayer.Hide();
            }

            if (simulation.IsUfoVisible)
            {
                // Vrstvy sdílejí jednu dávku, takže se plní po sobě: napřed talíř, pak paprsek.
                UfoPainter.Paint(simulation, _time, _ufoLayer.Begin(center), Discard.Instance);
                _ufoLayer.End();
                UfoPainter.Paint(simulation, _time, Discard.Instance, _ufoBeamLayer.Begin(center));
                _ufoBeamLayer.End();
            }
            else
            {
                _ufoLayer.Hide();
                _ufoBeamLayer.Hide();
            }
        }

        /// <summary>Uzavře vrstvu, která se kreslila; prázdnou nebo nekreslenou schová.</summary>
        private static void Finish(ImmediateLayer layer, bool begun)
        {
            if (begun)
            {
                layer.End();
            }

            if (!begun || layer.QuadCount == 0)
            {
                layer.Hide();
            }
        }

        /// <summary>Příjemce, který nic nekreslí — pro malíře, který plní dvě vrstvy naráz.</summary>
        private sealed class Discard : IQuadSink
        {
            public static readonly Discard Instance = new Discard();

            public void Fill(RectI rect, Rgba color)
            {
            }

            public void Sprite(string id, float x, float y, float width, float height, Rgba tint, bool flipX = false)
            {
            }

            public void SpriteRotated(
                string id, float positionX, float positionY, float width, float height,
                float originX, float originY, float rotation, Rgba tint, bool flipX = false)
            {
            }
        }

        public void Dispose()
        {
            _groundLayer.Dispose();
            _hazardLayer.Dispose();
            _cloudSeaLayer.Dispose();
            _floraLayer.Dispose();
            _tideLayer.Dispose();
            _lavaLayer.Dispose();
            _lavaGlowLayer.Dispose();
            _frontierLayer.Dispose();
            _raftLayer.Dispose();
            _ufoLayer.Dispose();
            _ufoBeamLayer.Dispose();
        }
    }
}
