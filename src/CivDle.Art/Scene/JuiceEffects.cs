using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;

namespace CivDle.Art.Scene;

/// <summary>
/// „Juice" (game-feel-wow.md) — co se má ve světě stát, když se něco
/// povede: třísky a „+2" po kliku, velký výbuch po pádu stromu, prach
/// dopadu nové stavby, hlína po přetvoření krajiny, jiskry z výroby.
/// Převod spouštěčů z MonoGame <c>GameplayScreen</c> (<c>UpdateHarvest</c>,
/// <c>LaserHitFeedback</c>, <c>EmitNewBuildingJuice</c>,
/// <c>CollectFeedback</c>) na jedno místo bez enginu.
///
/// <para>Drží tři bazény: <see cref="Bursts"/> (třísky, prach),
/// <see cref="Pulse"/> (odezva na práci simulace) a <see cref="Texts"/>
/// (plovoucí popisky). Engine je jen kreslí; přístupnostní volba „omezit
/// pohyb" je vypne všechny najednou (<see cref="Enabled"/>).</para>
///
/// <para>Texty „+N" se drží v cache — žádné skládání řetězců při kliku.</para>
/// </summary>
public sealed class JuiceEffects
{
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Localization _loc;
    private readonly Dictionary<long, string> _popupTexts = new();
    private readonly Random _random;
    private int _knownBuildings = -1;

    public JuiceEffects(GameContent content, Localization loc, int seed = 0x7E1CE)
    {
        _content = content;
        _loc = loc;
        _random = new Random(seed);
        Bursts = new BurstParticles(seed ^ 0x1B);
        Pulse = new CityPulse(content, seed ^ 0x2C);
    }

    /// <summary>Třísky a prach.</summary>
    public BurstParticles Bursts { get; }

    /// <summary>Jiskry z výroby a naskočení staveb.</summary>
    public CityPulse Pulse { get; }

    /// <summary>Plovoucí popisky.</summary>
    public FloatingTexts Texts { get; } = new();

    /// <summary>Efekty zapnuté? (Vypíná je „omezit pohyb".)</summary>
    public bool Enabled
    {
        get => Bursts.Enabled;
        set
        {
            Bursts.Enabled = value;
            Pulse.Enabled = value;
            Texts.Enabled = value;
        }
    }

    /// <summary>Posune všechny efekty (herní čas — při pauze stojí).</summary>
    public void Update(float dt)
    {
        Bursts.Update(dt);
        Pulse.Update(dt);
        Texts.Update(dt);
    }

    /// <summary>
    /// Odezva na událost simulace: pulz města pro všechno, hlína a voda
    /// navíc pro přetvořenou dlaždici. Vrací <c>true</c>, když se něco
    /// přetvořilo (zvuk se pak zahraje jednou za snímek, ne stokrát).
    /// </summary>
    public bool OnVisualEvent(in VisualEvent visualEvent)
    {
        Pulse.Spawn(visualEvent);
        if (visualEvent.Kind != VisualEventKind.Terraformed)
        {
            return false;
        }

        // Zásah do krajiny mění jen barvu dlaždice — bez efektu není poznat, že proběhl.
        float x = (visualEvent.X + 0.5f) * TileSize;
        float y = (visualEvent.Y + 0.5f) * TileSize;
        Bursts.SpawnBurst(x, y, UiPalette.TextBright, 12, 40f, 150f);
        Bursts.SpawnBurst(x, y, UiPalette.Accent, 6, 30f, 110f);
        return true;
    }

    /// <summary>
    /// Prach dopadu pro každou nově vzniklou budovu — ruční stavba i guvernér
    /// (pozná se růstem počtu budov). První volání si jen zapamatuje stav,
    /// ať načtené město nevybuchne prachem celé najednou.
    /// </summary>
    /// <returns>Kolik budov přibylo (zvuk dopadu, když nějaká).</returns>
    public int OnBuildingsChanged(Simulation simulation)
    {
        var buildings = simulation.Buildings;
        if (_knownBuildings < 0 || buildings.Length < _knownBuildings)
        {
            _knownBuildings = buildings.Length;
            return 0;
        }

        int added = buildings.Length - _knownBuildings;
        for (int i = _knownBuildings; i < buildings.Length; i++)
        {
            ref readonly var building = ref buildings[i];
            var def = _content.Buildings[building.DefIndex];
            float x = (building.X + def.FootprintWidth * 0.5f) * TileSize;
            float y = (building.Y + def.FootprintHeight * 0.5f) * TileSize;
            Bursts.SpawnBurst(x, y, UiPalette.Text, 14, 50f, 170f); // prach dopadu
            Bursts.SpawnBurst(x, y, def.MapColor.ToRgba(), 6, 40f, 120f);
        }

        _knownBuildings = buildings.Length;
        return added;
    }

    /// <summary>
    /// Ruční sběr: popisek výnosu (krit a úlovek větší), kombo nad ním
    /// a třísky — po pádu stromu velký výbuch.
    /// </summary>
    /// <param name="felled">Strom po tomhle kliku spadl.</param>
    public void OnHarvest(Simulation simulation, int tileX, int tileY, int resourceIndex, int amount, HarvestOutcome outcome, bool felled)
    {
        float x = (tileX + 0.5f) * TileSize;
        float y = (tileY + 0.5f) * TileSize;
        var resourceColor = _content.Resources[resourceIndex].MapColor.ToRgba();
        var biomeColor = _content.Biomes[simulation.BiomeAt(tileX, tileY)].MapColor.ToRgba();

        switch (outcome)
        {
            case HarvestOutcome.Jackpot:
                // Úlovek života: největší oslava, jakou hra má.
                Texts.Add(x, y, _loc.Format("hud.jackpot", amount), UiPalette.Accent);
                Bursts.SpawnBurst(x, y, UiPalette.Accent, 48, 80f, 340f);
                Bursts.SpawnBurst(x, y, UiPalette.TextBright, 24, 40f, 180f);
                break;

            case HarvestOutcome.Crit:
                Texts.Add(x, y, _loc.Format("hud.crit", amount), UiPalette.TextBright);
                Bursts.SpawnBurst(x, y, UiPalette.TextBright, 20, 60f, 200f);
                break;

            default:
                Texts.Add(x, y, PopupText(resourceIndex, amount), resourceColor);
                break;
        }

        // Kombo až od druhého kliku v řadě — u prvního by „×1" jen mátlo.
        int streak = simulation.ComboStreak;
        if (streak > 1)
        {
            Texts.Add(
                x, y - TileSize * 0.7f,
                _loc.Format("hud.combo", streak),
                Rgba.Lerp(UiPalette.TextBright, UiPalette.Bad, Math.Min(1f, (streak - 1) / 10f)));
        }

        if (felled)
        {
            // Payoff: strom spadl → velký výbuch třísek.
            Bursts.SpawnBurst(x, y, biomeColor, 26, 60f, 240f);
            Bursts.SpawnBurst(x, y, resourceColor, 12, 45f, 160f);
        }
        else
        {
            Bursts.SpawnBurst(x, y, biomeColor, 8, 45f, 150f);
            Bursts.SpawnBurst(x, y, resourceColor, 4, 35f, 110f);
        }
    }

    /// <summary>
    /// Jeden zásah paprsku — střídmější než klik: při osmi zásazích za sekundu
    /// by plné popisky byly nečitelná kaše, proto číslo jen občas.
    /// </summary>
    public void OnLaserHit(int tileX, int tileY, int resourceIndex, int amount)
    {
        float x = (tileX + 0.5f) * TileSize;
        float y = (tileY + 0.5f) * TileSize;
        var color = _content.Resources[resourceIndex].MapColor.ToRgba();
        Bursts.SpawnBurst(x, y, color, 4, 40f, 130f);
        if (_random.Next(4) == 0)
        {
            Texts.Add(x, y, PopupText(resourceIndex, amount), color);
        }
    }

    /// <summary>
    /// Posbíraná odměna (skrýš, bublina, zlatý úlovek): popisek „+N surovina"
    /// a jiskry. Záporný index = slavnost místo surovin (zlatý fénix).
    /// </summary>
    public void OnCollected(float worldX, float worldY, int resourceIndex, int amount)
    {
        string text = resourceIndex < 0
            ? _loc["golden.festival"]
            : $"+{amount} {_loc[_content.Resources[resourceIndex].NameKey]}";
        Texts.Add(worldX, worldY, text, UiPalette.TextBright);
        Bursts.SpawnBurst(worldX, worldY, UiPalette.TextBright, 16, 55f, 190f);
    }

    /// <summary>„+N" z cache — klik nesmí skládat řetězec.</summary>
    private string PopupText(int resourceIndex, int amount)
    {
        long key = (long)resourceIndex * 100_000_000L + amount;
        if (!_popupTexts.TryGetValue(key, out var text))
        {
            text = $"+{amount}";
            _popupTexts[key] = text;
        }

        return text;
    }
}
