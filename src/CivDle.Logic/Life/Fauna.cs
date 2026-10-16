using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Life;

/// <summary>
/// Kde zrovna stojí lidé — plachá zvěř před nimi utíká. Implementují ho
/// chodci (<c>Agents</c>); zvěř o nich nic dalšího neví, systémy nejsou svázané.
/// </summary>
public interface IPeoplePositions
{
    /// <summary>Kolik lidí je u kamery.</summary>
    int PeopleCount { get; }

    /// <summary>Poloha člověka <paramref name="index"/> ve světových pixelech.</summary>
    void PersonAt(int index, out float x, out float y);
}

/// <summary>
/// Ambientní zvěř — mozek (převod logiky MonoGame <c>FaunaSystem</c>,
/// living-map.md). Tvorové existují jen u kamery: vznikají ve výřezu, pasou
/// se ve stádech kolem středu, plaší utíkají před lidmi a šelmami, mimo obraz,
/// ve špatnou denní dobu nebo pod nově postaveným domem zanikají.
///
/// <para>Kulisa, ne simulace: náhoda je tu jen pro vzhled (ze seedu), pevný
/// bazén bez alokací. Do simulace nezapisuje.</para>
///
/// <para>Zvíře, které by šláplo na budovu, se <b>odrazí</b> — nezmizí. Opačné
/// pravidlo bývalo pravou příčinou, proč ve městě zvěř nebyla.</para>
/// </summary>
public sealed class Fauna
{
    /// <summary>Strop tvorů — jedno stádo srnců nesmí spolknout celou krajinu.</summary>
    public const int MaxCritters = 40;

    /// <summary>Pod tímhle přiblížením zvěř zmizí.</summary>
    public const float MinZoom = 0.55f;

    /// <summary>Na jakou vzdálenost plaché zvíře zaregistruje člověka (světové pixely).</summary>
    public const float FlightRadius = TileSize * 5f;

    /// <summary>Na jakou dálku zvěř zaregistruje šelmu — kratší, šelma se plíží.</summary>
    public const float PredatorRadius = TileSize * 3.5f;

    /// <summary>Kolikrát rychleji zvíře utíká, než se pase.</summary>
    public const float FlightSpeedup = 2.6f;

    /// <summary>Jak dlouho po vyplašení ještě běží (s).</summary>
    public const float FlightSeconds = 2.2f;

    private const int TileSize = BuildingGeometry.TileSize;
    private const float SpawnCooldownSeconds = 0.5f;
    private const float DespawnMargin = 96f;
    private const int SpawnAttempts = 8;
    private const int ScatterAttempts = 6;
    private const float HerdSpread = TileSize * 2.5f;
    private const float HerdLeashSquared = TileSize * 3f * (TileSize * 3f);
    private const float HerdPull = 0.03f;

    private readonly GameContent _content;
    private readonly Critter[] _critters = new Critter[MaxCritters];
    private readonly List<int> _eligibleDefs;
    private readonly HashSet<int> _seen;
    private readonly Random _random;
    private float _spawnTimer;

    public Fauna(GameContent content, int seed = 0xFA0A)
    {
        _content = content;
        _random = new Random(seed);

        // Kapacita na všechny druhy hned: seznam i viděné druhy by jinak rostly
        // za běhu, pokaždé když se u kamery objeví nový druh.
        _eligibleDefs = new List<int>(content.Fauna.Count);
        _seen = new HashSet<int>(content.Fauna.Count);
    }

    /// <summary>Kolik tvorů je na scéně.</summary>
    public int Count { get; private set; }

    /// <summary>Tvor <paramref name="index"/> (0 až <see cref="Count"/> − 1).</summary>
    public ref readonly Critter this[int index] => ref _critters[index];

    /// <summary>
    /// Druhy, které se na obrazovce opravdu objevily — pro Muzeum světů.
    /// Viděná = vypuštěná u kamery, ne jen možná podle biomu.
    /// </summary>
    public IReadOnlyCollection<int> SeenSpecies => _seen;

    /// <summary>Kde stojí lidé; <c>null</c> = nikdo, zvěř se pak nelekne člověka.</summary>
    public IPeoplePositions? People { get; set; }

    /// <summary>Kolik zvířat zrovna utíká (testy).</summary>
    public int FleeingCount
    {
        get
        {
            int fleeing = 0;
            for (int i = 0; i < Count; i++)
            {
                fleeing += _critters[i].FleeSeconds > 0f ? 1 : 0;
            }

            return fleeing;
        }
    }

    /// <summary>Posune zvěř, vyplaší ji a občas vypustí stádo do výřezu.</summary>
    public void Update(float dt, Simulation simulation, float zoom, float minX, float minY, float maxX, float maxY)
    {
        if (zoom < DetailLevel.Scale(MinZoom) || _content.Fauna.Count == 0)
        {
            Count = 0;
            return;
        }

        bool isNight = DayNightCycle.NightFactor(simulation.TimeOfDay01) > 0.5f;
        Advance(dt, simulation, isNight, minX, minY, maxX, maxY);
        TrySpawn(dt, simulation, isNight, minX, minY, maxX, maxY);
    }

    /// <summary>
    /// Vysadí šelmu na místo (testy útěku — čekat, až se lev sám objeví vedle
    /// gazel, by byl test o náhodě). Bere šelmu, která tam vydrží: biom a činná
    /// kdykoli.
    /// </summary>
    public bool SpawnPredator(Simulation simulation, float x, float y)
    {
        byte biome = simulation.BiomeAt(TileOf(x), TileOf(y));
        for (int i = 0; i < _content.Fauna.Count; i++)
        {
            var candidate = _content.Fauna[i];
            if (!candidate.Predator || candidate.Time != FaunaTime.Any || !candidate.BiomeMask[biome])
            {
                continue;
            }

            int slot = Count < MaxCritters ? Count++ : Count - 1;
            _critters[slot] = new Critter { X = x, Y = y, AnchorX = x, AnchorY = y, DefIndex = i, DirectionTimer = GrazeSeconds() };
            return true;
        }

        return false;
    }

    private void Advance(float dt, Simulation simulation, bool isNight, float minX, float minY, float maxX, float maxY)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            ref var critter = ref _critters[i];
            var def = _content.Fauna[critter.DefIndex];

            // Krok se nejdřív zkusí; zvíře, které by šláplo na budovu, se odrazí.
            float stepX = critter.X + critter.VelocityX * dt;
            float stepY = critter.Y + critter.VelocityY * dt;
            if (!simulation.IsOccupied(TileOf(stepX), TileOf(stepY)))
            {
                critter.X = stepX;
                critter.Y = stepY;
            }
            else
            {
                RandomDirection(out critter.VelocityX, out critter.VelocityY, def.Speed);
                critter.DirectionTimer = ReturnSeconds();
            }

            critter.Phase += dt;
            critter.DirectionTimer -= dt;

            if (critter.FleeSeconds > 0f)
            {
                // Útěk drží směr, dokud zvíře neuklidní — jinak by běželo do kruhu.
                critter.FleeSeconds -= dt;
                if (critter.FleeSeconds <= 0f)
                {
                    // Střed stáda se po útěku nepřepisuje: rozprchne se a zase se sejde.
                    RandomDirection(out critter.VelocityX, out critter.VelocityY, def.Speed);
                    critter.DirectionTimer = GrazeSeconds();
                }
            }
            else if (def.Shy && NearestThreat(i, critter.X, critter.Y, out float threatX, out float threatY))
            {
                float awayX = critter.X - threatX;
                float awayY = critter.Y - threatY;
                float length = MathF.Sqrt(awayX * awayX + awayY * awayY);
                if (length < 0.1f)
                {
                    RandomDirection(out awayX, out awayY, 1f);
                    length = 1f;
                }

                critter.VelocityX = awayX / length * def.Speed * FlightSpeedup;
                critter.VelocityY = awayY / length * def.Speed * FlightSpeedup;
                critter.FleeSeconds = FlightSeconds;
            }
            else if (critter.DirectionTimer <= 0f)
            {
                // Pastva: krok se losuje, ale zpátky ke středu stáda.
                float homeX = critter.AnchorX - critter.X;
                float homeY = critter.AnchorY - critter.Y;
                bool strayed = homeX * homeX + homeY * homeY > HerdLeashSquared;
                float directionX;
                float directionY;
                if (strayed)
                {
                    directionX = homeX;
                    directionY = homeY;
                }
                else
                {
                    RandomDirection(out directionX, out directionY, 1f);
                    directionX += homeX * HerdPull;
                    directionY += homeY * HerdPull;
                }

                float length = MathF.Sqrt(directionX * directionX + directionY * directionY);
                if (length > 0.0001f)
                {
                    critter.VelocityX = directionX / length * def.Speed;
                    critter.VelocityY = directionY / length * def.Speed;
                }

                // Kdo se zatoulal, rozmýšlí se častěji — jinak se stádo roztahuje.
                critter.DirectionTimer = strayed ? ReturnSeconds() : GrazeSeconds();
            }

            int tileX = TileOf(critter.X);
            int tileY = TileOf(critter.Y);
            bool outOfView = critter.X < minX - DespawnMargin || critter.X > maxX + DespawnMargin
                || critter.Y < minY - DespawnMargin || critter.Y > maxY + DespawnMargin;
            bool wrongTime = (def.Time == FaunaTime.Day && isNight) || (def.Time == FaunaTime.Night && !isNight);

            // Dům postavený zvířeti přímo na hlavu = zmizí; dům před nosem řeší odraz.
            bool badTile = !def.BiomeMask[simulation.BiomeAt(tileX, tileY)] || simulation.IsOccupied(tileX, tileY);
            if (outOfView || wrongTime || badTile)
            {
                _critters[i] = _critters[--Count];
            }
        }
    }

    private void TrySpawn(float dt, Simulation simulation, bool isNight, float minX, float minY, float maxX, float maxY)
    {
        _spawnTimer -= dt;
        if (_spawnTimer > 0f || Count >= MaxCritters)
        {
            return;
        }

        _spawnTimer = SpawnCooldownSeconds;
        if (!TryFindFreeSpot(simulation, minX, minY, maxX, maxY, out float x, out float y))
        {
            return;
        }

        byte biome = simulation.BiomeAt(TileOf(x), TileOf(y));
        _eligibleDefs.Clear();
        for (int i = 0; i < _content.Fauna.Count; i++)
        {
            var def = _content.Fauna[i];
            bool timeOk = def.Time == FaunaTime.Any || (def.Time == FaunaTime.Night) == isNight;
            if (timeOk && def.BiomeMask[biome])
            {
                _eligibleDefs.Add(i);
            }
        }

        if (_eligibleDefs.Count == 0)
        {
            return;
        }

        int defIndex = _eligibleDefs[_random.Next(_eligibleDefs.Count)];
        var chosen = _content.Fauna[defIndex];

        // Stádo naráz — skupina přes louku je výjev, srnec sám je tečka. Kolik
        // jich chodí pohromadě, je vlastnost druhu v datech.
        int herd = Math.Min(chosen.Herd, MaxCritters - Count);
        for (int i = 0; i < herd; i++)
        {
            if (!TryScatter(simulation, x, y, out float spotX, out float spotY))
            {
                continue; // kdo se v sevřeném městě nevejde, nepřijde
            }

            var critter = new Critter
            {
                X = spotX,
                Y = spotY,
                AnchorX = x,
                AnchorY = y,
                DefIndex = defIndex,
                DirectionTimer = GrazeSeconds(),
                Phase = (float)_random.NextDouble() * 10f,
            };
            RandomDirection(out critter.VelocityX, out critter.VelocityY, chosen.Speed);
            _critters[Count++] = critter;
            _seen.Add(defIndex);
        }
    }

    /// <summary>
    /// Volné místo ve výřezu — víc pokusů, protože hráč se dívá hlavně na
    /// svoje město, kde je většina dlaždic zastavěná.
    /// </summary>
    private bool TryFindFreeSpot(Simulation simulation, float minX, float minY, float maxX, float maxY, out float x, out float y)
    {
        for (int attempt = 0; attempt < SpawnAttempts; attempt++)
        {
            x = minX + (float)_random.NextDouble() * (maxX - minX);
            y = minY + (float)_random.NextDouble() * (maxY - minY);
            if (!simulation.IsOccupied(TileOf(x), TileOf(y)))
            {
                return true;
            }
        }

        x = 0f;
        y = 0f;
        return false;
    }

    private bool TryScatter(Simulation simulation, float anchorX, float anchorY, out float x, out float y)
    {
        for (int attempt = 0; attempt < ScatterAttempts; attempt++)
        {
            x = anchorX + ((float)_random.NextDouble() - 0.5f) * HerdSpread;
            y = anchorY + ((float)_random.NextDouble() - 0.5f) * HerdSpread;
            if (!simulation.IsOccupied(TileOf(x), TileOf(y)))
            {
                return true;
            }
        }

        x = 0f;
        y = 0f;
        return false;
    }

    /// <summary>
    /// Co plaché zvíře vyplašilo — člověk, nebo šelma (jiného druhu: smečka
    /// vlků se nerozprchne sama před sebou)?
    /// </summary>
    private bool NearestThreat(int index, float fromX, float fromY, out float threatX, out float threatY)
    {
        threatX = 0f;
        threatY = 0f;
        bool found = false;
        if (People is { } people)
        {
            float best = FlightRadius * FlightRadius;
            for (int i = 0; i < people.PeopleCount; i++)
            {
                people.PersonAt(i, out float px, out float py);
                float distance = (px - fromX) * (px - fromX) + (py - fromY) * (py - fromY);
                if (distance < best)
                {
                    best = distance;
                    threatX = px;
                    threatY = py;
                    found = true;
                }
            }

            if (found)
            {
                return true;
            }
        }

        int ownDef = _critters[index].DefIndex;
        float bestSquared = PredatorRadius * PredatorRadius;
        for (int i = 0; i < Count; i++)
        {
            if (i == index || _critters[i].DefIndex == ownDef || !_content.Fauna[_critters[i].DefIndex].Predator)
            {
                continue;
            }

            float dx = _critters[i].X - fromX;
            float dy = _critters[i].Y - fromY;
            float distance = dx * dx + dy * dy;
            if (distance < bestSquared)
            {
                bestSquared = distance;
                threatX = _critters[i].X;
                threatY = _critters[i].Y;
                found = true;
            }
        }

        return found;
    }

    private float GrazeSeconds() => 1.5f + (float)_random.NextDouble() * 3f;

    private float ReturnSeconds() => 0.5f + (float)_random.NextDouble() * 0.8f;

    private void RandomDirection(out float x, out float y, float length)
    {
        float angle = (float)_random.NextDouble() * MathF.PI * 2f;
        x = MathF.Cos(angle) * length;
        y = MathF.Sin(angle) * length;
    }

    private static int TileOf(float worldPixels) => (int)MathF.Floor(worldPixels / TileSize);

    /// <summary>Jeden tvor.</summary>
    public struct Critter
    {
        /// <summary>Poloha ve světových pixelech (u čtyřnožce pata, u ptáka střed).</summary>
        public float X;

        /// <summary>Poloha ve světových pixelech.</summary>
        public float Y;

        /// <summary>Rychlost (světové pixely za s).</summary>
        public float VelocityX;

        /// <summary>Rychlost (světové pixely za s).</summary>
        public float VelocityY;

        /// <summary>Druh (index ve fauně obsahu).</summary>
        public int DefIndex;

        /// <summary>Za jak dlouho se rozhodne znovu.</summary>
        public float DirectionTimer;

        /// <summary>Fáze kroku a pulzování.</summary>
        public float Phase;

        /// <summary>Kolik sekund ještě utíká.</summary>
        public float FleeSeconds;

        /// <summary>Střed stáda — drží skupinu pohromadě bez vzájemné přitažlivosti.</summary>
        public float AnchorX;

        /// <summary>Střed stáda.</summary>
        public float AnchorY;
    }
}
