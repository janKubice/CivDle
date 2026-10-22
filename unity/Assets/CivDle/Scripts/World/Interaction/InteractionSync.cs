#nullable enable
using System;
using CivDle.Art;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.World.Meshes;
using UnityEngine;

namespace CivDle.World.Interaction
{
    /// <summary>
    /// Co ve světě kreslí hráčova interakce, ne simulace: duchové nástrojů
    /// (<see cref="ToolGhostPainter"/>) a průvodce prvními minutami
    /// (<see cref="GuidePainter"/> — táborák, kroužky, šipka).
    ///
    /// <para>Obojí jsou okamžité vrstvy (pár obdélníků za snímek). Duchové
    /// leží ve vrstvě překryvů pod mlhou války jako v MonoGame, průvodce ve
    /// vzduchu nad budovami. Simulaci jen čte.</para>
    /// </summary>
    public sealed class InteractionSync : IDisposable
    {
        private readonly ToolGhostPainter _ghosts;
        private readonly GuidePainter _guide;
        private readonly ImmediateLayer _ghostLayer;
        private readonly ImmediateLayer _guideLayer;
        private readonly Transform _root;

        public InteractionSync(GameContent content, SpriteCatalog sprites, RuntimeSpriteAtlas atlas, WorldMaterials materials, Transform parent)
        {
            _root = new GameObject("Interaction").transform;
            _root.SetParent(parent, worldPositionStays: false);
            var batch = new QuadBatch(atlas);
            _ghosts = new ToolGhostPainter(content, sprites);
            _guide = new GuidePainter(content, sprites);
            _ghostLayer = new ImmediateLayer("Tool ghosts", _root, SortingLayers.Overlay, 15, batch, materials);
            _guideLayer = new ImmediateLayer("Guide", _root, SortingLayers.Air, 50, batch, materials);
        }

        /// <summary>Obdélníků duchů v posledním snímku (testy).</summary>
        public int GhostQuads => _ghostLayer.QuadCount;

        /// <summary>Obdélníků průvodce v posledním snímku (testy).</summary>
        public int GuideQuads => _guideLayer.QuadCount;

        /// <param name="guide">Průvodce; <c>null</c> = bez průvodce (výzvy, testy).</param>
        /// <param name="showPointer">Ukazatel průvodce (jen dokud průvodce běží).</param>
        /// <param name="calm">Omezený pohyb (přístupnost).</param>
        /// <param name="time">Čas animace.</param>
        public void Present(Simulation simulation, Camera2D camera, MapTools tools, OnboardingGuide? guide, bool showPointer, bool calm, float time)
        {
            var tiles = CameraRig.VisibleTiles(camera);
            var center = new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2);

            if (ToolGhostPainter.HasAny(tools))
            {
                var (min, max) = camera.VisibleWorldBounds();
                var view = new RectI(
                    (int)Math.Floor(min.X), (int)Math.Floor(min.Y),
                    (int)Math.Ceiling(max.X - min.X), (int)Math.Ceiling(max.Y - min.Y));
                var sink = _ghostLayer.Begin(center);
                _ghosts.Paint(simulation, tools, view, sink);
                _ghostLayer.End();
            }
            else
            {
                _ghostLayer.Hide();
            }

            // Průvodce jen zblízka — z výšky by šipka ukazovala do pohledu na hustotu.
            if (guide != null && GuidePainter.HasAny(guide, showPointer) && WorldLod.ShowsIndividuals(camera.Zoom))
            {
                var sink = _guideLayer.Begin(center);
                _guide.Paint(guide, showPointer, calm, time, sink);
                _guideLayer.End();
            }
            else
            {
                _guideLayer.Hide();
            }
        }

        /// <summary>
        /// Duchy nástrojů a průvodce vidět, nebo ne — snímek do karty a videa
        /// ukazuje svět, ne kurzor s rozestavěnou budovou a šipku průvodce.
        /// </summary>
        public bool Visible
        {
            get => _root.gameObject.activeSelf;
            set => _root.gameObject.SetActive(value);
        }

        public void Dispose()
        {
            _ghostLayer.Dispose();
            _guideLayer.Dispose();
            UnityObjects.Release(_root.gameObject);
        }
    }
}
