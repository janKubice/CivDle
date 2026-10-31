#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.World.Labels
{
    /// <summary>
    /// Popisky světa ve vrstvě UI (převod MonoGame <c>DrawSettlementLabels</c>,
    /// <c>DistrictRenderer.DrawLabels</c>, <c>NpcCityRenderer.DrawLabels</c>
    /// a obrazovkové části <c>CityScaleRenderer</c>).
    ///
    /// <list type="bullet">
    /// <item><description><b>Sídla:</b> jméno a hodnost („Zkouškovice ·
    /// Městečko"), velikost podle hodnosti; z velké výšky se malá sídla
    /// schovají, když jich je víc než 12.</description></item>
    /// <item><description><b>Čtvrti:</b> druh a počet budov nad horní hranou
    /// (od přiblížení 0,5 × detail).</description></item>
    /// <item><description><b>Cizí města:</b> jméno nad hranicí, pohlcená
    /// „naše", zlatě.</description></item>
    /// <item><description><b>Z výšky:</b> velké číslo populace a ikony divů
    /// a megastruktur — z výšky jsou budovy pod rozlišením, landmarky
    /// zůstanou poznat.</description></item>
    /// </list>
    ///
    /// <para>Popisky jsou v obrazovkových pixelech jako v MonoGame (nezvětšují
    /// se s přiblížením), proto UI Toolkit a ne objekty ve světě. Prvky se
    /// berou z poolu, texty se skládají jen při změně (bez alokací za
    /// snímek).</para>
    /// </summary>
    public sealed class LabelSync : IDisposable
    {
        /// <summary>Základní velikost písma popisků (výchozí písmo Myry v MonoGame).</summary>
        public const float BaseFontSize = 16f;

        private const int TileSize = 16;
        private const float NpcLabelZoom = 0.12f;
        private const int LandmarkIconSize = 26;
        private const int LandmarkRefreshFrames = 30;

        private static readonly Color SettlementColor = new Color(1f, 1f, 1f, 0.92f);
        private static readonly Color DistrictColor = new Color32(236, 228, 206, 255);
        private static readonly Color NpcColor = new Color32(232, 226, 208, 255);
        private static readonly Color NpcMineColor = new Color32(240, 205, 110, 255);
        private static readonly Color PopulationColor = new Color32(255, 224, 168, 255);

        private readonly GameContent _content;
        private readonly Localization _loc;
        private readonly RuntimeSpriteAtlas _atlas;
        private readonly VisualElement _layer;
        private readonly List<Label> _labels = new List<Label>();
        private readonly List<VisualElement> _icons = new List<VisualElement>();

        // Cizí města v okolí — seznam mezi snímky (iterátor by alokoval).
        private readonly List<NpcCity> _nearCities = new List<NpcCity>();
        private readonly Dictionary<long, string> _texts = new Dictionary<long, string>();
        // Sprite se najde při přestavbě seznamu, ne za snímek („building." + id by alokovalo).
        private readonly List<(Sprite Sprite, System.Numerics.Vector2 World)> _landmarks = new List<(Sprite, System.Numerics.Vector2)>();
        private readonly Label _population;

        // Popisky se kladou od nejdůležitějšího; co by zakrylo už položený, se nekreslí.
        private readonly CivDle.Logic.Scene.LabelPlacer _placer = new CivDle.Logic.Scene.LabelPlacer();
        private string _language = string.Empty;
        private double _populationShown = double.NaN;
        private long _landmarksRevision = -1;
        private int _landmarksAtlasRevision = -1;
        private int _frame;
        private int _landmarksFrame = -LandmarkRefreshFrames;
        private int _used;
        private int _iconsUsed;

        public LabelSync(GameContent content, Localization loc, RuntimeSpriteAtlas atlas, VisualElement layer)
        {
            _content = content;
            _loc = loc;
            _atlas = atlas;
            _layer = layer;
            _population = new Label { name = "population", pickingMode = PickingMode.Ignore };
            _population.style.position = Position.Absolute;
            _population.style.fontSize = BaseFontSize * 2f;
            _population.style.color = PopulationColor;
            _population.style.backgroundColor = (Color)new Color32(12, 16, 22, 179);
            _population.style.paddingLeft = 18;
            _population.style.paddingRight = 18;
            _population.style.paddingTop = 10;
            _population.style.paddingBottom = 10;
            _population.style.translate = new Translate(Length.Percent(-50), 0);
            _population.style.textShadow = new TextShadow { offset = new Vector2(2f, 2f), color = new Color(0f, 0f, 0f, 0.6f) };
            _population.style.display = DisplayStyle.None;
            _layer.Add(_population);
        }

        /// <summary>Kolik popisků je právě vidět (testy, diagnostika).</summary>
        public int VisibleLabels => _used;

        /// <summary>
        /// Místa zakrytá panely HUD (souřadnice panelu UI). Plní je kompoziční
        /// kořen každý snímek; popisek, který by šel pod panel, se nekreslí —
        /// poloprůhledným pozadím by prosvítal mezi čísly.
        /// </summary>
        public List<Rect> Blocked { get; } = new List<Rect>();

        /// <summary>Text popisku podle pořadí (testy).</summary>
        public string TextAt(int index) => _labels[index].text;

        /// <summary>
        /// Srovná popisky s kamerou. <paramref name="uiScale"/> převádí pixely
        /// obrazovky na pixely panelu.
        /// </summary>
        public void Present(Simulation simulation, Camera2D camera, float uiScale)
        {
            _frame++;
            if (_language != _loc.Current.Id)
            {
                _language = _loc.Current.Id;
                _texts.Clear();
            }

            _used = 0;
            _iconsUsed = 0;
            _placer.Clear();
            for (int i = 0; i < Blocked.Count; i++)
            {
                var blocked = Blocked[i];
                _placer.TryPlace(blocked.xMin, blocked.yMin, blocked.width, blocked.height);
            }

            float scale = Mathf.Max(0.01f, uiScale);
            var (min, max) = camera.VisibleWorldBounds();

            // Pořadí je priorita: velké číslo populace, sídla od nejvyšší
            // hodnosti, čtvrti, cizí města — co se nevejde, ustoupí.
            bool aggregate = !WorldLod.ShowsIndividuals(camera.Zoom);
            if (aggregate)
            {
                Population(simulation, camera, scale);
                LandmarkIcons(simulation, camera, scale);
            }
            else
            {
                _population.style.display = DisplayStyle.None;
            }

            SettlementLabels(simulation, camera, scale);

            if (simulation.Districts.Count > 0 && camera.Zoom >= DetailLevel.Scale(DistrictPainter.MinLabelZoom))
            {
                DistrictLabels(simulation, camera, scale, min, max);
            }

            if (simulation.NpcCitiesEnabled && camera.Zoom >= NpcLabelZoom)
            {
                NpcLabels(simulation, camera, scale, min, max);
            }

            for (int i = _used; i < _labels.Count; i++)
            {
                Hide(_labels[i]);
            }

            for (int i = _iconsUsed; i < _icons.Count; i++)
            {
                Hide(_icons[i]);
            }
        }

        public void Dispose()
        {
            foreach (var label in _labels)
            {
                label.RemoveFromHierarchy();
            }

            foreach (var icon in _icons)
            {
                icon.RemoveFromHierarchy();
            }

            _population.RemoveFromHierarchy();
        }

        private void SettlementLabels(Simulation simulation, Camera2D camera, float scale)
        {
            var settlements = simulation.Settlements;
            int topRank = 0;
            for (int i = 0; i < settlements.Count; i++)
            {
                topRank = Math.Max(topRank, settlements[i].RankIndex);
            }

            // Od nejvyšší hodnosti: jméno metropole má přednost před vesnicí,
            // která by ho z výšky zakryla. Bez řazení (alokace) — hodností je pár.
            for (int rank = topRank; rank >= 0; rank--)
            {
                for (int i = 0; i < settlements.Count; i++)
                {
                    var settlement = settlements[i];
                    int rankIndex = Math.Max(0, settlement.RankIndex);
                    if (rankIndex != rank)
                    {
                        continue;
                    }

                    // Z oběžné dráhy by byla malá sídla jen šum.
                    if (camera.Zoom < WorldLod.AggregateZoom * 0.6f && rankIndex < 2 && settlements.Count > 12)
                    {
                        continue;
                    }

                    string text = SettlementText(settlement.NameIndex, settlement.RankIndex);
                    float size = BaseFontSize * Mathf.Clamp(0.85f + 0.15f * rankIndex, 0.85f, 1.6f);
                    var screen = camera.WorldToScreen(new System.Numerics.Vector2(settlement.CenterX * TileSize, settlement.CenterY * TileSize));
                    Place(text, screen.X / scale, screen.Y / scale, size, SettlementColor, centerVertically: true);
                }
            }
        }

        private void DistrictLabels(Simulation simulation, Camera2D camera, float scale, System.Numerics.Vector2 min, System.Numerics.Vector2 max)
        {
            var districts = simulation.Districts;
            for (int i = 0; i < districts.Count; i++)
            {
                var district = districts[i];
                var bounds = DistrictPainter.PixelBounds(district);
                if (bounds.Right < min.X || bounds.X > max.X || bounds.Y < min.Y || bounds.Y > max.Y)
                {
                    continue;
                }

                long key = (1L << 60) | ((long)district.TypeIndex << 32) | (uint)district.BuildingCount;
                if (!_texts.TryGetValue(key, out var text))
                {
                    text = _loc.Format("building.inDistrict", _loc[_content.Districts.Types[district.TypeIndex].NameKey], district.BuildingCount);
                    _texts[key] = text;
                }

                var screen = camera.WorldToScreen(new System.Numerics.Vector2(district.CenterX * TileSize, bounds.Y));
                Place(text, screen.X / scale, (screen.Y - 4f) / scale, BaseFontSize, DistrictColor, centerVertically: false);
            }
        }

        private void NpcLabels(Simulation simulation, Camera2D camera, float scale, System.Numerics.Vector2 min, System.Numerics.Vector2 max)
        {
            int centerX = (int)(camera.Position.X / TileSize);
            int centerY = (int)(camera.Position.Y / TileSize);
            simulation.CollectCitiesNear(centerX, centerY, NpcCityPainter.ScanRadiusTiles, _nearCities);
            foreach (var city in _nearCities)
            {
                if (!simulation.IsCityDiscovered(city))
                {
                    continue;
                }

                float wx = city.X * TileSize;
                float wy = city.Y * TileSize;
                if (simulation.TryNpcTownBounds(city.Key, out var bounds))
                {
                    wx = (bounds.MinX + bounds.MaxX + 1) * 0.5f * TileSize;
                    wy = (bounds.MinY - 1) * TileSize;
                }

                if (wx < min.X || wx > max.X || wy < min.Y || wy > max.Y)
                {
                    continue;
                }

                var state = simulation.NpcStateOf(city.Key);
                if (state.Absorbed && HasSettlementLabel(simulation, city.Key))
                {
                    continue; // pohlcené město už má jmenovku sídla
                }

                string name = _content.SettlementNames[city.NameIndex % _content.SettlementNames.Count];
                string text = name;
                if (state.Absorbed)
                {
                    long key = (2L << 60) | (uint)city.NameIndex;
                    if (!_texts.TryGetValue(key, out text!))
                    {
                        text = _loc.Format("npc.mineLabel", name);
                        _texts[key] = text;
                    }
                }

                var screen = camera.WorldToScreen(new System.Numerics.Vector2(wx, wy - 1.5f * TileSize));
                Place(text, screen.X / scale, screen.Y / scale, BaseFontSize, state.Absorbed ? NpcMineColor : NpcColor, centerVertically: false);
            }
        }

        /// <summary>Ikony divů a megastruktur z výšky (MonoGame <c>CityScaleRenderer.DrawLandmarks</c>).</summary>
        private void LandmarkIcons(Simulation simulation, Camera2D camera, float scale)
        {
            if ((simulation.BuildingRevision != _landmarksRevision || _atlas.Revision != _landmarksAtlasRevision)
                && _frame - _landmarksFrame >= LandmarkRefreshFrames)
            {
                _landmarksRevision = simulation.BuildingRevision;
                _landmarksAtlasRevision = _atlas.Revision;
                _landmarksFrame = _frame;
                _landmarks.Clear();
                var buildings = simulation.Buildings;
                for (int i = 0; i < buildings.Length; i++)
                {
                    var def = _content.Buildings[buildings[i].DefIndex];
                    if (!buildings[i].IsComplete || (def.Category != "monument" && def.Category != "megastructure"))
                    {
                        continue;
                    }

                    var landmark = _atlas.Get("building." + def.Id);
                    if (landmark == null)
                    {
                        continue;
                    }

                    _landmarks.Add((landmark, new System.Numerics.Vector2(
                        (buildings[i].X + def.FootprintWidth * 0.5f) * TileSize,
                        (buildings[i].Y + def.FootprintHeight * 0.5f) * TileSize)));
                }
            }

            for (int i = 0; i < _landmarks.Count; i++)
            {
                var (sprite, world) = _landmarks[i];
                var screen = camera.WorldToScreen(world);
                if (screen.X < -LandmarkIconSize || screen.Y < -LandmarkIconSize
                    || screen.X > camera.ViewportWidth + LandmarkIconSize || screen.Y > camera.ViewportHeight + LandmarkIconSize)
                {
                    continue;
                }

                float height = LandmarkIconSize * sprite.rect.height / Mathf.Max(1f, sprite.rect.width);
                var icon = NextIcon();
                icon.style.backgroundImage = new StyleBackground(sprite);
                icon.style.left = (screen.X - LandmarkIconSize / 2f) / scale;
                icon.style.top = (screen.Y - height + LandmarkIconSize / 3f) / scale;
                icon.style.width = LandmarkIconSize / scale;
                icon.style.height = height / scale;
            }
        }

        private void Population(Simulation simulation, Camera2D camera, float scale)
        {
            if (simulation.Population != _populationShown)
            {
                _populationShown = simulation.Population;
                _population.text = CivDle.Core.Numbers.Format(simulation.Population);
            }

            _population.style.display = DisplayStyle.Flex;
            _population.style.left = camera.ViewportWidth * 0.5f / scale;
            _population.style.top = (camera.ViewportHeight * 0.16f - 10f) / scale;

            // Nad nově přidanými popisky; přeřazovat každý snímek by hýbalo
            // hierarchií (a layoutem) i tehdy, když už vpředu je.
            if (_layer.IndexOf(_population) != _layer.childCount - 1)
            {
                _population.BringToFront();
            }
        }

        private string SettlementText(int nameIndex, int rankIndex)
        {
            long key = ((long)(rankIndex + 1) << 32) | (uint)nameIndex;
            if (_texts.TryGetValue(key, out var text))
            {
                return text;
            }

            text = _content.SettlementNames[nameIndex];
            if (_content.SettlementRanks.At(rankIndex) is { } rank)
            {
                text = $"{text} · {_loc[rank.NameKey]}";
            }

            _texts[key] = text;
            return text;
        }

        private void Place(string text, float x, float y, float fontSize, Color color, bool centerVertically)
        {
            // Odhad rozměru stačí na „vejde se, nebo ne"; skutečný layout by
            // byl o snímek pozadu.
            float width = CivDle.Logic.Scene.LabelPlacer.EstimateWidth(text, fontSize);
            float height = CivDle.Logic.Scene.LabelPlacer.EstimateHeight(fontSize);
            if (!_placer.TryPlace(x - width * 0.5f, centerVertically ? y - height * 0.5f : y - height, width, height))
            {
                return;
            }

            Label label;
            if (_used < _labels.Count)
            {
                label = _labels[_used];
            }
            else
            {
                label = new Label { pickingMode = PickingMode.Ignore };
                label.style.position = Position.Absolute;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.whiteSpace = WhiteSpace.NoWrap;
                label.style.textShadow = new TextShadow { offset = Vector2.one, color = new Color(0f, 0f, 0f, 0.75f) };
                label.style.marginLeft = 0;
                label.style.marginTop = 0;
                label.style.paddingLeft = 0;
                label.style.paddingTop = 0;
                _layer.Add(label);
                _labels.Add(label);
            }

            _used++;
            if (!ReferenceEquals(label.text, text))
            {
                label.text = text;
            }

            label.style.display = DisplayStyle.Flex;
            label.style.fontSize = fontSize;
            label.style.color = color;
            label.style.left = x;
            label.style.top = y;
            label.style.translate = new Translate(Length.Percent(-50), Length.Percent(centerVertically ? -50 : -100));
        }

        private VisualElement NextIcon()
        {
            if (_iconsUsed < _icons.Count)
            {
                var existing = _icons[_iconsUsed++];
                existing.style.display = DisplayStyle.Flex;
                return existing;
            }

            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.style.position = Position.Absolute;
            icon.style.backgroundSize = new BackgroundSize(Length.Percent(100), Length.Percent(100));
            _layer.Add(icon);
            _icons.Add(icon);
            _iconsUsed++;
            return icon;
        }

        private static void Hide(VisualElement element)
        {
            if (element.style.display != DisplayStyle.None)
            {
                element.style.display = DisplayStyle.None;
            }
        }

        private static bool HasSettlementLabel(Simulation simulation, long cityKey)
        {
            if (!simulation.TryNpcTownBounds(cityKey, out var bounds))
            {
                return false;
            }

            var settlements = simulation.Settlements;
            for (int i = 0; i < settlements.Count; i++) // for, ne foreach: výčet přes rozhraní by alokoval
            {
                var settlement = settlements[i];
                if (settlement.CenterX >= bounds.MinX && settlement.CenterX <= bounds.MaxX + 1
                    && settlement.CenterY >= bounds.MinY && settlement.CenterY <= bounds.MaxY + 1)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
