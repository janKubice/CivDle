#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Minimapa vpravo dole (MonoGame <c>MinimapRenderer</c>): obrázek terénu
    /// s tečkami budov z <see cref="MinimapImage"/>, pulzující značky měst
    /// a anomálií a rámeček výřezu kamery.
    ///
    /// <para>Textura se nahraje jen po přepočtu obrázku (nejvýš 2,5× za
    /// sekundu); značky a rámeček jsou prvky UI, posouvají se každý snímek.</para>
    /// </summary>
    public sealed class MinimapView : IDisposable
    {
        private const int MaxMarkers = 64;

        private static readonly Rgba AnomalyColor = new Rgba(214, 178, 255);
        private static readonly Rgba ExpeditionColor = new Rgba(255, 226, 150);
        private static readonly Rgba ForeignCityColor = new Rgba(150, 200, 255);
        private static readonly Rgba AbsorbedCityColor = new Rgba(250, 210, 110);

        /// <summary>Vnější hrana minimapy v jednotkách panelu (obrázek 232 + rámeček).</summary>
        public const float OuterSize = 238f;

        private readonly HudContext _hud;
        private readonly VisualElement _root;
        private readonly MinimapImage _image;
        private readonly Texture2D _texture;
        private float _scale = 1f;
        private readonly Color32[] _pixels = new Color32[MinimapImage.SizePixels * MinimapImage.SizePixels];
        private readonly VisualElement _view;
        private readonly List<VisualElement> _markers = new List<VisualElement>();
        private int _uploaded = -1;
        private float _pulse;

        public MinimapView(HudContext hud, VisualElement root)
        {
            _hud = hud;
            _image = new MinimapImage(hud.Ui.Content);
            _texture = new Texture2D(MinimapImage.SizePixels, MinimapImage.SizePixels, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "CivDle minimap",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            _root = root.Q<VisualElement>("minimap");
            _root.style.transformOrigin = new TransformOrigin(Length.Percent(100f), Length.Percent(100f), 0f);
            root.Q<Image>("minimap-image").image = _texture;
            _view = root.Q<VisualElement>("minimap-view");
            var layer = root.Q<VisualElement>("minimap-markers");
            for (int i = 0; i < MaxMarkers; i++)
            {
                var marker = new VisualElement { pickingMode = PickingMode.Ignore };
                marker.AddToClassList("civ-minimap-marker");
                marker.style.display = DisplayStyle.None;
                layer.Add(marker);
                _markers.Add(marker);
            }
        }

        public void Update(float deltaTime)
        {
            _pulse += deltaTime;
            var camera = _hud.Camera;
            var center = camera.Position;
            int tileX = (int)Math.Floor(center.X / BuildingGeometry.TileSize);
            int tileY = (int)Math.Floor(center.Y / BuildingGeometry.TileSize);
            _image.Update(deltaTime, tileX, tileY, _hud.Simulation);
            if (_image.Revision != _uploaded)
            {
                _uploaded = _image.Revision;
                Upload();
                PlaceMarkers();
            }

            // Anomálie pulzují v témž rytmu jako značka na mapě.
            float glow = 0.6f + 0.4f * Mathf.Sin(_pulse * 2.4f);
            var markers = _image.Markers;
            for (int i = 0; i < markers.Count && i < MaxMarkers; i++)
            {
                if (markers[i].Kind == MinimapMarkerKind.Anomaly)
                {
                    _markers[i].style.opacity = glow;
                }
            }

            var (min, max) = camera.VisibleWorldBounds();
            float tile = BuildingGeometry.TileSize;
            var (x, y, width, height) = _image.ViewRect(min.X / tile, min.Y / tile, max.X / tile, max.Y / tile);
            _view.style.left = x + 1f;
            _view.style.top = y + 1f;
            _view.style.width = width;
            _view.style.height = height;
        }

        /// <summary>
        /// Zmenší minimapu k pravému dolnímu rohu (nízké okno). Celý blok se
        /// škáluje najednou — obrázek, značky i rámeček výřezu sedí dál na sobě.
        /// </summary>
        public void SetScale(float scale)
        {
            if (Mathf.Approximately(scale, _scale))
            {
                return;
            }

            _scale = scale;
            _root.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        public void Dispose() => World.UnityObjects.Release(_texture);

        private void Upload()
        {
            int size = MinimapImage.SizePixels;
            var source = _image.Pixels;

            // Textura Unity má řádek 0 dole, obrázek minimapy nahoře.
            for (int y = 0; y < size; y++)
            {
                int from = y * size;
                int to = (size - 1 - y) * size;
                for (int x = 0; x < size; x++)
                {
                    var c = source[from + x];
                    _pixels[to + x] = new Color32(c.R, c.G, c.B, 255);
                }
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply(updateMipmaps: false);
        }

        private void PlaceMarkers()
        {
            var markers = _image.Markers;
            for (int i = 0; i < MaxMarkers; i++)
            {
                var element = _markers[i];
                if (i >= markers.Count)
                {
                    element.style.display = DisplayStyle.None;
                    continue;
                }

                var marker = markers[i];
                element.style.display = DisplayStyle.Flex;
                element.style.left = marker.X - 1;
                element.style.top = marker.Y - 1;
                element.style.opacity = 1f;
                element.style.backgroundColor = UiKit.Color(marker.Kind switch
                {
                    MinimapMarkerKind.Anomaly => AnomalyColor,
                    MinimapMarkerKind.Expedition => ExpeditionColor,
                    MinimapMarkerKind.AbsorbedCity => AbsorbedCityColor,
                    _ => ForeignCityColor,
                });
            }
        }
    }

    /// <summary>
    /// Legendy překryvů vlevo dole (MonoGame <c>BuildBottleneckLegend</c>,
    /// <c>BuildPowerLegend</c>, <c>BuildSubseaLegend</c>): barva, co znamená
    /// a kolik budov v tom stavu je. Barevná mapa řekne „kde", počty řeknou
    /// „čeho je nejvíc" — a podle toho se hráč rozhoduje, co řešit první.
    ///
    /// <para>Barvy a sloty jsou z malířů překryvů (Art), takže legenda nikdy
    /// nevysvětluje jinou barvu, než jaká je na mapě. Počty se přepočítávají
    /// na nízké frekvenci a jen se zapnutým pohledem.</para>
    /// </summary>
    public sealed class LegendsView
    {
        private readonly HudContext _hud;
        private readonly OverlayToggles _toggles;
        private readonly VisualElement _subsea;
        private readonly Label _subseaStatus;
        private readonly VisualElement _network;
        private readonly Label _networkTitle;
        private readonly VisualElement _bottlenecks;
        private readonly Label[] _networkCounts;
        private readonly Label[] _bottleneckCounts;
        private readonly int[] _scratch;
        private int _titleNetwork = int.MinValue;

        public LegendsView(HudContext hud, VisualElement root, OverlayToggles toggles)
        {
            _hud = hud;
            _toggles = toggles;
            var loc = hud.Ui.Loc;
            _subsea = root.Q<VisualElement>("subsea-legend");
            _subseaStatus = root.Q<Label>("subsea-status");
            _network = root.Q<VisualElement>("network-legend");
            _networkTitle = root.Q<Label>("network-title");
            _bottlenecks = root.Q<VisualElement>("bottleneck-legend");
            _networkCounts = Rows(root.Q<VisualElement>("network-rows"), NetworkOverlayPainter.Legend, loc);
            _bottleneckCounts = Rows(root.Q<VisualElement>("bottleneck-rows"), StallOverlayPainter.Legend, loc);
            _scratch = new int[Math.Max(NetworkOverlayPainter.Legend.Count, StallOverlayPainter.Legend.Count)];
        }

        /// <summary>Viditelnost podle překryvů, které hráč zapnul (každý snímek, levné).</summary>
        public void Update()
        {
            var overlays = _toggles;
            Show(_subsea, overlays.Subsea);
            Show(_network, overlays.Network >= 0);
            Show(_bottlenecks, overlays.Bottlenecks);
            if (overlays.Network >= 0 && overlays.Network != _titleNetwork)
            {
                _titleNetwork = overlays.Network;
                _networkTitle.text = OverlayNetworks.Title(_hud.Ui.Content, _hud.Ui.Loc, overlays.Network);
            }
        }

        /// <summary>Počty budov a stav podmoří (nízká frekvence, jen se zapnutým pohledem).</summary>
        public void RefreshCounts()
        {
            var overlays = _toggles;
            var sim = _hud.Simulation;
            var buildings = sim.Buildings;
            var defs = _hud.Ui.Content.Buildings;
            if (overlays.Bottlenecks)
            {
                Array.Clear(_scratch, 0, _scratch.Length);
                for (int i = 0; i < buildings.Length; i++)
                {
                    _scratch[StallOverlayPainter.LegendSlot(sim, buildings[i], defs[buildings[i].DefIndex])]++;
                }

                Write(_bottleneckCounts);
            }

            if (overlays.Network >= 0)
            {
                // Jen budovy, které síť chtějí — u chalupy je „bez proudu" normální stav.
                int network = overlays.Network;
                Array.Clear(_scratch, 0, _scratch.Length);
                for (int i = 0; i < buildings.Length; i++)
                {
                    if (defs[buildings[i].DefIndex].DemandOf(network) > 0)
                    {
                        _scratch[NetworkOverlayPainter.LegendSlot(sim.NetworkCoverageAt(network, buildings[i].X, buildings[i].Y))]++;
                    }
                }

                Write(_networkCounts);
            }

            if (overlays.Subsea)
            {
                RefreshSubseaStatus();
            }
        }

        /// <summary>
        /// Co je v podmoří vidět — a hlavně věta pro případ, kdy nic: bez
        /// přístavu žádné moře otevřené není a překryv, který nekreslí nic,
        /// vypadá jako rozbitá funkce.
        /// </summary>
        private void RefreshSubseaStatus()
        {
            var loc = _hud.Ui.Loc;
            var content = _hud.Ui.Content;
            int covered = _hud.Simulation.Subsea.CoveredTiles;
            if (covered > 0)
            {
                _subseaStatus.text = loc.Format("subsea.legend.covered", covered);
                _subseaStatus.style.color = UiKit.Color(Logic.Ui.UiPalette.Text);
                return;
            }

            string harbour = content.Buildings.TryIndexOf("harbor", out int index)
                ? loc[content.Buildings[index].NameKey]
                : loc["hud.build"];
            _subseaStatus.text = loc.Format("subsea.legend.none", harbour);
            _subseaStatus.style.color = UiKit.Color(Logic.Ui.UiPalette.TextBright);
        }

        private void Write(Label[] counts)
        {
            for (int i = 0; i < counts.Length; i++)
            {
                string text = _scratch[i].ToString();
                if (counts[i].text != text)
                {
                    counts[i].text = text;
                }
            }
        }

        private static void Show(VisualElement element, bool visible)
        {
            var display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display.value != display)
            {
                element.style.display = display;
            }
        }

        private static Label[] Rows(VisualElement parent, IReadOnlyList<(string LocKey, Rgba Color)> legend, CivDle.Core.Content.Localization loc)
        {
            var counts = new Label[legend.Count];
            for (int i = 0; i < legend.Count; i++)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("civ-legend-row");
                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.AddToClassList("civ-legend-swatch");
                swatch.style.backgroundColor = UiKit.Color(new Rgba(legend[i].Color, 255));
                row.Add(swatch);
                row.Add(UiKit.Label(loc[legend[i].LocKey]));
                counts[i] = UiKit.Label("0", "civ-legend-count");
                row.Add(counts[i]);
                parent.Add(row);
            }

            return counts;
        }
    }
}
