using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Life;

/// <summary>
/// Létající kulisa — mozek (převod logiky MonoGame <c>AirTrafficSystem</c>):
/// balony, vzducholodě, letadla a raketoplány nad mapou („letadla a balony
/// létají po mapě jako rybářské lodičky"). Letoun se neptá na terén ani na
/// silnice — letí rovně přes všechno, kreslí se nad zástavbou se stínem na
/// zemi. Proto vlastní systém, ne další druh pozemního agenta.
///
/// <para>Vzlétá od budovy ve výřezu, která ho v dané éře umí vypustit
/// (letiště, kosmodrom — nebo kterákoli, když typ domov nepotřebuje), doletí
/// za obzor a zmizí. Necouvá a neotáčí se na místě — vypadá to jako provoz,
/// ne jako kolotoč.</para>
///
/// <para>Čistě vizuální, simulace o letadlech neví. Pevný bazén, náhoda ze
/// seedu. <b>Oproti MonoGame:</b> budova ke vzletu se hledá indexem ve
/// výřezu, ne průchodem celého města.</para>
/// </summary>
public sealed class AirTraffic
{
    /// <summary>Strop letounů — nebe má být živé, ne ucpané.</summary>
    public const int MaxAircraft = 12;

    /// <summary>Pod tímhle přiblížením se nekreslí — z výšky jsou to tečky.</summary>
    public const float MinZoom = 0.4f;

    /// <summary>Jak daleko od domovské budovy si letoun volí cíl (dlaždice).</summary>
    public const float CruiseTiles = 40f;

    private const float SpawnCooldownSeconds = 1.5f;
    private const float DespawnMargin = 400f;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Aircraft[] _aircraft = new Aircraft[MaxAircraft];
    private readonly List<int> _visible = new();
    private readonly Random _random;
    private float _spawnTimer;

    public AirTraffic(GameContent content, int seed = 0xA1F)
    {
        _content = content;
        _random = new Random(seed);
    }

    /// <summary>Kolik strojů je ve vzduchu.</summary>
    public int Count { get; private set; }

    /// <summary>Letoun <paramref name="index"/> (0 až <see cref="Count"/> − 1).</summary>
    public ref readonly Aircraft this[int index] => ref _aircraft[index];

    /// <summary>Posune letouny a občas vypustí další od budovy ve výřezu.</summary>
    public void Update(float dt, Simulation simulation, float zoom, float minX, float minY, float maxX, float maxY)
    {
        if (_content.Aircraft.Count == 0 || zoom < DetailLevel.Scale(MinZoom))
        {
            Count = 0;
            return;
        }

        Advance(dt, minX, minY, maxX, maxY);
        TrySpawn(dt, simulation, minX, minY, maxX, maxY);
    }

    private void Advance(float dt, float minX, float minY, float maxX, float maxY)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            ref var craft = ref _aircraft[i];
            var def = _content.Aircraft[craft.DefIndex];
            craft.Phase += dt;

            float toX = craft.TargetX - craft.X;
            float toY = craft.TargetY - craft.Y;
            float distance = MathF.Sqrt(toX * toX + toY * toY);
            if (distance > 0.01f)
            {
                float stepX = toX / distance * def.Speed * dt;
                craft.X += stepX;
                craft.Y += toY / distance * def.Speed * dt;
                craft.FaceLeft = stepX < 0f;
            }

            bool arrived = distance < 8f;
            bool outOfView = craft.X < minX - DespawnMargin || craft.X > maxX + DespawnMargin
                || craft.Y < minY - DespawnMargin || craft.Y > maxY + DespawnMargin;
            if (arrived || outOfView)
            {
                _aircraft[i] = _aircraft[--Count];
            }
        }
    }

    private void TrySpawn(float dt, Simulation simulation, float minX, float minY, float maxX, float maxY)
    {
        _spawnTimer -= dt;
        if (_spawnTimer > 0f || Count >= MaxAircraft)
        {
            return;
        }

        _spawnTimer = SpawnCooldownSeconds;
        simulation.BuildingsIn(
            (int)MathF.Floor(minX / TileSize), (int)MathF.Floor(minY / TileSize),
            (int)MathF.Ceiling(maxX / TileSize), (int)MathF.Ceiling(maxY / TileSize),
            _visible);
        if (_visible.Count == 0)
        {
            return;
        }

        int eraIndex = simulation.CurrentEraIndex;
        int era = eraIndex >= 0 ? _content.Eras[eraIndex].Order : 0;
        var buildings = simulation.Buildings;

        // Od náhodné budovy dokola: letišť je pár mezi stovkami domů, takže
        // rovnoměrný los by na ně prakticky nedosáhl.
        int start = _random.Next(_visible.Count);
        for (int step = 0; step < _visible.Count; step++)
        {
            int index = _visible[(start + step) % _visible.Count];
            if (index >= buildings.Length)
            {
                continue;
            }

            ref readonly var building = ref buildings[index];
            float fromX = (building.X + 0.5f) * TileSize;
            float fromY = (building.Y + 0.5f) * TileSize;
            if (fromX < minX || fromX > maxX || fromY < minY || fromY > maxY)
            {
                continue;
            }

            int defIndex = PickAircraftFor(building.DefIndex, era);
            if (defIndex >= 0)
            {
                Launch(defIndex, fromX, fromY);
                return;
            }
        }
    }

    /// <summary>
    /// Který letoun smí vzlétnout od téhle budovy v téhle éře (−1 = žádný).
    /// Losuje se mezi všemi vhodnými — jinak by od letiště vzlétal pořád týž typ.
    /// </summary>
    private int PickAircraftFor(int buildingDefIndex, int era)
    {
        Span<int> matches = stackalloc int[MaxAircraft];
        int found = 0;
        for (int i = 0; i < _content.Aircraft.Count && found < matches.Length; i++)
        {
            var def = _content.Aircraft[i];
            if (!def.FitsEra(era) || (def.NeedsHomeBuilding && def.HomeBuildingIndex != buildingDefIndex))
            {
                continue;
            }

            matches[found++] = i;
        }

        return found == 0 ? -1 : matches[_random.Next(found)];
    }

    /// <summary>Cíl je bod za obzorem ve zvoleném směru — letoun proletí a odletí.</summary>
    private void Launch(int defIndex, float fromX, float fromY)
    {
        float angle = (float)_random.NextDouble() * MathF.PI * 2f;
        _aircraft[Count++] = new Aircraft
        {
            X = fromX,
            Y = fromY,
            TargetX = fromX + MathF.Cos(angle) * CruiseTiles * TileSize,
            TargetY = fromY + MathF.Sin(angle) * CruiseTiles * TileSize,
            DefIndex = defIndex,
            Phase = (float)_random.NextDouble() * 10f,
        };
    }

    /// <summary>Jeden letoun.</summary>
    public struct Aircraft
    {
        /// <summary>Poloha stínu na zemi (světové pixely); stroj je o výšku výš.</summary>
        public float X;

        /// <summary>Poloha stínu na zemi.</summary>
        public float Y;

        /// <summary>Kam letí.</summary>
        public float TargetX;

        /// <summary>Kam letí.</summary>
        public float TargetY;

        /// <summary>Typ letounu (index v obsahu).</summary>
        public int DefIndex;

        /// <summary>Fáze pohupování.</summary>
        public float Phase;

        /// <summary>Letí doleva (kresba se zrcadlí).</summary>
        public bool FaceLeft;
    }
}
