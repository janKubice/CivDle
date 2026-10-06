#nullable enable
using CivDle.Logic.Scene;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Pravý horní panel se stavem světa: pískoviště, obrana, éra a kam
    /// vede, měřítko, měny prestiže, proud, počasí, jev světa, období,
    /// nástroje, smog, spokojenost, den a terén pod kurzorem. Pravidla řádků
    /// jsou v <see cref="HudText"/>; tady se jen přepisují popisky.
    /// </summary>
    public sealed class WorldInfoView
    {
        private readonly HudContext _hud;
        private readonly VisualElement _panel;
        private readonly Label _sandbox;
        private readonly Label _frontier;
        private readonly Label _era;
        private readonly Label _eraNext;
        private readonly Label _tier;
        private readonly Label _currency;
        private readonly Label _power;
        private readonly Label _weather;
        private readonly Label _hazard;
        private readonly Label _season;
        private readonly Label _tools;
        private readonly Label _pollution;
        private readonly Label _happiness;
        private readonly Label _day;
        private readonly Label _cursor;
        private string _seasonTip = string.Empty;
        private string _happinessTip = string.Empty;
        private int _cursorX = int.MinValue;
        private int _cursorY = int.MinValue;
        private int _cursorRevision = -1;

        public WorldInfoView(HudContext hud, VisualElement root)
        {
            _hud = hud;
            _panel = root.Q<VisualElement>("world-info");
            _sandbox = root.Q<Label>("sandbox");
            _frontier = root.Q<Label>("frontier");
            _era = root.Q<Label>("era");
            _eraNext = root.Q<Label>("era-next");
            _tier = root.Q<Label>("tier");
            _currency = root.Q<Label>("currency");
            _power = root.Q<Label>("power");
            _weather = root.Q<Label>("weather");
            _hazard = root.Q<Label>("hazard");
            _season = root.Q<Label>("season");
            _tools = root.Q<Label>("tools");
            _pollution = root.Q<Label>("pollution");
            _happiness = root.Q<Label>("happiness");
            _day = root.Q<Label>("day");
            _cursor = root.Q<Label>("cursor");

            var loc = hud.Ui.Loc;
            var tips = hud.Ui.Tooltips;
            tips.Attach(_sandbox, () => loc["tip.sandbox"]);
            tips.Attach(_frontier, () => loc["tip.frontier"]);
            tips.Attach(_era, () => loc["tip.era"]);
            tips.Attach(_eraNext, () => loc["tip.eraNext"]);
            tips.Attach(_tier, () => loc["tip.tier"]);
            tips.Attach(_currency, () => loc["tip.prestigeCurrency"]);
            tips.Attach(_power, () => loc["tip.power"]);
            tips.Attach(_weather, () => loc["tip.weather"]);
            tips.Attach(_season, () => _seasonTip);
            tips.Attach(_tools, () => loc["tip.tools"]);
            tips.Attach(_pollution, () => loc["tip.pollution"]);
            tips.Attach(_happiness, () => _happinessTip.Length > 0 ? loc["tip.happiness"] + "\n" + _happinessTip : loc["tip.happiness"]);
            tips.Attach(_day, () => loc["tip.day"]);
        }

        /// <summary>Spodek panelu v souřadnicích HUD — pod ním začínají zprávy.</summary>
        public float Bottom => _panel.layout.yMax;

        /// <summary>Panel — rozvržení zpráv se k němu přichytí.</summary>
        public VisualElement Panel => _panel;

        /// <summary>Přepíše řádky (několikrát za sekundu — mění se pomalu).</summary>
        public void Refresh(bool isDemo)
        {
            var sim = _hud.Simulation;
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            HudViews.Apply(_sandbox, HudText.Sandbox(loc, sim));
            HudViews.Apply(_frontier, HudText.Frontier(loc, sim));
            HudViews.Apply(_era, HudText.Era(content, loc, sim));
            HudViews.Apply(_eraNext, HudText.NextEra(content, loc, sim));
            HudViews.Apply(_tier, HudText.Tier(content, loc, sim, isDemo));
            HudViews.Apply(_currency, HudText.Currencies(loc, sim));
            HudViews.Apply(_power, HudText.Power(loc, sim));
            HudViews.Apply(_weather, HudText.Weather(content, loc, sim));
            HudViews.Apply(_hazard, HudText.Hazard(content, loc, sim));

            var season = HudText.Season(loc, sim);
            _seasonTip = season.Tooltip ?? string.Empty;
            HudViews.Apply(_season, content.Seasons.IsEnabled ? season : HudLine.Hidden);
            HudViews.Apply(_tools, HudText.Tools(content, loc, sim));
            HudViews.Apply(_pollution, HudText.Pollution(loc, sim));

            var happiness = HudText.Happiness(content, loc, sim);
            _happinessTip = happiness.Tooltip ?? string.Empty;
            HudViews.Apply(_happiness, happiness);
            HudViews.Apply(_day, HudText.Day(loc, sim));
        }

        /// <summary>Terén pod kurzorem — jen při změně dlaždice (nebo terénu).</summary>
        public void RefreshCursor(int tileX, int tileY)
        {
            var sim = _hud.Simulation;
            if (tileX == _cursorX && tileY == _cursorY && sim.TerrainRevision == _cursorRevision)
            {
                return;
            }

            _cursorX = tileX;
            _cursorY = tileY;
            _cursorRevision = sim.TerrainRevision;
            HudViews.Apply(_cursor, HudText.Cursor(_hud.Ui.Content, _hud.Ui.Loc, sim, tileX, tileY));
        }

        /// <summary>Dlaždice pod kurzorem z pozice myši.</summary>
        public static (int X, int Y) TileUnder(Camera2D camera, System.Numerics.Vector2 pointer)
        {
            var world = camera.ScreenToWorld(pointer);
            return ((int)System.MathF.Floor(world.X / BuildingGeometry.TileSize), (int)System.MathF.Floor(world.Y / BuildingGeometry.TileSize));
        }
    }
}
