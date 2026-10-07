#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Logic.Scene;
using CivDle.World.Meshes;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.World.Effects
{
    /// <summary>
    /// Kreslí „juice" (<see cref="JuiceEffects"/>, docs/unity/04-roadmapa.md F4
    /// bod 5): třísky a prach okamžitou vrstvou, pulz města (jiskry, naskočení
    /// staveb) nad ní a plovoucí popisky „+2" jako popisky UI Toolkitu ve
    /// vrstvě popisků světa — konstantní velikost na obrazovce, čitelné při
    /// každém přiblížení.
    ///
    /// <para>Kdy se co spustí, rozhoduje <see cref="Effects"/> (bez enginu,
    /// testované); herní scéna jí předává kliky, události simulace a nové
    /// stavby. Efekty běží herním časem — při pauze zamrznou jako svět.</para>
    ///
    /// <para>Ohňostroj, orbitální paprsek a podívané megastruktur
    /// (<see cref="SpectaclePainter"/>) svítí — kreslí se aditivní vrstvou
    /// nad třískami.</para>
    ///
    /// <para>Popisky: pevný bazén (nejvýš <see cref="FloatingTexts.MaxEntries"/>),
    /// nepoužité jsou skryté. Text se přepíše jen při změně.</para>
    /// </summary>
    public sealed class JuiceSync : IDisposable
    {
        /// <summary>Řazení třísek ve vrstvě vzduchu (pod průvodcem a stíny mraků).</summary>
        public const int BurstOrder = 30;

        /// <summary>Řazení pulzu města — nad třískami.</summary>
        public const int PulseOrder = 40;

        /// <summary>Řazení ohňostroje, paprsku a podívaných — svítí nad vším ostatním juice.</summary>
        public const int GlowOrder = 45;

        /// <summary>Velikost písma popisků (pixely panelu).</summary>
        public const float PopupFontSize = 18f;

        private readonly ImmediateLayer _bursts;
        private readonly ImmediateLayer _pulse;
        private readonly ImmediateLayer _glow;
        private readonly SpectaclePainter _spectacles;
        private readonly VisualElement? _labelLayer;
        private readonly List<Label> _labels = new List<Label>();

        /// <param name="labelLayer">Vrstva popisků světa; <c>null</c> = bez popisků (testy).</param>
        public JuiceSync(GameContent content, Localization loc, Transform parent, QuadBatch batch, WorldMaterials materials, VisualElement? labelLayer)
        {
            Effects = new JuiceEffects(content, loc);
            _bursts = new ImmediateLayer("Bursts", parent, SortingLayers.Air, BurstOrder, batch, materials);
            _pulse = new ImmediateLayer("City pulse", parent, SortingLayers.Air, PulseOrder, batch, materials);
            _glow = new ImmediateLayer("Fireworks and spectacles", parent, SortingLayers.Air, GlowOrder, batch, materials, additive: true);
            _spectacles = new SpectaclePainter(content);
            _labelLayer = labelLayer;
        }

        /// <summary>Co a kdy se ukáže.</summary>
        public JuiceEffects Effects { get; }

        /// <summary>Viditelných popisků v posledním snímku (testy).</summary>
        public int VisiblePopups { get; private set; }

        /// <summary>Podívaných megastruktur, které v posledním snímku hrály (testy).</summary>
        public int PlayingSpectacles { get; private set; }

        /// <param name="worldDeltaTime">Herní čas od minula (0 při pauze).</param>
        /// <param name="uiScale">Měřítko UI (pixely obrazovky na pixely panelu).</param>
        public void Present(Core.Sim.Simulation simulation, Camera2D camera, float worldDeltaTime, float uiScale)
        {
            Effects.Update(worldDeltaTime);
            var tiles = CameraRig.VisibleTiles(camera);
            var center = new Vector2Int(tiles.xMin + tiles.width / 2, tiles.yMin + tiles.height / 2);

            // Bez lambd: zachycení by alokovalo každý snímek.
            if (Effects.Bursts.Count > 0)
            {
                Effects.Bursts.Paint(_bursts.Begin(center));
                _bursts.End();
            }
            else
            {
                _bursts.Hide();
            }

            if (Effects.Pulse.SparkCount + Effects.Pulse.PopCount > 0)
            {
                Effects.Pulse.Paint(_pulse.Begin(center));
                _pulse.End();
            }
            else
            {
                _pulse.Hide();
            }

            PresentGlow(simulation, camera, center);
            PresentPopups(camera, uiScale);
        }

        public void Dispose()
        {
            _bursts.Dispose();
            _pulse.Dispose();
            _glow.Dispose();
            foreach (var label in _labels)
            {
                label.RemoveFromHierarchy();
            }

            _labels.Clear();
        }

        private void PresentGlow(Core.Sim.Simulation simulation, Camera2D camera, Vector2Int center)
        {
            var (min, max) = camera.VisibleWorldBounds();
            var view = new Logic.Primitives.RectI(
                (int)Math.Floor(min.X), (int)Math.Floor(min.Y),
                (int)Math.Ceiling(max.X - min.X), (int)Math.Ceiling(max.Y - min.Y));
            var sink = _glow.Begin(center);
            Effects.Fireworks.Paint(sink);
            Effects.Laser.Paint(sink);
            PlayingSpectacles = Effects.Enabled ? _spectacles.Paint(simulation, view, camera.Zoom, sink) : 0;
            _glow.End();
            if (_glow.QuadCount == 0)
            {
                _glow.Hide();
            }
        }

        private void PresentPopups(Camera2D camera, float uiScale)
        {
            var texts = Effects.Texts;
            VisiblePopups = 0;
            if (_labelLayer == null)
            {
                return;
            }

            float scale = Mathf.Max(0.01f, uiScale);
            for (int i = 0; i < texts.Count; i++)
            {
                ref readonly var entry = ref texts[i];
                var label = LabelAt(i);
                if (!ReferenceEquals(label.text, entry.Text))
                {
                    label.text = entry.Text;
                }

                var screen = camera.WorldToScreen(new System.Numerics.Vector2(entry.WorldX, entry.WorldY));
                label.style.left = screen.X / scale;
                label.style.top = (screen.Y - entry.Rise) / scale;
                label.style.color = (Color)new Color32(entry.Color.R, entry.Color.G, entry.Color.B, 255);
                label.style.opacity = entry.Alpha;
                label.style.display = DisplayStyle.Flex;
                VisiblePopups++;
            }

            for (int i = texts.Count; i < _labels.Count; i++)
            {
                if (_labels[i].style.display != DisplayStyle.None)
                {
                    _labels[i].style.display = DisplayStyle.None;
                }
            }
        }

        private Label LabelAt(int index)
        {
            while (_labels.Count <= index)
            {
                var label = new Label { pickingMode = PickingMode.Ignore };
                label.AddToClassList("civ-popup");
                label.style.position = Position.Absolute;
                label.style.fontSize = PopupFontSize;
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.translate = new Translate(Length.Percent(-50), Length.Percent(-100));
                label.style.textShadow = new TextShadow { offset = new Vector2(1f, 1f), color = new Color(0f, 0f, 0f, 0.7f) };
                label.style.paddingLeft = 0;
                label.style.paddingRight = 0;
                label.style.marginLeft = 0;
                label.style.marginRight = 0;
                _labelLayer!.Add(label);
                _labels.Add(label);
            }

            return _labels[index];
        }
    }
}
