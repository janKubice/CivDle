using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Life;

/// <summary>
/// Sběrné bubliny nad výrobou (převod MonoGame <c>BubbleSystem</c>): občas
/// nad budovou s receptem vyskočí bublina s ikonou suroviny; klik ji sebere
/// a připíše dávku výstupu. Řídké a vydatné — bublin bylo moc a klikání se
/// měnilo v otravu.
///
/// <para>Pevné pole (nejvýš <see cref="MaxBubbles"/>), náhoda ze seedu. Stav
/// se neukládá — je to drobná odměna za pozornost, ne majetek.</para>
/// </summary>
public sealed class Bubbles
{
    /// <summary>Kolik bublin smí být naráz.</summary>
    public const int MaxBubbles = 2;

    /// <summary>Jak dlouho bublina čeká (s).</summary>
    public const float LifeSeconds = 16f;

    /// <summary>Po kolika sekundách se zkusí další.</summary>
    public const float SpawnIntervalSeconds = 26f;

    /// <summary>Kolik cyklů výstupu bublina nese.</summary>
    public const int OutputCyclesPerBubble = 34;

    private const float CollectRadiusTiles = 1.0f;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Bubble[] _bubbles = new Bubble[MaxBubbles];
    private readonly Random _random;
    private float _spawnTimer = SpawnIntervalSeconds;

    public Bubbles(GameContent content, int seed = 0xB0B)
    {
        _content = content;
        _random = new Random(seed);
    }

    /// <summary>Kolik bublin visí.</summary>
    public int Count { get; private set; }

    /// <summary>Bublina <paramref name="index"/> (0 až <see cref="Count"/> − 1).</summary>
    public ref readonly Bubble this[int index] => ref _bubbles[index];

    /// <summary>Stárnutí a občasný nový nález.</summary>
    public void Update(float dt, Simulation simulation)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            _bubbles[i].Age += dt;
            if (_bubbles[i].Age >= LifeSeconds)
            {
                RemoveAt(i);
            }
        }

        _spawnTimer -= dt;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = SpawnIntervalSeconds;
            if (Count < MaxBubbles)
            {
                TrySpawn(simulation);
            }
        }
    }

    /// <summary>Klik do světa: sebere bublinu pod kurzorem a připíše surovinu.</summary>
    public bool TryCollect(Simulation simulation, float worldX, float worldY, out int resourceIndex, out int amount, out float x, out float y)
    {
        float radius = CollectRadiusTiles * TileSize;
        for (int i = 0; i < Count; i++)
        {
            ref readonly var bubble = ref _bubbles[i];
            float dx = worldX - bubble.X;
            float dy = worldY - bubble.Y;
            if (dx * dx + dy * dy <= radius * radius)
            {
                simulation.AddResource(bubble.ResourceIndex, bubble.Amount);
                resourceIndex = bubble.ResourceIndex;
                amount = bubble.Amount;
                x = bubble.X;
                y = bubble.Y;
                RemoveAt(i);
                return true;
            }
        }

        resourceIndex = 0;
        amount = 0;
        x = 0f;
        y = 0f;
        return false;
    }

    private void TrySpawn(Simulation simulation)
    {
        var buildings = simulation.Buildings;
        if (buildings.Length == 0)
        {
            return;
        }

        for (int attempt = 0; attempt < 5; attempt++)
        {
            ref readonly var building = ref buildings[_random.Next(buildings.Length)];
            var def = _content.Buildings[building.DefIndex];
            if (def.Recipe is null || def.Recipe.Outputs.Count == 0)
            {
                continue;
            }

            var output = def.Recipe.Outputs[0];
            _bubbles[Count++] = new Bubble
            {
                ResourceIndex = output.ResourceIndex,
                Amount = output.Amount * OutputCyclesPerBubble,
                X = (building.X + def.FootprintWidth * 0.5f) * TileSize,
                Y = building.Y * TileSize - TileSize * 0.4f,
            };
            return;
        }
    }

    private void RemoveAt(int index)
    {
        // Pořadí zachované — dvě bubliny, žádná práce navíc.
        for (int i = index; i < Count - 1; i++)
        {
            _bubbles[i] = _bubbles[i + 1];
        }

        Count--;
    }

    /// <summary>Jedna bublina.</summary>
    public struct Bubble
    {
        /// <summary>Surovina uvnitř.</summary>
        public int ResourceIndex;

        /// <summary>Kolik jí bublina nese.</summary>
        public int Amount;

        /// <summary>Střed ve světových pixelech.</summary>
        public float X;

        /// <summary>Střed ve světových pixelech.</summary>
        public float Y;

        /// <summary>Jak dlouho už visí (s).</summary>
        public float Age;
    }
}

/// <summary>
/// Zlatý úlovek (převod MonoGame <c>GoldenSpawnSystem</c>): vzácný třpytivý
/// tvor, který se objeví ve výřezu, pomalu pluje a zmizí. Klik dá podíl
/// skladu známé suroviny — nebo, když je to fénix, slavnost. Kdy a co, je
/// v datech (<c>gameplay.golden</c>).
/// </summary>
public sealed class GoldenSpawn
{
    private const float CollectRadiusTiles = 1.1f;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Random _random;
    private float _nextSpawnTimer;
    private float _driftX;
    private float _driftY;

    public GoldenSpawn(GameContent content, int seed = 0x601D)
    {
        _content = content;
        _random = new Random(seed);
        _nextSpawnTimer = (float)content.Gameplay.Golden.MaxGapSeconds;
    }

    /// <summary>Je zrovna nějaký venku?</summary>
    public bool IsActive { get; private set; }

    /// <summary>Druh (index v <c>gameplay.golden.kinds</c>).</summary>
    public int Kind { get; private set; }

    /// <summary>Poloha ve světových pixelech.</summary>
    public float X { get; private set; }

    /// <summary>Poloha ve světových pixelech.</summary>
    public float Y { get; private set; }

    /// <summary>Jak dlouho už je venku (s).</summary>
    public float Age { get; private set; }

    /// <summary>Data aktuálního druhu.</summary>
    public GoldenKindDef Current => _content.Gameplay.Golden.Kinds[Kind];

    /// <summary>Ladění: další úlovek co nejdřív (ladicí menu, průvodce).</summary>
    public void ScheduleSoon(float seconds)
    {
        if (!IsActive)
        {
            _nextSpawnTimer = MathF.Min(_nextSpawnTimer, seconds);
        }
    }

    /// <summary>Pluje, stárne, nebo čeká na další objevení (jen zblízka).</summary>
    public void Update(float dt, Simulation simulation, float zoom, float minX, float minY, float maxX, float maxY)
    {
        if (IsActive)
        {
            Age += dt;
            X += _driftX * dt;
            Y += _driftY * dt;
            if (Age >= Current.LifeSeconds)
            {
                IsActive = false;
                _nextSpawnTimer = NextGap();
            }

            return;
        }

        _nextSpawnTimer -= dt;
        if (_nextSpawnTimer <= 0f && zoom >= DetailLevel.Creatures && _content.Gameplay.Golden.IsEnabled)
        {
            Spawn(simulation, minX, minY, maxX, maxY);
        }
    }

    /// <summary>
    /// Klik: chycený úlovek připíše surovinu (jen známou — nanomateriál
    /// v době kamenné by pokazil progresi), nebo vyhlásí slavnost (index −1).
    /// </summary>
    public bool TryCollect(Simulation simulation, float worldX, float worldY, out int resourceIndex, out int amount, out float x, out float y)
    {
        resourceIndex = 0;
        amount = 0;
        x = X;
        y = Y;
        if (!IsActive)
        {
            return false;
        }

        float radius = CollectRadiusTiles * TileSize;
        float dx = worldX - X;
        float dy = worldY - Y;
        if (dx * dx + dy * dy > radius * radius)
        {
            return false;
        }

        if (Current.GrantsFestival)
        {
            simulation.GrantGoldenFestival();
            Finish();
            resourceIndex = -1;
            return true;
        }

        int known = simulation.KnownResourceCount;
        if (known == 0)
        {
            return false;
        }

        resourceIndex = simulation.KnownResourceAt(_random.Next(known));
        if (resourceIndex < 0)
        {
            return false;
        }

        amount = (int)Math.Max(Current.MinReward, simulation.GetStorageCap(resourceIndex) * Current.RewardFraction);
        simulation.AddResource(resourceIndex, amount);
        Finish();
        return true;
    }

    private void Finish()
    {
        IsActive = false;
        _nextSpawnTimer = NextGap();
    }

    private void Spawn(Simulation simulation, float minX, float minY, float maxX, float maxY)
    {
        int tileMinX = (int)(minX / TileSize) + 1;
        int tileMaxX = (int)(maxX / TileSize) - 1;
        int tileMinY = (int)(minY / TileSize) + 1;
        int tileMaxY = (int)(maxY / TileSize) - 1;
        if (tileMaxX <= tileMinX || tileMaxY <= tileMinY)
        {
            _nextSpawnTimer = 2f;
            return;
        }

        for (int attempt = 0; attempt < 8; attempt++)
        {
            int tileX = _random.Next(tileMinX, tileMaxX);
            int tileY = _random.Next(tileMinY, tileMaxY);
            if (_content.Biomes[simulation.BiomeAt(tileX, tileY)].IsWater)
            {
                continue;
            }

            var kinds = _content.Gameplay.Golden.Kinds;
            Kind = _random.Next(kinds.Count);
            float angle = (float)(_random.NextDouble() * Math.PI * 2.0);
            float speed = (float)kinds[Kind].DriftTilesPerSecond * TileSize;
            _driftX = MathF.Cos(angle) * speed;
            _driftY = MathF.Sin(angle) * speed;
            X = (tileX + 0.5f) * TileSize;
            Y = (tileY + 0.5f) * TileSize;
            Age = 0f;
            IsActive = true;
            return;
        }

        _nextSpawnTimer = 3f; // samá voda — zkus to za chvíli
    }

    private float NextGap()
    {
        var golden = _content.Gameplay.Golden;
        return (float)(golden.MinGapSeconds + _random.NextDouble() * (golden.MaxGapSeconds - golden.MinGapSeconds));
    }
}
