using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Audio;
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
/// <para>Drží bazény <see cref="Bursts"/> (třísky, prach), <see cref="Pulse"/>
/// (odezva na práci simulace), <see cref="Texts"/> (plovoucí popisky),
/// <see cref="Fireworks"/> (salva nad městem při milníku) a <see cref="Laser"/>
/// (orbitální paprsek). Engine je jen kreslí; přístupnostní volba „omezit
/// pohyb" je vypne všechny najednou (<see cref="Enabled"/>).</para>
///
/// <para>Zvuk patří k odezvě (<see cref="Sounds"/>): seknutí, žuchnutí
/// a cinknutí zní ve stejné chvíli jako v MonoGame. „Omezit pohyb" vypne
/// efekty, zvuk ne — je to přístupnost pro oči, ne pro uši.</para>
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
    private int _salvos;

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

    /// <summary>Ohňostroj nad městem (milníky).</summary>
    public Fireworks Fireworks { get; } = new();

    /// <summary>Orbitální těžební paprsek.</summary>
    public OrbitalLaser Laser { get; } = new();

    /// <summary>Kudy zní odezva; bez zvukového zařízení (a v testech) ticho.</summary>
    public IGameSounds Sounds { get; set; } = SilentSounds.Instance;

    /// <summary>Efekty zapnuté? (Vypíná je „omezit pohyb".)</summary>
    public bool Enabled
    {
        get => Bursts.Enabled;
        set
        {
            Bursts.Enabled = value;
            Pulse.Enabled = value;
            Texts.Enabled = value;
            Fireworks.Enabled = value;
            Laser.Enabled = value;
            if (!value)
            {
                Fireworks.Clear();
                Laser.Clear();
            }
        }
    }

    /// <summary>Posune všechny efekty (herní čas — při pauze stojí).</summary>
    public void Update(float dt)
    {
        Bursts.Update(dt);
        Pulse.Update(dt);
        Texts.Update(dt);
        Fireworks.Update(dt);
        Laser.Update(dt);
    }

    /// <summary>
    /// Odezva na událost simulace: pulz města pro všechno, ohňostroj nad
    /// těžištěm města při milníku, hlína a voda pro přetvořenou dlaždici.
    /// Vrací <c>true</c>, když se něco přetvořilo (zvuk se pak zahraje jednou
    /// za snímek, ne stokrát).
    /// </summary>
    public bool OnVisualEvent(in VisualEvent visualEvent)
    {
        Pulse.Spawn(visualEvent);
        float x = (visualEvent.X + 0.5f) * TileSize;
        float y = (visualEvent.Y + 0.5f) * TileSize;
        switch (visualEvent.Kind)
        {
            case VisualEventKind.MilestoneReached:
                // Seed z místa a pořadí salvy: dvě salvy po sobě vypadají jinak.
                Fireworks.Burst(x, y, Seed(visualEvent.X, visualEvent.Y, ++_salvos));
                return false;

            case VisualEventKind.Terraformed:
                // Zásah do krajiny mění jen barvu dlaždice — bez efektu není poznat, že proběhl.
                Bursts.SpawnBurst(x, y, UiPalette.TextBright, 12, 40f, 150f);
                Bursts.SpawnBurst(x, y, UiPalette.Accent, 6, 30f, 110f);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Všechny události simulace od minulého snímku. Seknutí za přetvořenou
    /// krajinu zazní jednou za dávku: tažením se přetvoří stovky dlaždic naráz
    /// a stovka zvuků přes sebe je rána, ne zpětná vazba.
    /// </summary>
    public void OnVisualEvents(VisualEventQueue events)
    {
        bool terraformed = false;
        for (int i = 0; i < events.Count; i++)
        {
            terraformed |= OnVisualEvent(events[i]);
        }

        if (terraformed)
        {
            Sounds.PlayChop();
        }
    }

    /// <summary>Paprsek míří na dlaždici (každý snímek, kdy hráč drží tlačítko).</summary>
    public void AimLaser(int tileX, int tileY) => Laser.Aim((tileX + 0.5f) * TileSize, (tileY + 0.5f) * TileSize);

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

        if (added > 0)
        {
            Sounds.PlayPlace(); // jedno žuchnutí za snímek, i když guvernér postavil pět domů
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
                Sounds.PlayChime();
                break;

            case HarvestOutcome.Crit:
                // Krit cinkne — aktivní klikání se má vyplatit i uchu.
                Texts.Add(x, y, _loc.Format("hud.crit", amount), UiPalette.TextBright);
                Bursts.SpawnBurst(x, y, UiPalette.TextBright, 20, 60f, 200f);
                Sounds.PlayChime();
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

        Sounds.PlayChop();
        if (felled)
        {
            // Payoff: strom spadl → velký výbuch třísek + žuchnutí.
            Bursts.SpawnBurst(x, y, biomeColor, 26, 60f, 240f);
            Bursts.SpawnBurst(x, y, resourceColor, 12, 45f, 160f);
            Sounds.PlayPlace();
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
        Sounds.PlayChime();
    }

    /// <summary>
    /// Modlitba pronesená na mapu (převod <c>ShowPrayerOutcome</c>
    /// a <c>ShowStrikeImpact</c> z MonoGame): popisek nad místem kliku,
    /// a když rána dopadla — i vedle — podívaná tam, kam spadla. Bez ní
    /// vypadal i úspěšný meteorit na prázdné pláni, jako by se nestalo nic.
    /// </summary>
    /// <returns>Síla otřesu kamery (0 = žádný); kameru drží engine.</returns>
    public float OnPrayer(Simulation simulation, string effect, PrayerOutcome outcome, float clickX, float clickY)
    {
        if (PrayerTargeting.OutcomeToast(outcome, out string key, out var color))
        {
            Texts.Add(clickX, clickY, _loc[key], color);
        }

        if (outcome == PrayerOutcome.Answered)
        {
            Bursts.SpawnBurst(clickX, clickY, UiPalette.TextBright, 20, 60f, 190f);
            Sounds.PlayChime();
        }

        if (outcome is not (PrayerOutcome.Answered or PrayerOutcome.Strayed))
        {
            return 0f;
        }

        // Podívaná patří TAM, KAM to spadlo — u minutí jinam, než kam hráč
        // klikl. Kráter bez výbuchu na svém místě vypadá jako chyba hry.
        var (hitX, hitY) = simulation.LastStrikeTile;
        float x = (hitX + 0.5f) * TileSize;
        float y = (hitY + 0.5f) * TileSize;
        switch (effect)
        {
            case "smite_meteor":
                // Tři vrstvy: záblesk, ohnivá koule, sloup hlíny a kouře. Jedna
                // dávka jisker vypadala jako klepnutí do země, ne kámen z vesmíru.
                Bursts.SpawnBurst(x, y, Rgba.White, 40, 200f, 700f);
                Bursts.SpawnBurst(x, y, UiPalette.TextBright, 80, 140f, 560f);
                Bursts.SpawnBurst(x, y, UiPalette.Bad, 90, 90f, 430f);
                Bursts.SpawnBurst(x, y, new Rgba(70, 60, 55), 70, 30f, 240f);
                Bursts.SpawnBurst(x, y, UiPalette.Good, 30, 20f, 130f); // zelený spad
                Fireworks.Burst(x, y, Seed(hitX, hitY, ++_salvos));
                Sounds.PlayPlace();
                return 22f;

            case "smite_flood":
                Bursts.SpawnBurst(x, y, UiPalette.Accent, 90, 60f, 380f);
                Bursts.SpawnBurst(x, y, UiPalette.Accent, 50, 30f, 200f);
                Sounds.PlayPlace();
                return 10f;

            case "smite_blight":
                Bursts.SpawnBurst(x, y, new Rgba(150, 130, 70), 45, 30f, 200f);
                Sounds.PlayPlace();
                return 0f;

            case "bless_regrow":
                Bursts.SpawnBurst(x, y, UiPalette.Good, 45, 40f, 240f);
                return 0f;

            case "bless_reveal":
                Bursts.SpawnBurst(x, y, UiPalette.Accent, 40, 60f, 300f);
                return 0f;

            case "bless_festival":
                Fireworks.Burst(x, y, Seed(hitX, hitY, ++_salvos));
                return 0f;

            default:
                return 0f;
        }
    }

    private static int Seed(int x, int y, int salvo)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + salvo * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return (int)(h ^ (h >> 16));
        }
    }

    /// <summary>
    /// Klik na karavanu = doprovod: popisek nad vozem a jiskry. Když ji veze
    /// kamarád, řekne se to jménem — je to jediné místo, kde se ve hře objeví
    /// jiný člověk, nemá zapadnout.
    /// </summary>
    /// <param name="friendName">Kdo karavanu veze, nebo <c>null</c>.</param>
    public void OnEscort(float worldX, float worldY, string? friendName = null)
    {
        string text = friendName is null ? _loc["hud.escort"] : _loc.Format("hud.escortFriend", friendName);
        Texts.Add(worldX, worldY - TileSize * 0.5f, text, UiPalette.TextBright);
        Bursts.SpawnBurst(worldX, worldY, UiPalette.TextBright, 8, 40f, 130f);
    }

    /// <summary>Klik na obyvatele: nad hlavou mu naskočí myšlenka (svět reaguje na dotek).</summary>
    public void OnCitizenPoked(float worldX, float worldY) =>
        Texts.Add(worldX, worldY - TileSize * 0.4f, _loc[ThoughtKeys[_random.Next(ThoughtKeys.Length)]], Rgba.White);

    private static readonly string[] ThoughtKeys =
    {
        "citizen.thought1", "citizen.thought2", "citizen.thought3", "citizen.thought4", "citizen.thought5",
    };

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
