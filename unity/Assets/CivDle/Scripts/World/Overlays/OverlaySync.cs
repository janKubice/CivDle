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

namespace CivDle.World.Overlays
{
    /// <summary>
    /// Překryvy světa — informace o ploše a o tom, co stojí (převod MonoGame
    /// <c>ZoneRenderer</c>, <c>SubseaRenderer</c>, <c>PowerOverlayRenderer</c>,
    /// <c>DistrictRenderer</c>, <c>NpcCityRenderer</c>, <c>PollutionRenderer</c>,
    /// <c>StallOverlayRenderer</c>, <c>FogRenderer</c>).
    ///
    /// <para>Každý překryv je okamžitá vrstva (<see cref="ImmediateLayer"/>):
    /// mění se s přiblížením, prolnutím i simulací a obdélníků je málo.
    /// Pořadí jako v MonoGame: na zemi pod budovami zóny → podmoří → sítě →
    /// čtvrti → cizí města; nad městem znečištění → hrdla → mlha války.</para>
    /// </summary>
    public sealed class OverlaySync : IDisposable
    {
        private readonly ZonePainter _zones;
        private readonly DistrictPainter _districts;
        private readonly NpcCityPainter _npcCities;
        private readonly PollutionPainter _pollution;
        private readonly StallOverlayPainter _stalls;
        private readonly ImmediateLayer _zoneLayer;
        private readonly ImmediateLayer _subseaLayer;
        private readonly ImmediateLayer _networkLayer;
        private readonly ImmediateLayer _districtLayer;
        private readonly ImmediateLayer _npcLayer;
        private readonly ImmediateLayer _pollutionLayer;
        private readonly ImmediateLayer _stallLayer;
        private readonly ImmediateLayer _fogLayer;

        public OverlaySync(GameContent content, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _zones = new ZonePainter(content);
            _districts = new DistrictPainter(content, sprites);
            _npcCities = new NpcCityPainter(content);
            _pollution = new PollutionPainter(content);
            _stalls = new StallOverlayPainter(content);
            _zoneLayer = new ImmediateLayer("Zones", parent, SortingLayers.GroundOverlay, 0, batch, materials);
            _subseaLayer = new ImmediateLayer("Subsea", parent, SortingLayers.GroundOverlay, 10, batch, materials);
            _networkLayer = new ImmediateLayer("Network overlay", parent, SortingLayers.GroundOverlay, 20, batch, materials);
            _districtLayer = new ImmediateLayer("Districts", parent, SortingLayers.GroundOverlay, 30, batch, materials);
            _npcLayer = new ImmediateLayer("Foreign cities", parent, SortingLayers.GroundOverlay, 50, batch, materials);
            _pollutionLayer = new ImmediateLayer("Pollution", parent, SortingLayers.Overlay, 0, batch, materials);
            _stallLayer = new ImmediateLayer("Bottlenecks", parent, SortingLayers.Overlay, 10, batch, materials);
            _fogLayer = new ImmediateLayer("Fog of war", parent, SortingLayers.Overlay, 20, batch, materials);
        }

        public void Present(Simulation simulation, Camera2D camera, WorldOverlays overlays)
        {
            var tiles = CameraRig.VisibleTiles(camera);
            var center = new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2);
            var (min, max) = camera.VisibleWorldBounds();
            var view = new RectI(
                (int)Math.Floor(min.X), (int)Math.Floor(min.Y),
                (int)Math.Ceiling(max.X) - (int)Math.Floor(min.X), (int)Math.Ceiling(max.Y) - (int)Math.Floor(min.Y));

            if (simulation.Zones.Count > 0 || overlays.ZonePreviewType >= 0)
            {
                var sink = _zoneLayer.Begin(center);
                _zones.Paint(simulation, view, sink);
                var preview = overlays.ZonePreview;
                _zones.PaintPreview(overlays.ZonePreviewType, preview.X, preview.Y, preview.Width, preview.Height, view, sink);
                _zoneLayer.End();
            }
            else
            {
                _zoneLayer.Hide();
            }

            if (SubseaPainter.HasAny(simulation, overlays.SubseaFade))
            {
                var sink = _subseaLayer.Begin(center);
                SubseaPainter.Paint(simulation, tiles.xMin, tiles.yMin, tiles.xMax, tiles.yMax, overlays.SubseaFade, sink);
                _subseaLayer.End();
            }
            else
            {
                _subseaLayer.Hide();
            }

            if (overlays.NetworkFade > 0.01f)
            {
                var sink = _networkLayer.Begin(center);
                NetworkOverlayPainter.Paint(simulation, overlays.ShownNetwork, tiles.xMin, tiles.yMin, tiles.xMax, tiles.yMax, overlays.NetworkFade, sink);
                _networkLayer.End();
            }
            else
            {
                _networkLayer.Hide();
            }

            if (overlays.Districts && simulation.Districts.Count > 0)
            {
                var sink = _districtLayer.Begin(center);
                _districts.Paint(simulation, view, camera.Zoom, sink);
                _districtLayer.End();
            }
            else
            {
                _districtLayer.Hide();
            }

            if (simulation.NpcCitiesEnabled)
            {
                var sink = _npcLayer.Begin(center);
                _npcCities.Paint(simulation, (int)(camera.Position.X / BuildingGeometry.TileSize), (int)(camera.Position.Y / BuildingGeometry.TileSize), camera.Zoom, sink);
                _npcLayer.End();
            }
            else
            {
                _npcLayer.Hide();
            }

            if (_pollution.HasAny(simulation))
            {
                var sink = _pollutionLayer.Begin(center);
                _pollution.Paint(simulation, view, sink);
                _pollutionLayer.End();
            }
            else
            {
                _pollutionLayer.Hide();
            }

            if (overlays.Bottlenecks)
            {
                var sink = _stallLayer.Begin(center);
                _stalls.Paint(simulation, view, sink);
                _stallLayer.End();
            }
            else
            {
                _stallLayer.Hide();
            }

            if (overlays.FogOfWar)
            {
                var fog = _fogLayer.Begin(center);
                FogPainter.Paint(simulation.Fog, view, fog);
                _fogLayer.End();
            }
            else
            {
                _fogLayer.Hide();
            }
        }

        public void Dispose()
        {
            _zoneLayer.Dispose();
            _subseaLayer.Dispose();
            _networkLayer.Dispose();
            _districtLayer.Dispose();
            _npcLayer.Dispose();
            _pollutionLayer.Dispose();
            _stallLayer.Dispose();
            _fogLayer.Dispose();
        }
    }
}
