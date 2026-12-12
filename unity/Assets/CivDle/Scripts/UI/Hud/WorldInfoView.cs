#nullable enable
using CivDle.Logic.Scene;
using CivDle.Logic.Ui.Hud;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Karta města vpravo nahoře: nadpisem jméno největšího sídla, pod ním
    /// lidé s ikonou a měřítko (jen jméno, bez slova „měřítko"), nálada
    /// s obličejem, éra a kam vede; pod čarou jen to, co se právě týká
    /// (pískoviště, obrana, body prestiže, proud, počasí, jev světa,
    /// nástroje, smog). Roční období a čas jsou nad minimapou
    /// (<see cref="ClockView"/>), terén pod kurzorem ukazuje bublina u kurzoru.
    ///
    /// <para>Pravidla řádků jsou v <see cref="HudText"/>; tady se jen přepisují
    /// popisky a ikony - text i obrázek se mění jen při změně.</para>
    /// </summary>
    public sealed class WorldInfoView
    {
        private readonly HudContext _hud;
        private readonly VisualElement _block;
        private readonly Label _cityName;
        private readonly VisualElement _populationIcon;
        private readonly Label _population;
        private readonly Label _tier;
        private readonly VisualElement _happinessRow;
        private readonly VisualElement _happinessIcon;
        private readonly Label _happiness;
        private readonly Label _era;
        private readonly Label _eraNext;
        private readonly Label _sandbox;
        private readonly Label _frontier;
        private readonly Label _currency;
        private readonly Label _power;
        private readonly Label _weather;
        private readonly Label _hazard;
        private readonly Label _tools;
        private readonly Label _pollution;
        private string _populationTip = string.Empty;
        private string _tierTip = string.Empty;
        private string _happinessTip = string.Empty;
        private string? _moodIcon;

        public WorldInfoView(HudContext hud, VisualElement root)
        {
            _hud = hud;
            _block = root.Q<VisualElement>("right-top");
            _cityName = root.Q<Label>("city-name");
            _populationIcon = root.Q<VisualElement>("population-icon");
            _population = root.Q<Label>("population");
            _tier = root.Q<Label>("tier");
            _happinessRow = root.Q<VisualElement>("happiness-row");
            _happinessIcon = root.Q<VisualElement>("happiness-icon");
            _happiness = root.Q<Label>("happiness");
            _era = root.Q<Label>("era");
            _eraNext = root.Q<Label>("era-next");
            _sandbox = root.Q<Label>("sandbox");
            _frontier = root.Q<Label>("frontier");
            _currency = root.Q<Label>("currency");
            _power = root.Q<Label>("power");
            _weather = root.Q<Label>("weather");
            _hazard = root.Q<Label>("hazard");
            _tools = root.Q<Label>("tools");
            _pollution = root.Q<Label>("pollution");

            SetIcon(_populationIcon, "ui.population");

            var loc = hud.Ui.Loc;
            var tips = hud.Ui.Tooltips;
            tips.Attach(_cityName, () => loc["tip.settlements"]);
            tips.Attach(_population, () => _populationTip);
            tips.Attach(_tier, () => _tierTip.Length > 0 ? loc["tip.tier"] + "\n" + _tierTip : loc["tip.tier"]);
            tips.Attach(_happiness, () => _happinessTip.Length > 0 ? loc["tip.happiness"] + "\n" + _happinessTip : loc["tip.happiness"]);
            tips.Attach(_sandbox, () => loc["tip.sandbox"]);
            tips.Attach(_frontier, () => loc["tip.frontier"]);
            tips.Attach(_era, () => loc["tip.era"]);
            tips.Attach(_eraNext, () => loc["tip.eraNext"]);
            tips.Attach(_currency, () => loc["tip.prestigeCurrency"]);
            tips.Attach(_power, () => loc["tip.power"]);
            tips.Attach(_weather, () => loc["tip.weather"]);
            tips.Attach(_tools, () => loc["tip.tools"]);
            tips.Attach(_pollution, () => loc["tip.pollution"]);
        }

        /// <summary>Spodek karty i s rychlostí hry v souřadnicích HUD — pod ním začínají zprávy.</summary>
        public float Bottom => _block.layout.yMax;

        /// <summary>Blok karty a rychlosti — rozvržení zpráv se k němu přichytí.</summary>
        public VisualElement Panel => _block;

        /// <summary>Lidé a bydlení - mění se často, proto zvlášť od pomalých řádků.</summary>
        public void RefreshPopulation()
        {
            var line = HudText.Population(_hud.Ui.Loc, _hud.Simulation);
            _populationTip = line.Tooltip ?? string.Empty;
            HudViews.Apply(_population, line);
        }

        /// <summary>Přepíše řádky (několikrát za sekundu — mění se pomalu).</summary>
        public void Refresh(bool isDemo)
        {
            var sim = _hud.Simulation;
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            string name = HudText.CityName(loc, sim);
            if (_cityName.text != name)
            {
                _cityName.text = name;
            }

            var tier = HudText.Tier(content, loc, sim, isDemo);
            _tierTip = tier.Tooltip ?? string.Empty;
            HudViews.Apply(_tier, tier);

            var happiness = HudText.Happiness(content, loc, sim);
            _happinessTip = happiness.Tooltip ?? string.Empty;
            HudViews.Apply(_happiness, happiness);
            _happinessRow.style.display = happiness.IsVisible ? DisplayStyle.Flex : DisplayStyle.None;
            string mood = HudText.MoodIcon(sim);
            if (mood != _moodIcon)
            {
                _moodIcon = mood;
                SetIcon(_happinessIcon, mood);
            }

            HudViews.Apply(_era, HudText.Era(content, loc, sim));
            HudViews.Apply(_eraNext, HudText.NextEra(content, loc, sim));
            HudViews.Apply(_sandbox, HudText.Sandbox(loc, sim));
            HudViews.Apply(_frontier, HudText.Frontier(loc, sim));
            HudViews.Apply(_currency, HudText.Currencies(loc, sim));
            HudViews.Apply(_power, HudText.Power(loc, sim));
            HudViews.Apply(_weather, HudText.Weather(content, loc, sim));
            HudViews.Apply(_hazard, HudText.Hazard(content, loc, sim));
            HudViews.Apply(_tools, HudText.Tools(content, loc, sim));
            HudViews.Apply(_pollution, HudText.Pollution(loc, sim));
            RefreshPopulation();
        }

        private void SetIcon(VisualElement element, string id) =>
            element.style.backgroundImage = _hud.Ui.Icon(id) is { } sprite ? new StyleBackground(sprite) : StyleKeyword.None;

        /// <summary>Dlaždice pod kurzorem z pozice myši.</summary>
        public static (int X, int Y) TileUnder(Camera2D camera, System.Numerics.Vector2 pointer)
        {
            var world = camera.ScreenToWorld(pointer);
            return ((int)System.MathF.Floor(world.X / BuildingGeometry.TileSize), (int)System.MathF.Floor(world.Y / BuildingGeometry.TileSize));
        }
    }

    /// <summary>
    /// Nad minimapou: ikona a jméno ročního období a den s časem. Dřív dva
    /// řádky v kartě města; tady jsou u mapy, kde je hráč při pohledu na
    /// svět stejně má na očích.
    /// </summary>
    public sealed class ClockView
    {
        private readonly HudContext _hud;
        private readonly VisualElement _panel;
        private readonly VisualElement _seasonIcon;
        private readonly Label _season;
        private readonly Label _day;
        private string _seasonTip = string.Empty;
        private string? _iconId;

        public ClockView(HudContext hud, VisualElement root)
        {
            _hud = hud;
            _panel = root.Q<VisualElement>("clock");
            _seasonIcon = root.Q<VisualElement>("season-icon");
            _season = root.Q<Label>("season");
            _day = root.Q<Label>("day");
            var loc = hud.Ui.Loc;
            hud.Ui.Tooltips.Attach(_season, () => _seasonTip);
            hud.Ui.Tooltips.Attach(_day, () => loc["tip.day"]);
        }

        /// <summary>Panel hodin (rozvržení pravého sloupce ho staví nad minimapu).</summary>
        public VisualElement Panel => _panel;

        public void Refresh()
        {
            var sim = _hud.Simulation;
            var content = _hud.Ui.Content;
            var loc = _hud.Ui.Loc;
            var season = HudText.Season(loc, sim);
            _seasonTip = season.Tooltip ?? string.Empty;
            HudViews.Apply(_season, content.Seasons.IsEnabled ? season : HudLine.Hidden);
            string? icon = content.Seasons.IsEnabled ? HudText.SeasonIcon(sim) : null;
            if (icon != _iconId)
            {
                _iconId = icon;
                _seasonIcon.style.display = icon != null ? DisplayStyle.Flex : DisplayStyle.None;
                _seasonIcon.style.backgroundImage = icon != null && _hud.Ui.Icon(icon) is { } sprite ? new StyleBackground(sprite) : StyleKeyword.None;
            }

            HudViews.Apply(_day, HudText.Day(loc, sim));
        }
    }
}
