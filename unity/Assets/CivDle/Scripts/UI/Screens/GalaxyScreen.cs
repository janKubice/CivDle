#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CivDle.Art.Galaxy;
using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.World;
using CivDle.Logic.Input;
using CivDle.Logic.Primitives;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Screens;
using CivDle.UI.Controls;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Mapa galaxie (svety-design.md 5.4, 7.8; převod MonoGame
    /// <c>GalaxyScreen</c>): hvězdné pole s paralaxou, planety jako otáčející
    /// se koule upečené z mapy světa, karta vybraného světa a všechno, co se
    /// se světem dá dělat — odletět, postavit kolonizační loď, vložit do ní
    /// přebytky, vybrat místo přistání, založit obchodní trasu.
    ///
    /// <para>Pravidla (kdy jde loď stavět, co stojí, kam jde odletět) drží
    /// <see cref="GalaxySession"/>; obrazovka jen ukazuje a volá. Oproti plánu
    /// (scéna Galaxy, planety v Shader Graph) je to obrazovka UI nad hrou:
    /// kotouč maluje <see cref="PlanetDiskPainter"/> stejně jako v MonoGame,
    /// takže planeta je ověřitelná testem a nepotřebuje vlastní scénu.</para>
    /// </summary>
    public sealed class GalaxyScreen : UiScreen
    {
        private const float CardWidth = 440f;

        /// <summary>Jak často se karta s trasami obnovuje (sekundy reálného času).</summary>
        private const float CardRefreshSeconds = 2f;

        /// <summary>Upečené povrchy — pečení stojí desítky milisekund na planetu, otevírá se často.</summary>
        private static readonly Dictionary<string, PlanetSurface> SurfaceCache = new Dictionary<string, PlanetSurface>(StringComparer.Ordinal);

        private readonly GalaxySession _session;
        private readonly VisualElement _canvas;
        private readonly StarfieldElement _stars;
        private readonly OrbitsElement _behind;
        private readonly OrbitsElement _front;
        private readonly VisualElement _card;
        private readonly ScrollView _cardBody;
        private readonly List<Planet> _planets = new List<Planet>();
        private string _selected;
        private string? _hovered;
        private float _time;
        private float _cardBuiltAt;
        private Vector2 _builtFor;

        public GalaxyScreen(UiContext ui, GalaxySession session)
            : base(ui, "Blank")
        {
            _session = session;
            _session.State.Refresh(session.Active);
            _selected = session.State.ActiveWorldId;
            _canvas = Q<VisualElement>("canvas");
            _stars = new StarfieldElement();
            foreach (var world in session.Catalog.Worlds)
            {
                _stars.AddNebula(new Rgba(world.Planet.Accent.R, world.Planet.Accent.G, world.Planet.Accent.B));
            }

            _canvas.Add(_stars);
            _behind = new OrbitsElement(this, behind: true);
            _canvas.Add(_behind);
            _front = new OrbitsElement(this, behind: false);

            _card = UiKit.DarkPanel("galaxy-card");
            _card.AddToClassList("civ-galaxy-card");
            _cardBody = new ScrollView(ScrollViewMode.Vertical);
            _cardBody.AddToClassList("civ-scroll-list");
            UiKit.StyleScrollers(_cardBody);
            _card.Add(_cardBody);

            _canvas.RegisterCallback<GeometryChangedEvent>(_ => LayoutPlanets());
            _canvas.RegisterCallback<PointerMoveEvent>(evt => _hovered = PlanetAt(evt.localPosition));
            _canvas.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (PlanetAt(evt.localPosition) is { } id && id != _selected)
                {
                    Select(id);
                }
            });
            LayoutPlanets();
            BuildCard();
        }

        public override bool IsOverlay => false;

        /// <summary>Vybraný svět (testy a smoke).</summary>
        internal string Selected => _selected;

        /// <summary>Návrat z výběru přistání: loď mohla zmizet.</summary>
        public override void OnActivated()
        {
            base.OnActivated();
            BuildCard();
        }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            RebuildPlanets();
            BuildCard();
        }

        public override void Update(float deltaTime)
        {
            _time += deltaTime;
            _session.Update();
            var keyboard = Ui.Keyboard;
            if (keyboard.WasPressed(GameKey.G))
            {
                Close();
                return;
            }

            if ((keyboard.WasPressed(GameKey.Right) || keyboard.WasPressed(GameKey.Left)) && _planets.Count > 0)
            {
                int index = _planets.FindIndex(p => p.World.Id == _selected);
                int step = keyboard.WasPressed(GameKey.Right) ? 1 : -1;
                Select(_planets[(index + step + _planets.Count) % _planets.Count].World.Id);
            }

            _stars.Tick(deltaTime);
            foreach (var planet in _planets)
            {
                planet.View.Tick(deltaTime, planet.World.IsHome ? 0.012f : 0.02f);
            }

            _behind.MarkDirtyRepaint();
            _front.MarkDirtyRepaint();

            // Karta kolonie s trasami ukazuje živá čísla (tok, zboží na cestě).
            if (_time - _cardBuiltAt >= CardRefreshSeconds && _session.State.Trade.Routes.Count > 0)
            {
                BuildCard();
            }
        }

        public override void Dispose()
        {
            base.Dispose();
            _stars.Dispose();
            foreach (var planet in _planets)
            {
                planet.View.Dispose();
            }
        }

        /// <summary>Vybere svět (klik, šipky, testy).</summary>
        internal void Select(string worldId)
        {
            _selected = worldId;
            BuildCard();
        }

        // ----- planety -----

        private sealed class Planet
        {
            public Planet(WorldDef world, PlanetView view, Label label, Label? here)
            {
                World = world;
                View = view;
                Label = label;
                Here = here;
            }

            public WorldDef World { get; }

            public PlanetView View { get; }

            public Label Label { get; }

            public Label? Here { get; }

            public Vector2 Center { get; set; }
        }

        /// <summary>
        /// Planety na mírném oblouku zleva doprava v pořadí světů, mimo kartu.
        /// Při změně velikosti okna se kotouče upečou znovu v nové velikosti.
        /// </summary>
        private void LayoutPlanets()
        {
            var size = _canvas.layout.size;
            if (float.IsNaN(size.x) || size.x < 100f)
            {
                size = new Vector2(1280f, 720f);
            }

            if (_planets.Count == 0 || (size - _builtFor).sqrMagnitude > 400f)
            {
                _builtFor = size;
                RebuildPlanets();
            }

            float area = Mathf.Max(300f, size.x - CardWidth - 32f);
            for (int i = 0; i < _planets.Count; i++)
            {
                var planet = _planets[i];
                float x = area * (i + 0.5f) / _planets.Count;
                float y = size.y * (0.5f + Mathf.Sin(i * 1.3f + 0.4f) * 0.16f);
                planet.Center = new Vector2(x, y);
                float radius = planet.View.Diameter / 2f;
                planet.View.style.left = x - radius;
                planet.View.style.top = y - radius;
                planet.Label.style.left = x - 110f;
                planet.Label.style.top = y + radius + 12f;
                if (planet.Here != null)
                {
                    planet.Here.style.left = x - 110f;
                    planet.Here.style.top = y + radius + 34f;
                }
            }
        }

        private void RebuildPlanets()
        {
            foreach (var planet in _planets)
            {
                planet.View.Dispose();
                planet.View.RemoveFromHierarchy();
                planet.Label.RemoveFromHierarchy();
                planet.Here?.RemoveFromHierarchy();
            }

            _planets.Clear();
            _front.RemoveFromHierarchy();
            _card.RemoveFromHierarchy();
            var loc = Ui.Loc;
            var size = _builtFor.x > 0 ? _builtFor : new Vector2(1280f, 720f);
            var worlds = _session.Catalog.Worlds;
            float area = Mathf.Max(300f, size.x - CardWidth - 32f);
            float baseDiameter = Mathf.Min(area / Mathf.Max(1, worlds.Count) * 0.78f, size.y * 0.24f);
            foreach (var world in worlds)
            {
                var availability = _session.State.AvailabilityOf(world);
                int diameter = (int)(baseDiameter * (float)Math.Max(0.5, Math.Min(1.6, world.Planet.Size)));
                var look = world.Planet;
                var accent = new Rgba(look.Accent.R, look.Accent.G, look.Accent.B);
                var view = new PlanetView(SurfaceOf(world), diameter, Rgba.Lerp(accent, Rgba.White, 0.4f));
                view.style.position = Position.Absolute;
                view.style.opacity = availability == WorldAvailability.Locked ? 0.28f : 1f;
                _canvas.Add(view);

                string text = loc[world.NameKey];
                if (availability == WorldAvailability.Locked)
                {
                    text += world.RequiresGate ? "  ⌾" : $"  ★{world.StarsRequired}";
                }

                var label = UiKit.Label(text, "civ-planet-label");
                label.style.color = UiKit.Color(availability == WorldAvailability.Locked ? UiPalette.TextDim : UiPalette.TextBright);
                label.pickingMode = PickingMode.Ignore;
                _canvas.Add(label);

                Label? here = null;
                if (world.Id == _session.State.ActiveWorldId)
                {
                    here = UiKit.Label(loc["galaxy.here"], "civ-planet-label");
                    here.style.color = UiKit.Color(UiPalette.Accent);
                    here.pickingMode = PickingMode.Ignore;
                    _canvas.Add(here);
                }

                _planets.Add(new Planet(world, view, label, here));
            }

            _canvas.Add(_front);
            _canvas.Add(_card);
        }

        /// <summary>
        /// Povrch planety: založený svět se peče z vlastního terénu a zástavby
        /// (planeta je doopravdy tvoje mapa), ostatní z barev v datech.
        /// </summary>
        private PlanetSurface SurfaceOf(WorldDef world)
        {
            if (!_session.State.Records.TryGetValue(world.Id, out var record))
            {
                return Cached($"{world.Id}:look", () => PlanetSurface.FromLook(world.Planet, world.Order * 7919L));
            }

            bool active = world.Id == _session.State.ActiveWorldId;
            double population = active ? _session.Active.Population : record.EstimatedPopulation(_session.NowSeconds);
            int bucket = (int)Math.Log10(population + 1); // světla se přepečou až s řádem obyvatel
            return Cached($"{world.Id}:{record.Seed}:{bucket}", () =>
            {
                var content = _session.Contents.For(world.Id);
                var terrain = active ? _session.Active.Terrain : Core.Sim.WorldTerrain.Create(content, PresetOf(content, record), record.Seed);
                int x = active ? _session.Active.CityCenterX : Math.Max(0, record.LandingX);
                int y = active ? _session.Active.CityCenterY : Math.Max(0, record.LandingY);
                return PlanetSurface.FromTerrain(content, terrain, world.Planet, x, y, population);
            });
        }

        private static TerrainPreset PresetOf(GameContent content, WorldRecord record)
        {
            foreach (var preset in content.WorldGen.Presets)
            {
                if (preset.Id == record.PresetId)
                {
                    return preset;
                }
            }

            return content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
        }

        private static PlanetSurface Cached(string key, Func<PlanetSurface> bake)
        {
            if (!SurfaceCache.TryGetValue(key, out var surface))
            {
                if (SurfaceCache.Count > 32)
                {
                    SurfaceCache.Clear();
                }

                surface = bake();
                SurfaceCache[key] = surface;
            }

            return surface;
        }

        private string? PlanetAt(Vector2 point)
        {
            if (point.x > _canvas.layout.width - CardWidth - 24f)
            {
                return null; // nad kartou se planety nevybírají
            }

            foreach (var planet in _planets)
            {
                if (Vector2.Distance(point, planet.Center) <= planet.View.Diameter / 2f + 6f)
                {
                    return planet.World.Id;
                }
            }

            return null;
        }

        /// <summary>
        /// Prstence a výběr: zadní půlka prstence pod planetou, přední přes ni,
        /// a tečkovaný kruh kolem vybrané či najeté planety.
        /// </summary>
        private sealed class OrbitsElement : VisualElement
        {
            private static readonly Color RingColor = new Color32(226, 214, 190, 178);

            private readonly GalaxyScreen _screen;
            private readonly bool _behind;

            public OrbitsElement(GalaxyScreen screen, bool behind)
            {
                _screen = screen;
                _behind = behind;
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
                foreach (var planet in _screen._planets)
                {
                    float radius = planet.View.Diameter / 2f;
                    if (planet.World.Planet.Ring)
                    {
                        painter.fillColor = RingColor;
                        for (int i = 0; i < 180; i++)
                        {
                            float a = Mathf.PI * 2f * i / 180;
                            float y = Mathf.Sin(a);
                            if ((y < 0) != _behind)
                            {
                                continue;
                            }

                            float x = Mathf.Cos(a) * radius * 1.7f;
                            Dot(painter, planet.Center.x + x, planet.Center.y + y * radius * 0.35f, 2f, 1f);
                        }
                    }

                    if (_behind || (planet.World.Id != _screen._selected && planet.World.Id != _screen._hovered))
                    {
                        continue;
                    }

                    float r = radius + 8f;
                    painter.fillColor = planet.World.Id == _screen._selected
                        ? UiKit.Color(UiPalette.Accent)
                        : new Color(1f, 1f, 1f, 0.5f);
                    for (int i = 0; i < 64; i++)
                    {
                        float a = Mathf.PI * 2f * i / 64 + _screen._time * 0.3f;
                        Dot(painter, planet.Center.x + Mathf.Cos(a) * r, planet.Center.y + Mathf.Sin(a) * r, 2f, 2f);
                    }
                }
            }

            private static void Dot(Painter2D painter, float x, float y, float w, float h)
            {
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, y));
                painter.LineTo(new Vector2(x + w, y));
                painter.LineTo(new Vector2(x + w, y + h));
                painter.LineTo(new Vector2(x, y + h));
                painter.ClosePath();
                painter.Fill();
            }
        }

        // ----- karta světa -----

        private void BuildCard()
        {
            _cardBuiltAt = _time;
            var offset = _cardBody.scrollOffset;
            _cardBody.Clear();
            Ui.Tooltips.HideAll();
            var loc = Ui.Loc;
            var world = _session.Catalog.Find(_selected) ?? _session.Catalog.Worlds[0];
            var availability = _session.State.AvailabilityOf(world);
            Note(loc["galaxy.title"], UiPalette.TextDim).AddToClassList("civ-line-center");

            var header = new VisualElement();
            header.AddToClassList("civ-row");
            if (Ui.Icon($"planet.{world.Id}") is { } icon)
            {
                var image = UiKit.Icon(icon, 24f);
                image.style.marginRight = 8f;
                header.Add(image);
            }

            var name = UiKit.Label(loc[world.NameKey], "civ-line");
            name.style.color = UiKit.Color(UiPalette.TextBright);
            header.Add(name);
            _cardBody.Add(header);
            Note(loc[world.RuleKey], UiPalette.Accent);
            Note(loc[world.DescriptionKey], UiPalette.Text);

            switch (availability)
            {
                case WorldAvailability.Colony:
                    ColonyCard(world);
                    break;
                case WorldAvailability.Available:
                    ShipCard(world);
                    break;
                default:
                    Note(world.RequiresGate
                        ? loc["galaxy.lockedGate"]
                        : loc.Format("galaxy.locked", world.StarsRequired, _session.State.TotalStars()), UiPalette.Warn);
                    break;
            }

            Note(loc.Format("galaxy.totalStars", _session.State.TotalStars()), UiPalette.TextDim).style.marginTop = 10f;
            Button(loc["museum.title"], () => Ui.Screens.Push(new MuseumScreen(Ui)), small: true);
            Button(loc["panel.close"], Close, small: true);
            _cardBody.scrollOffset = offset;
        }

        private void ColonyCard(WorldDef world)
        {
            var loc = Ui.Loc;
            var record = _session.State.Records[world.Id];
            bool active = world.Id == _session.State.ActiveWorldId;
            double population = active ? _session.Active.Population : record.EstimatedPopulation(_session.NowSeconds);
            Note(loc.Format("galaxy.population", Numbers.Format(population)), UiPalette.TextBright);
            Note(loc.Format("galaxy.stars", GalaxyText.Stars(record.Stars.Count)), UiPalette.Good);

            var content = _session.Contents.For(world.Id);
            if (content.World.ExportIndices.Count > 0)
            {
                string exports = string.Join(", ", content.World.ExportIndices.Select(r => loc[content.Resources[r].NameKey]));
                Note(loc.Format("galaxy.exports", exports), UiPalette.Text);
            }

            if (_session.State.Records.Count > 1)
            {
                TradeSection(world);
            }

            if (active)
            {
                Note(loc["galaxy.youAreHere"], UiPalette.Accent);
                return;
            }

            string id = world.Id;
            Button(loc["galaxy.travel"], () => Ui.Flow.Travel(_session, id), small: false);
        }

        /// <summary>
        /// Obchod světa (svety-design.md 2.5): trasy, které tudy vedou, s tokem
        /// a stavem, a tlačítka pro nové trasy. Co jde založit, rozhoduje session.
        /// </summary>
        private void TradeSection(WorldDef world)
        {
            var loc = Ui.Loc;
            Note(loc["galaxy.trade.title"], UiPalette.TextBright).style.marginTop = 10f;
            Note(loc.Format("galaxy.trade.port", Numbers.Format(_session.TradeWorlds.PortCapacity(world.Id))), UiPalette.TextDim);
            var trade = _session.State.Trade;
            bool any = false;
            foreach (var route in trade.Routes.Where(r => r.FromWorldId == world.Id || r.ToWorldId == world.Id).ToList())
            {
                any = true;
                Note(loc.Format("galaxy.trade.route", ResourceName(route.FromWorldId, route.ResourceId),
                    WorldName(route.FromWorldId), WorldName(route.ToWorldId)), UiPalette.Text);
                Note(loc.Format("galaxy.trade.rate", Numbers.Format(route.LastRate), Numbers.Format(_session.RouteCapacity(route)),
                    Numbers.Format(trade.InTransitOn(route.Id)),
                    Numbers.Format(_session.TravelSeconds(route.FromWorldId, route.ToWorldId))), UiPalette.TextDim);

                var status = new VisualElement();
                status.AddToClassList("civ-row");
                var state = UiKit.Label(loc[GalaxyText.RouteStatusKey(route.Status)], "civ-line");
                state.style.color = UiKit.Color(route.Status == TradeRouteStatus.Running ? UiPalette.Good : UiPalette.Warn);
                state.style.marginRight = 8f;
                status.Add(state);
                int routeId = route.Id;
                status.Add(UiKit.SmallButton(loc["galaxy.trade.close"], () =>
                {
                    _session.CloseRoute(routeId);
                    BuildCard();
                }));
                _cardBody.Add(status);
            }

            if (!any)
            {
                Note(loc["galaxy.trade.none"], UiPalette.TextDim);
            }

            var row = new VisualElement();
            row.AddToClassList("civ-row");
            row.style.flexWrap = Wrap.Wrap;
            foreach (var (from, to, resource) in GalaxyText.PossibleRoutes(_session, world.Id))
            {
                string f = from, t = to, r = resource;
                var open = UiKit.SmallButton(loc.Format("galaxy.trade.open", ResourceName(from, resource), WorldName(to)), () =>
                {
                    _session.OpenRoute(f, t, r);
                    BuildCard();
                });
                open.style.marginRight = 6f;
                open.style.marginBottom = 4f;
                row.Add(open);
            }

            _cardBody.Add(row);
            Note(loc["galaxy.trade.hint"], UiPalette.TextDim);
        }

        private void ShipCard(WorldDef world)
        {
            var loc = Ui.Loc;
            var ship = _session.State.Ship;
            if (ship != null && ship.TargetWorldId != world.Id)
            {
                string target = loc[_session.Catalog.Find(ship.TargetWorldId)?.NameKey ?? ship.TargetWorldId];
                Note(loc.Format("galaxy.ship.elsewhere", target), UiPalette.Warn);
                return;
            }

            if (ship == null)
            {
                var blocker = _session.CanStartShip(world.Id);
                if (blocker != ShipBlocker.None)
                {
                    Note(loc[GalaxyText.BlockerKey(blocker)], UiPalette.Warn);
                    return;
                }

                Note(loc.Format("galaxy.ship.stages", world.ColonyCost.Count), UiPalette.Text);
                string id = world.Id;
                Button(loc["galaxy.ship.start"], () =>
                {
                    _session.StartShip(id);
                    BuildCard();
                }, small: false);
                return;
            }

            if (_session.IsShipReady)
            {
                Note(loc["galaxy.ship.ready"], UiPalette.Good);
                Button(loc["galaxy.ship.land"], () => Ui.Screens.Push(new LandingScreen(Ui, _session)), small: false);
                return;
            }

            Note(loc.Format("galaxy.ship.stage", ship.StageIndex + 1, world.ColonyCost.Count), UiPalette.TextBright);
            var home = _session.Contents.Home;
            foreach (var item in _session.ShipStageCost(world, ship.StageIndex))
            {
                double invested = _session.ShipInvested(item.ResourceIndex);
                Note($"{loc[home.Resources[item.ResourceIndex].NameKey]}  {Numbers.Format(invested)} / {Numbers.Format(item.Amount)}",
                    invested >= item.Amount ? UiPalette.Good : UiPalette.Text);
            }

            if (_session.State.ActiveWorldId == WorldScope.HomeId)
            {
                Button(loc["galaxy.ship.invest"], () =>
                {
                    _session.InvestInShip();
                    BuildCard();
                }, small: false);
            }
            else
            {
                Note(loc["galaxy.ship.notHome"], UiPalette.Warn);
            }
        }

        private string WorldName(string worldId) => Ui.Loc[_session.Catalog.Find(worldId)?.NameKey ?? worldId];

        private string ResourceName(string worldId, string resourceId)
        {
            var resources = _session.Contents.For(worldId).Resources;
            return resources.TryIndexOf(resourceId, out int r) ? Ui.Loc[resources[r].NameKey] : resourceId;
        }

        private Label Note(string text, Rgba color)
        {
            var label = UiKit.Label(text, "civ-line");
            label.style.color = UiKit.Color(color);
            _cardBody.Add(label);
            return label;
        }

        private void Button(string text, Action onClick, bool small)
        {
            var button = small ? UiKit.SmallButton(text, onClick) : UiKit.MenuButton(text, onClick);
            button.style.alignSelf = Align.Center;
            button.style.marginTop = 4f;
            _cardBody.Add(button);
        }
    }
}
