#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Oběžná dráha — koncová meta hry (převod MonoGame <c>OrbitScreen</c>).
    /// Není to jiná mapa, je to <b>jiný pohled na tutéž planetu</b>: kotouč
    /// uprostřed, kolem něj dráhy a na nich to, co hráč vypustil. Družice se
    /// nestaví na dlaždici, takže by v běžném pohledu nebyly vidět vůbec.
    ///
    /// <para>Poloha družic je <b>funkce tiku</b> (<see cref="OrbitSystem.AngleAt"/>),
    /// takže se obrázek nemá jak rozejít se savem. Pravidla („jeden start
    /// naráz", „nejdřív kosmodrom") jsou v simulaci.</para>
    /// </summary>
    public sealed class OrbitScreen : UiScreen
    {
        private const float PanelWidth = 460f;

        /// <summary>Poloměr planety jako podíl kratší strany okna.</summary>
        private const float PlanetRadiusFraction = 0.17f;

        /// <summary>Zploštění drah — dráha zhora vypadá jako elipsa, ne kruh.</summary>
        private const float OrbitFlattening = 0.42f;

        private readonly Simulation _simulation;
        private readonly VisualElement _canvas;
        private readonly SkyElement _sky;
        private readonly Image _planet;
        private readonly VisualElement _satelliteLayer;
        private readonly List<(int Kind, int Index, Image Image)> _satellites = new List<(int, int, Image)>();
        private readonly VisualElement _card;
        private readonly VisualElement _cardBody;

        public OrbitScreen(UiContext ui, Simulation simulation)
            : base(ui, "Blank")
        {
            _simulation = simulation;
            _canvas = Q<VisualElement>("canvas");
            _canvas.style.backgroundColor = (Color)new Color32(8, 10, 18, 255);
            _sky = new SkyElement(this);
            _canvas.Add(_sky);
            _planet = new Image { sprite = ui.Icon("orbit.planet"), pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.StretchToFill };
            _planet.style.position = Position.Absolute;
            _canvas.Add(_planet);
            _satelliteLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            _satelliteLayer.style.position = Position.Absolute;
            _satelliteLayer.style.left = 0;
            _satelliteLayer.style.top = 0;
            _satelliteLayer.style.right = 0;
            _satelliteLayer.style.bottom = 0;
            _canvas.Add(_satelliteLayer);

            _card = UiKit.DarkPanel("orbit-card");
            _card.AddToClassList("civ-galaxy-card");
            _card.style.width = PanelWidth;
            _cardBody = new ScrollView(ScrollViewMode.Vertical);
            _cardBody.AddToClassList("civ-scroll-list");
            UiKit.StyleScrollers(_cardBody);
            _card.Add(_cardBody);
            _canvas.Add(_card);
            Build();
        }

        public override bool IsOverlay => false;

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        public override void Update(float deltaTime)
        {
            PlaceBodies();
            _sky.MarkDirtyRepaint();
        }

        /// <summary>Vypustí družici a přestaví panel (tlačítko, testy).</summary>
        internal PlacementResult Launch(int satelliteIndex)
        {
            var result = _simulation.TryLaunchSatellite(satelliteIndex);
            Build();
            return result;
        }

        /// <summary>Střed planety a její poloměr — vlevo od karty, aby ji karta nezakrývala.</summary>
        private (Vector2 Center, float Radius) Frame()
        {
            var size = _canvas.layout.size;
            if (float.IsNaN(size.x) || size.x < 100f)
            {
                size = new Vector2(1280f, 720f);
            }

            return (new Vector2(size.x * 0.5f - PanelWidth * 0.5f, size.y * 0.5f), Mathf.Min(size.x, size.y) * PlanetRadiusFraction);
        }

        private static float OrbitRadius(float planetRadius, double altitude) => planetRadius * (1.35f + (float)altitude * 1.6f);

        private void PlaceBodies()
        {
            var (center, radius) = Frame();
            _planet.style.left = center.x - radius;
            _planet.style.top = center.y - radius;
            _planet.style.width = radius * 2f;
            _planet.style.height = radius * 2f;

            float size = Mathf.Max(12f, radius * 0.22f);
            var orbit = _simulation.Orbit;
            foreach (var (kind, index, image) in _satellites)
            {
                var def = Ui.Content.Orbit[kind];
                double angle = orbit.AngleAt(kind, index, _simulation.TickCount, Simulation.TicksPerSecond);
                float orbitRadius = OrbitRadius(radius, def.Altitude);
                float x = center.x + (float)Math.Cos(angle) * orbitRadius;
                float y = center.y + (float)Math.Sin(angle) * orbitRadius * OrbitFlattening;
                image.style.left = x - size / 2f;
                image.style.top = y - size / 2f;
                image.style.width = size;
                image.style.height = size;

                // Družice za planetou je matnější — bez toho vypadá dráha placatě.
                image.style.opacity = Math.Sin(angle) < 0 ? 0.45f : 1f;
            }
        }

        private void RebuildSatellites()
        {
            _satelliteLayer.Clear();
            _satellites.Clear();
            var catalog = Ui.Content.Orbit;
            for (int kind = 0; kind < catalog.Count; kind++)
            {
                if (Ui.Icon(catalog[kind].Sprite) is not { } sprite)
                {
                    continue;
                }

                int count = _simulation.Orbit.CountOf(kind);
                for (int i = 0; i < count; i++)
                {
                    var image = new Image { sprite = sprite, pickingMode = PickingMode.Ignore, scaleMode = ScaleMode.StretchToFill };
                    image.style.position = Position.Absolute;
                    _satelliteLayer.Add(image);
                    _satellites.Add((kind, i, image));
                }
            }

            PlaceBodies();
        }

        private void Build()
        {
            RebuildSatellites();
            _cardBody.Clear();
            Ui.Tooltips.HideAll();
            var loc = Ui.Loc;
            var catalog = Ui.Content.Orbit;
            var title = Note(loc["orbit.title"], UiPalette.TextBright);
            title.AddToClassList("civ-line-center");
            if (!_simulation.HasLaunchSite)
            {
                Note(loc["orbit.needsLaunchSite"], UiPalette.Warn);
            }
            else if (_simulation.Orbit.UnderConstruction is var building && building >= 0)
            {
                Note(loc.Format("orbit.building", loc[$"satellite.{catalog[building].Id}"], (int)Math.Round(_simulation.Orbit.Progress * 100)), UiPalette.Accent);
            }
            else if (_simulation.Orbit.TotalLaunched == 0)
            {
                Note(loc["orbit.empty"], UiPalette.TextDim);
            }

            for (int i = 0; i < catalog.Count; i++)
            {
                SatelliteRow(i);
            }

            var close = UiKit.SmallButton(loc["panel.close"], Close);
            close.style.alignSelf = Align.Center;
            close.style.marginTop = 10f;
            _cardBody.Add(close);
        }

        private void SatelliteRow(int index)
        {
            var loc = Ui.Loc;
            var def = Ui.Content.Orbit[index];
            int count = _simulation.Orbit.CountOf(index);
            Note($"{loc[$"satellite.{def.Id}"]}   {loc.Format("orbit.inOrbit", count, def.MaxCount)}", count > 0 ? UiPalette.Good : new Rgba(255, 255, 255)).style.marginTop = 6f;
            Note(loc[$"satellite.{def.Id}.desc"], UiPalette.TextDim);

            var row = new VisualElement();
            row.AddToClassList("civ-row");
            row.style.flexWrap = Wrap.Wrap;
            if (!_simulation.Orbit.IsFull(index))
            {
                var cost = UiKit.Label(CostFormat.Line(Ui.Content, loc, _simulation.Orbit.NextCost(index)), "civ-line");
                cost.style.marginRight = 8f;
                row.Add(cost);

                // Zhasnuté tlačítko říká „teď to nejde" beze slov; proč, stojí
                // nad seznamem (chybí kosmodrom / jiný start běží / nemáš suroviny).
                var launch = UiKit.SmallButton(loc["orbit.launch"], () => Launch(index));
                launch.SetEnabled(_simulation.CanLaunchSatellite(index) == PlacementResult.Ok);
                launch.style.marginRight = 6f;
                row.Add(launch);
            }
            else
            {
                var full = UiKit.Label(loc["orbit.full"], "civ-line");
                full.style.color = UiKit.Color(UiPalette.TextDim);
                full.style.marginRight = 8f;
                row.Add(full);
            }

            if (count > 0)
            {
                row.Add(UiKit.SmallButton(loc["orbit.dismantle"], () =>
                {
                    _simulation.TryDismantleSatellite(index);
                    Build();
                }));
            }

            _cardBody.Add(row);
        }

        private Label Note(string text, Rgba color)
        {
            var label = UiKit.Label(text, "civ-line");
            label.style.color = UiKit.Color(color);
            _cardBody.Add(label);
            return label;
        }

        /// <summary>
        /// Hvězdy (deterministické z indexu — při každém otevření tytéž) a dráhy.
        /// Dráhy leží pod planetou i družicemi: jsou to vodicí čáry, ne objekty.
        /// </summary>
        private sealed class SkyElement : VisualElement
        {
            private const int OrbitDots = 96;
            private readonly OrbitScreen _screen;

            public SkyElement(OrbitScreen screen)
            {
                _screen = screen;
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = 0;
                style.top = 0;
                style.right = 0;
                style.bottom = 0;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext context)
            {
                var painter = context.painter2D;
                var size = contentRect.size;
                if (size.x < 2f || size.y < 2f)
                {
                    return;
                }

                for (int i = 0; i < 220; i++)
                {
                    uint hash = (uint)(i * 2654435761u);
                    float x = hash % (uint)Math.Max(1f, size.x);
                    float y = (hash >> 11) % (uint)Math.Max(1f, size.y);
                    float brightness = 0.25f + ((hash >> 24) & 0x3F) / 160f;
                    Dot(painter, x, y, 1f + ((hash >> 7) & 1), 1f, new Color(1f, 1f, 1f, Mathf.Clamp01(brightness)));
                }

                var (center, radius) = _screen.Frame();
                var satellites = _screen.Ui.Content.Orbit.Satellites;
                var dotColor = new Color(120 / 255f, 160 / 255f, 200 / 255f, 0.28f);
                for (int s = 0; s < satellites.Count; s++)
                {
                    float orbitRadius = OrbitRadius(radius, satellites[s].Altitude);
                    for (int i = 0; i < OrbitDots; i++)
                    {
                        double angle = Math.PI * 2 * i / OrbitDots;
                        Dot(painter, center.x + (float)Math.Cos(angle) * orbitRadius,
                            center.y + (float)Math.Sin(angle) * orbitRadius * OrbitFlattening, 1f, 1f, dotColor);
                    }
                }
            }

            private static void Dot(Painter2D painter, float x, float y, float w, float h, Color color)
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, y));
                painter.LineTo(new Vector2(x + w, y));
                painter.LineTo(new Vector2(x + w, y + h));
                painter.LineTo(new Vector2(x, y + h));
                painter.ClosePath();
                painter.Fill();
            }
        }
    }
}
