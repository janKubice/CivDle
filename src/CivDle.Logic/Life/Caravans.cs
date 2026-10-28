using CivDle.Core.Sim;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Life;

/// <summary>
/// Kupecká karavana (převod MonoGame <c>CaravanSystem</c> a <c>CaravanRun</c>):
/// občas vyjede z kraje silniční sítě od spřáteleného města, dlaždici po
/// dlaždici jede k centru a na konci vyplatí nejvzácnější známou surovinu —
/// čím delší cesta a čím víc ji hráč doprovází (kliky), tím víc. Po
/// příjezdu otevře na návsi trh (<see cref="Market"/>).
///
/// <para>Kdo ji posílá, rozhoduje simulace (vztahy jsou její stav); výplatu
/// zapíše herní scéna přes <c>Simulation.CompleteCaravan</c>. Tady je jen
/// cesta a kdo veze (<see cref="Driver"/> — kamarád ze Steamu, když nějaký je).</para>
/// </summary>
public sealed class Caravans
{
    /// <summary>Po kolika sekundách vyjede další.</summary>
    public const float SpawnIntervalSeconds = 95f;

    /// <summary>Kolik dlaždic za sekundu ujede.</summary>
    public const float SpeedTilesPerSecond = 2.2f;

    /// <summary>Kdo nedojede do tolika sekund, zabloudil — odjede bez placení.</summary>
    public const float MaxLifeSeconds = 70f;

    /// <summary>Výplata za ujetou dlaždici.</summary>
    public const int PayoutPerTile = 3;

    /// <summary>Kolik přidá každý klik doprovodu.</summary>
    public const double EscortBonusPerClick = 0.15;

    /// <summary>Strop kliků doprovodu.</summary>
    public const int MaxEscortClicks = 8;

    private const float ClickRadiusTiles = 1.1f;
    private const int MinRoadTiles = 6;
    private const int ArriveDistanceSquared = 2;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly Random _random;
    private float _age;
    private float _stepTimer;
    private float _spawnTimer = SpawnIntervalSeconds * 0.4f; // první přijede dřív
    private long _cityKey;

    public Caravans(int seed = 0xCA7A)
    {
        _random = new Random(seed);
    }

    /// <summary>Je karavana na cestě (nebo čeká u města)?</summary>
    public bool IsActive { get; private set; }

    /// <summary>Dlaždice, na které stojí.</summary>
    public int TileX { get; private set; }

    /// <summary>Dlaždice, na které stojí.</summary>
    public int TileY { get; private set; }

    /// <summary>Kolik dlaždic už ujela.</summary>
    public int TilesTravelled { get; private set; }

    /// <summary>Kolikrát ji hráč doprovodil.</summary>
    public int EscortClicks { get; private set; }

    /// <summary>Jede doleva (kresba se zrcadlí).</summary>
    public bool FacingLeft { get; private set; }

    /// <summary>Kamarádi, kteří karavany vozí; výchozí nikdo (hra bez Steamu).</summary>
    public FriendRoster Friends { get; set; } = FriendRoster.Empty;

    /// <summary>
    /// Kdo veze tuhle jízdu, nebo <c>null</c> (obyčejná karavana z cizího
    /// města). Odvozený z města, které ji poslalo — po celou cestu stejný.
    /// </summary>
    public Friend? Driver => IsActive ? Friends.Pick(_cityKey) : null;

    /// <summary>Střed vozu ve světových pixelech.</summary>
    public float X => (TileX + 0.5f) * TileSize;

    /// <summary>Střed vozu ve světových pixelech.</summary>
    public float Y => (TileY + 0.5f) * TileSize;

    /// <summary>Výplata za cestu (aspoň 1, když vůbec jela).</summary>
    public int Payout =>
        TilesTravelled == 0 ? 0 : Math.Max(1, (int)Math.Round(TilesTravelled * PayoutPerTile * (1.0 + EscortClicks * EscortBonusPerClick)));

    /// <summary>Nejvzácnější známá surovina (nejmenší zaplnění skladu) — to karavana veze.</summary>
    public static int ScarcestKnownResource(Simulation simulation)
    {
        int best = -1;
        double bestRatio = double.MaxValue;
        for (int i = 0; i < simulation.ResourceCount; i++)
        {
            if (!simulation.IsResourceKnown(i))
            {
                continue;
            }

            double cap = simulation.GetStorageCap(i);
            double ratio = cap > 0 ? simulation.GetResource(i) / cap : 1.0;
            if (ratio < bestRatio)
            {
                bestRatio = ratio;
                best = i;
            }
        }

        return best;
    }

    /// <summary>Jede, nebo čeká na další výpravu.</summary>
    public void Update(float dt, Simulation simulation)
    {
        if (IsActive)
        {
            Advance(dt, simulation);
            return;
        }

        _spawnTimer -= dt;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = SpawnIntervalSeconds;
            TrySpawn(simulation);
        }
    }

    /// <summary>Klik na karavanu = doprovod (víc výplaty a karavana zezlátne).</summary>
    public bool TryEscort(float worldX, float worldY)
    {
        if (!IsActive)
        {
            return false;
        }

        float radius = ClickRadiusTiles * TileSize;
        float dx = worldX - X;
        float dy = worldY - Y;
        if (dx * dx + dy * dy > radius * radius)
        {
            return false;
        }

        EscortClicks = Math.Min(MaxEscortClicks, EscortClicks + 1);
        return true;
    }

    /// <summary>
    /// Dojela k městu? Vrátí surovinu, výplatu a město, které ji poslalo
    /// (zapsat do simulace má volající), a karavana skončí.
    /// </summary>
    public bool TryCollectArrival(Simulation simulation, out int resourceIndex, out int amount, out long cityKey)
    {
        resourceIndex = -1;
        amount = 0;
        cityKey = _cityKey;
        if (!IsActive || !HasArrived(simulation))
        {
            return false;
        }

        resourceIndex = ScarcestKnownResource(simulation);
        amount = Payout;
        IsActive = false;
        return resourceIndex >= 0 && amount > 0;
    }

    private bool HasArrived(Simulation simulation) => DistanceToCity(simulation, TileX, TileY) <= ArriveDistanceSquared;

    private void TrySpawn(Simulation simulation)
    {
        var roads = simulation.RoadTiles;
        if (roads.Count < MinRoadTiles)
        {
            return; // pár dlaždic není síť
        }

        // Start co nejdál od města: dlouhá cesta, výplata za ni stojí.
        var best = roads[0];
        long bestDistance = -1;
        for (int attempt = 0; attempt < 24; attempt++)
        {
            var candidate = roads[_random.Next(roads.Count)];
            long distance = DistanceToCity(simulation, candidate.X, candidate.Y);
            if (distance > bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        // Bez spojeného města nemá karavana odesílatele — a nevyjede.
        if (!simulation.TryPickTradeCity(out _cityKey))
        {
            return;
        }

        TileX = best.X;
        TileY = best.Y;
        TilesTravelled = 0;
        EscortClicks = 0;
        _age = 0f;
        _stepTimer = 0f;
        IsActive = true;
    }

    private void Advance(float dt, Simulation simulation)
    {
        _age += dt;
        if (_age >= MaxLifeSeconds)
        {
            IsActive = false; // zabloudila — odjede bez placení
            return;
        }

        _stepTimer -= dt;
        if (_stepTimer > 0f)
        {
            return;
        }

        _stepTimer = 1f / SpeedTilesPerSecond;
        if (HasArrived(simulation))
        {
            return; // stojí u města a čeká na vyzvednutí
        }

        if (!TryStepTowardsCity(simulation))
        {
            IsActive = false; // slepá ulička
        }
    }

    /// <summary>Krok po silnici k sousedovi, který je blíž centru.</summary>
    private bool TryStepTowardsCity(Simulation simulation)
    {
        int bestX = TileX;
        int bestY = TileY;
        long bestDistance = DistanceToCity(simulation, TileX, TileY);
        bool found = false;
        for (int i = 0; i < 4; i++)
        {
            int x = TileX + (i == 0 ? 1 : i == 1 ? -1 : 0);
            int y = TileY + (i == 2 ? 1 : i == 3 ? -1 : 0);
            if (!simulation.IsRoad(x, y))
            {
                continue;
            }

            long distance = DistanceToCity(simulation, x, y);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestX = x;
                bestY = y;
                found = true;
            }
        }

        if (!found)
        {
            return false;
        }

        FacingLeft = bestX < TileX;
        TileX = bestX;
        TileY = bestY;
        TilesTravelled++;
        return true;
    }

    private static long DistanceToCity(Simulation simulation, int x, int y)
    {
        long dx = x - simulation.CityCenterX;
        long dy = y - simulation.CityCenterY;
        return dx * dx + dy * dy;
    }
}

/// <summary>Fáze trhu.</summary>
public enum MarketPhase
{
    /// <summary>Žádný trh.</summary>
    Closed,

    /// <summary>Stánky rostou ze země.</summary>
    RaisingStalls,

    /// <summary>Obchoduje se — lidé se sbíhají.</summary>
    Trading,

    /// <summary>Balí se.</summary>
    PackingUp,
}

/// <summary>
/// Trh po karavaně (převod MonoGame <c>MarketEvent</c>): stánky na návsi
/// vyrostou, chvíli se obchoduje (lidé se sbíhají) a zase se sbalí. Dřív
/// karavana dojela a zmizela — událost bez následku; trh z ní dělá něco,
/// co má průběh.
/// </summary>
public sealed class Market
{
    /// <summary>Jak dlouho stánky rostou (s).</summary>
    public const float RaiseSeconds = 2.5f;

    /// <summary>Jak dlouho se obchoduje (s).</summary>
    public const float TradeSeconds = 45f;

    /// <summary>Jak dlouho se balí (s).</summary>
    public const float PackSeconds = 3f;

    private const int TileSize = BuildingGeometry.TileSize;

    private float _elapsed;

    /// <summary>Fáze.</summary>
    public MarketPhase Phase { get; private set; } = MarketPhase.Closed;

    /// <summary>Dlaždice návsi.</summary>
    public int TileX { get; private set; }

    /// <summary>Dlaždice návsi.</summary>
    public int TileY { get; private set; }

    /// <summary>Střed trhu ve světových pixelech.</summary>
    public (float X, float Y) Position => ((TileX + 0.5f) * TileSize, (TileY + 0.5f) * TileSize);

    /// <summary>Stojí stánky?</summary>
    public bool IsOpen => Phase != MarketPhase.Closed;

    /// <summary>Sbíhají se lidé? (Jen když se obchoduje.)</summary>
    public bool DrawsCrowd => Phase == MarketPhase.Trading;

    /// <summary>Výška stánků 0–1 (rostou ze země, zase klesnou).</summary>
    public float StallScale => Phase switch
    {
        MarketPhase.RaisingStalls => Math.Clamp(_elapsed / RaiseSeconds, 0f, 1f),
        MarketPhase.Trading => 1f,
        MarketPhase.PackingUp => 1f - Math.Clamp(_elapsed / PackSeconds, 0f, 1f),
        _ => 0f,
    };

    /// <summary>Otevře trh na dlaždici (přepíše běžící).</summary>
    public void Open(int tileX, int tileY)
    {
        TileX = tileX;
        TileY = tileY;
        Phase = MarketPhase.RaisingStalls;
        _elapsed = 0f;
    }

    /// <summary>Posune fáze.</summary>
    public void Update(float dt)
    {
        if (Phase == MarketPhase.Closed)
        {
            return;
        }

        _elapsed += dt;
        switch (Phase)
        {
            case MarketPhase.RaisingStalls when _elapsed >= RaiseSeconds:
                Phase = MarketPhase.Trading;
                _elapsed = 0f;
                break;
            case MarketPhase.Trading when _elapsed >= TradeSeconds:
                Phase = MarketPhase.PackingUp;
                _elapsed = 0f;
                break;
            case MarketPhase.PackingUp when _elapsed >= PackSeconds:
                Phase = MarketPhase.Closed;
                _elapsed = 0f;
                break;
        }
    }
}

/// <summary>
/// Slavnost (převod stavu MonoGame <c>FestivalRenderer</c>): dokud běží
/// boost slavnosti, stoupají z dolního okraje výřezu lampiony a silnice mají
/// girlandy. Náběh a doběh — girlandy, které se objeví jedním snímkem,
/// vypadají jako chyba vykreslování.
/// </summary>
public sealed class Festival
{
    /// <summary>Strop lampionů.</summary>
    public const int MaxLanterns = 48;

    /// <summary>Jak dlouho lampion stoupá (s).</summary>
    public const float LanternLifeSeconds = 9f;

    private const float ReleaseIntervalSeconds = 0.35f;
    private const float LanternRiseTilesPerSecond = 0.9f;
    private const float SpawnMarginTiles = 3f;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly Lantern[] _lanterns = new Lantern[MaxLanterns];
    private readonly Random _random;
    private float _releaseTimer;

    public Festival(int seed = 0xFE57)
    {
        _random = new Random(seed);
    }

    /// <summary>Síla výzdoby 0–1 (náběh a doběh).</summary>
    public float Fade { get; private set; }

    /// <summary>Kreslí se vůbec?</summary>
    public bool IsVisible => Fade > 0.01f;

    /// <summary>Lampion <paramref name="index"/> (0 až <see cref="MaxLanterns"/> − 1; jen živé se kreslí).</summary>
    public ref readonly Lantern this[int index] => ref _lanterns[index];

    /// <summary>Kolik lampionů letí.</summary>
    public int ActiveLanterns
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _lanterns.Length; i++)
            {
                count += _lanterns[i].Alive ? 1 : 0;
            }

            return count;
        }
    }

    /// <summary>Náběh/doběh, stoupání lampionů, vypouštění nových u dolního okraje.</summary>
    public void Update(float dt, Simulation simulation, float minX, float maxX, float maxY)
    {
        float target = simulation.IsBoostActive ? 1f : 0f;
        Fade += Math.Clamp(target - Fade, -dt * 1.2f, dt * 1.2f);
        for (int i = 0; i < _lanterns.Length; i++)
        {
            if (!_lanterns[i].Alive)
            {
                continue;
            }

            _lanterns[i].Age += dt;
            _lanterns[i].Y -= LanternRiseTilesPerSecond * TileSize * dt;
            _lanterns[i].X += _lanterns[i].Drift * dt;
            if (_lanterns[i].Age >= LanternLifeSeconds)
            {
                _lanterns[i].Alive = false;
            }
        }

        if (!simulation.IsBoostActive)
        {
            return;
        }

        _releaseTimer -= dt;
        if (_releaseTimer <= 0f)
        {
            _releaseTimer = ReleaseIntervalSeconds;
            for (int i = 0; i < _lanterns.Length; i++)
            {
                if (_lanterns[i].Alive)
                {
                    continue;
                }

                _lanterns[i] = new Lantern
                {
                    X = minX + (float)_random.NextDouble() * (maxX - minX),
                    Y = maxY + SpawnMarginTiles * TileSize,
                    Drift = ((float)_random.NextDouble() - 0.5f) * 14f,
                    Color = (byte)_random.Next(4),
                    Alive = true,
                };
                break;
            }
        }
    }

    /// <summary>Jeden lampion.</summary>
    public struct Lantern
    {
        /// <summary>Poloha ve světových pixelech.</summary>
        public float X;

        /// <summary>Poloha ve světových pixelech.</summary>
        public float Y;

        /// <summary>Stáří (s).</summary>
        public float Age;

        /// <summary>Vodorovný snos (pixely za s).</summary>
        public float Drift;

        /// <summary>Index barvy.</summary>
        public byte Color;

        /// <summary>Letí?</summary>
        public bool Alive;
    }
}
