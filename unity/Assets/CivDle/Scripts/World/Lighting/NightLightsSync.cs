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

namespace CivDle.World.Lighting
{
    /// <summary>
    /// Noční okna, zář nad budovami a lampy podél silnic
    /// (<see cref="NightLightsPainter"/>) — aditivně ve vrstvě řazení
    /// <see cref="SortingLayers.Lights"/>.
    ///
    /// <para><b>Upečené, ne kreslené za snímek.</b> MonoGame kreslil zář nad
    /// každou budovou ve výřezu každý snímek; ze středního oddálení to jsou
    /// desetitisíce obdélníků. Tady se zář, lampy a okna (se stálým jasem)
    /// pečou do sítí po čtvercích — jen při změně zástavby a silnic, a pro
    /// výpadky budov (zamrzlá, zasypaná) jednou za <see cref="RefreshFrames"/>
    /// snímků. Hloubku noci dodá materiál (<see cref="ChunkMeshLayer.SetIntensity"/>).
    /// Mihotání oken jde poznat jen zblízka, takže od <see cref="FlickerZoom"/>
    /// se okna kreslí za snímek a pečená se schovají.</para>
    ///
    /// <para><b>Síla v lineárním prostoru.</b> MonoGame přičítal
    /// <c>barva × (a × noc)²</c> v gama prostoru; upečeno je to na plnou noc
    /// a lineární hodnota se pak škáluje <c>noc^(2 × 2,2)</c> — nad tmavým
    /// podkladem vyjde totéž (<see cref="Intensity"/>).</para>
    ///
    /// <para>Shader záře je neosvětlený, takže Global Light 2D ji neztmaví:
    /// světla jsou zdroje, ne povrchy. Jen zblízka
    /// (<see cref="WorldLod.ShowsIndividuals"/>): z výšky svítí upečená
    /// hustota (<c>AggregateViewSync</c>).</para>
    /// </summary>
    public sealed class NightLightsSync : IDisposable
    {
        /// <summary>Od tohohle přiblížení okna mihotají (kreslí se za snímek).</summary>
        public const float FlickerZoom = 1.6f;

        /// <summary>Strana čtverce v dlaždicích.</summary>
        public const int ChunkTiles = 32;

        /// <summary>Po kolika snímcích se čtverec překreslí i beze změny (výpadky budov).</summary>
        public const int RefreshFrames = 150;

        private const int MaxChunks = 160;
        private const int RebuildBudget = 3;

        /// <summary>O kolik dlaždic pod výřez se ještě hledají budovy (nejvyšší falešná výška).</summary>
        private const int MarginBelow = 6;

        private readonly NightLightsPainter _painter;
        private readonly ChunkMeshLayer _glow;
        private readonly ChunkMeshLayer _lamps;
        private readonly ChunkMeshLayer _steadyWindows;
        private readonly ImmediateLayer _flicker;
        private readonly ChunkPainter _glowPainter;
        private readonly ChunkPainter _lampPainter;
        private readonly ChunkPainter _windowPainter;

        public NightLightsSync(GameContent content, SpriteCatalog sprites, Transform parent, QuadBatch batch, WorldMaterials materials)
        {
            _painter = new NightLightsPainter(content, sprites);
            _glow = new ChunkMeshLayer("Night glow", parent, SortingLayers.Lights, 0, ChunkTiles, MaxChunks, batch, materials, additive: true);
            _steadyWindows = new ChunkMeshLayer("Night windows", parent, SortingLayers.Lights, 1, ChunkTiles, MaxChunks, batch, materials, additive: true);
            _lamps = new ChunkMeshLayer("Street lamps", parent, SortingLayers.Lights, 2, ChunkTiles, MaxChunks, batch, materials, additive: true);
            _flicker = new ImmediateLayer("Flickering windows", parent, SortingLayers.Lights, 1, batch, materials, additive: true);
            _glowPainter = new ChunkPainter(_painter, ChunkPainter.Part.Glow);
            _lampPainter = new ChunkPainter(_painter, ChunkPainter.Part.Lamps);
            _windowPainter = new ChunkPainter(_painter, ChunkPainter.Part.Windows);
        }

        /// <summary>Obdélníků, které jsou právě vidět (testy, diagnostika).</summary>
        public int QuadCount { get; private set; }

        /// <summary>
        /// Síla upečené vrstvy v lineárním prostoru pro hloubku noci —
        /// <c>noc²</c> z aditivního míchání MonoGame, převedené gamou 2,2.
        /// </summary>
        public static float Intensity(float nightFactor) => Mathf.Pow(Mathf.Clamp01(nightFactor), 4.4f);

        /// <param name="nightFactor">Hloubka noci 0–1 (<see cref="DayNightCycle.NightFactor"/>).</param>
        /// <param name="time">Čas animace (mihotání oken).</param>
        public void Present(Simulation simulation, Camera2D camera, float nightFactor, float time)
        {
            if (!NightLightsPainter.IsLit(nightFactor) || !WorldLod.ShowsIndividuals(camera.Zoom))
            {
                Hide();
                return;
            }

            // S okrajem: vysoká budova ukotvená kousek pod výřezem do něj sahá
            // falešnou výškou a zář přesahuje půdorys.
            var view = CameraRig.VisibleTiles(camera);
            var visible = new RectInt(view.xMin - 2, view.yMin - 2, view.width + 4, view.height + 2 + MarginBelow);
            float intensity = Intensity(nightFactor);
            long buildings = unchecked(simulation.BuildingRevision * 31 + simulation.NpcBuildings.Length);
            _glowPainter.Prepare(simulation);
            _glow.SetIntensity(intensity);
            _glow.Present(visible, buildings, _glowPainter, RebuildBudget, RefreshFrames);
            QuadCount = _glow.VisibleQuads;

            if (NightLightsPainter.ShowsLamps(camera.Zoom))
            {
                long roads = unchecked(simulation.RoadTiles.Count * 31L + simulation.NpcRoadTiles.Count);
                _lampPainter.Prepare(simulation);
                _lamps.SetIntensity(intensity);
                _lamps.Present(visible, roads, _lampPainter, RebuildBudget);
                QuadCount += _lamps.VisibleQuads;
            }
            else
            {
                _lamps.Hide();
            }

            if (camera.Zoom >= FlickerZoom)
            {
                _steadyWindows.Hide();
                var sink = _flicker.Begin(new Vector2Int(visible.xMin + visible.width / 2, visible.yMin + visible.height / 2));
                int minChunkX = FloorDiv(visible.xMin, ChunkTiles);
                int minChunkY = FloorDiv(visible.yMin, ChunkTiles);
                int maxChunkX = FloorDiv(visible.xMax, ChunkTiles);
                int maxChunkY = FloorDiv(visible.yMax, ChunkTiles);
                for (int cy = minChunkY; cy <= maxChunkY; cy++)
                {
                    for (int cx = minChunkX; cx <= maxChunkX; cx++)
                    {
                        _painter.PaintWindows(simulation, cx * ChunkTiles, cy * ChunkTiles, ChunkTiles, nightFactor, time, sink);
                    }
                }

                _flicker.End();
                QuadCount += _flicker.QuadCount;
            }
            else
            {
                _flicker.Hide();
                _windowPainter.Prepare(simulation);
                _steadyWindows.SetIntensity(intensity);
                _steadyWindows.Present(visible, buildings, _windowPainter, RebuildBudget, RefreshFrames);
                QuadCount += _steadyWindows.VisibleQuads;
            }
        }

        public void Dispose()
        {
            _glow.Dispose();
            _lamps.Dispose();
            _steadyWindows.Dispose();
            _flicker.Dispose();
        }

        private void Hide()
        {
            QuadCount = 0;
            _glow.Hide();
            _lamps.Hide();
            _steadyWindows.Hide();
            _flicker.Hide();
        }

        private static int FloorDiv(int value, int divisor) =>
            value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

        /// <summary>Jedna část nočních světel na plnou noc — kresba čtverce pro <see cref="ChunkMeshLayer"/>.</summary>
        private sealed class ChunkPainter : IChunkPainter
        {
            private readonly NightLightsPainter _painter;
            private readonly Part _part;
            private Simulation? _simulation;

            public ChunkPainter(NightLightsPainter painter, Part part)
            {
                _painter = painter;
                _part = part;
            }

            public enum Part
            {
                Glow,
                Lamps,
                Windows,
            }

            public void Prepare(Simulation simulation) => _simulation = simulation;

            public void Paint(int minTileX, int minTileY, int tiles, IQuadSink sink)
            {
                if (_simulation == null)
                {
                    return;
                }

                switch (_part)
                {
                    case Part.Glow:
                        _painter.PaintGlow(_simulation, minTileX, minTileY, tiles, 1f, sink);
                        break;
                    case Part.Lamps:
                        NightLightsPainter.PaintLamps(_simulation, minTileX, minTileY, tiles, 1f, sink);
                        break;
                    default:
                        _painter.PaintWindows(_simulation, minTileX, minTileY, tiles, 1f, null, sink);
                        break;
                }
            }
        }
    }
}
