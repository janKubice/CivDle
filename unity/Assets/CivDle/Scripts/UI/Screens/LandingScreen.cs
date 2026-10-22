#nullable enable
using System.Collections.Generic;
using System.Linq;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.World;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Kam přistane kolonizační loď (svety-design.md 2.2; převod MonoGame
    /// <c>LandingScreen</c>): tři místa na cizí planetě, každé s náhledem okolí
    /// a jmény krajin, ze kterých bude kolonie žít.
    ///
    /// <para>Náhled je skutečný terén světa (stejný seed jako kolonie), ne
    /// ilustrace: co hráč vidí, na to přistane.</para>
    /// </summary>
    public sealed class LandingScreen : UiScreen
    {
        /// <summary>Kolik dlaždic kolem místa náhled ukáže (na stranu).</summary>
        private const int PreviewTiles = 96;

        private readonly GalaxySession _session;
        private readonly GameContent _content;
        private readonly ITerrain _terrain;
        private readonly IReadOnlyList<(int X, int Y)> _sites;
        private readonly List<Texture2D> _previews = new List<Texture2D>();
        private readonly VisualElement _canvas;

        public LandingScreen(UiContext ui, GalaxySession session)
            : base(ui, "Blank")
        {
            _session = session;
            var world = session.ShipTarget!;
            _content = session.Contents.For(world.Id);
            _terrain = Core.Sim.WorldTerrain.Create(_content, _content.WorldGen.Presets[_content.World.PresetIndex], session.ColonySeed(world.Id));
            _sites = session.LandingSites(world.Id);
            foreach (var (x, y) in _sites)
            {
                _previews.Add(Preview(x, y));
            }

            _canvas = Q<VisualElement>("canvas");
            _canvas.AddToClassList("civ-fill-center");
            Build();
        }

        public override bool IsOverlay => false;

        /// <summary>Nabídnutá místa (testy, smoke).</summary>
        internal IReadOnlyList<(int X, int Y)> Sites => _sites;

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        public override void Dispose()
        {
            base.Dispose();
            foreach (var preview in _previews)
            {
                World.UnityObjects.Release(preview);
            }
        }

        /// <summary>Přistane na místě s daným pořadím (tlačítko, testy).</summary>
        internal void LandAt(int index) => Ui.Flow.Land(_session, _sites[index].X, _sites[index].Y);

        private void Build()
        {
            _canvas.Clear();
            var loc = Ui.Loc;
            var world = _session.ShipTarget!;
            var title = UiKit.Label(loc.Format("landing.title", loc[world.NameKey]), "civ-dialog-title");
            title.style.color = UiKit.Color(UiPalette.TextBright);
            _canvas.Add(title);
            if (_sites.Count == 0)
            {
                var none = UiKit.Label(loc["landing.none"], "civ-line");
                none.style.color = UiKit.Color(UiPalette.Bad);
                _canvas.Add(none);
            }

            var row = new VisualElement();
            row.AddToClassList("civ-row");
            row.style.justifyContent = Justify.Center;
            for (int i = 0; i < _sites.Count; i++)
            {
                int index = i;
                var card = UiKit.DarkPanel();
                card.style.width = 220f;
                card.style.marginLeft = 9f;
                card.style.marginRight = 9f;
                var caption = UiKit.Label(loc.Format("landing.site", i + 1), "civ-line");
                caption.style.color = UiKit.Color(UiPalette.Accent);
                card.Add(caption);
                var image = new Image { image = _previews[i], scaleMode = ScaleMode.ScaleToFit };
                image.style.width = 192f;
                image.style.height = 192f;
                image.style.alignSelf = Align.Center;
                card.Add(image);
                var terrain = UiKit.Label(loc.Format("landing.terrain", string.Join(", ", Landscapes(_sites[i].X, _sites[i].Y))), "civ-line");
                terrain.style.color = UiKit.Color(UiPalette.Text);
                card.Add(terrain);
                var land = UiKit.MenuButton(loc["landing.land"], () => LandAt(index));
                land.style.width = 196f;
                land.style.alignSelf = Align.Center;
                card.Add(land);
                row.Add(card);
            }

            _canvas.Add(row);
            var back = UiKit.SmallButton(loc["panel.back"], Close);
            back.style.marginTop = 12f;
            _canvas.Add(back);
        }

        /// <summary>Náhled okolí: dlaždice po dlaždici v barvách biomů, modul uprostřed.</summary>
        private Texture2D Preview(int cx, int cy)
        {
            const int size = PreviewTiles;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var biome = _content.Biomes[_terrain.BiomeAt(cx - size / 2 + x, cy - size / 2 + y)];
                    pixels[Row(y) + x] = new Color32(biome.MapColor.R, biome.MapColor.G, biome.MapColor.B, 255);
                }
            }

            var module = _content.Buildings[_content.World.LandingModuleIndex];
            for (int y = 0; y < module.FootprintHeight + 2; y++)
            {
                for (int x = 0; x < module.FootprintWidth + 2; x++)
                {
                    int px = size / 2 - 1 + x;
                    int py = size / 2 - 1 + y;
                    bool edge = x == 0 || y == 0 || x == module.FootprintWidth + 1 || y == module.FootprintHeight + 1;
                    pixels[Row(py) + px] = edge ? new Color32(255, 255, 255, 255) : new Color32(230, 90, 60, 255);
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false) { filterMode = FilterMode.Point, name = "landing" };
            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: false);
            return texture;

            // Textura má první řádek dole, mapa nahoře.
            static int Row(int y) => (size - 1 - y) * size;
        }

        /// <summary>Tři nejčastější krajiny v okolí místa — z čeho bude kolonie žít.</summary>
        private IEnumerable<string> Landscapes(int cx, int cy)
        {
            var counts = new Dictionary<int, int>();
            for (int y = -24; y <= 24; y += 3)
            {
                for (int x = -24; x <= 24; x += 3)
                {
                    int biome = _terrain.BiomeAt(cx + x, cy + y);
                    counts.TryGetValue(biome, out int count);
                    counts[biome] = count + 1;
                }
            }

            return counts.OrderByDescending(c => c.Value).Take(3).Select(c => Ui.Loc[_content.Biomes[c.Key].NameKey]);
        }
    }
}
