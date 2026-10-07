using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Life;

/// <summary>
/// Doprava po silnicích — mozek (převod logiky MonoGame <c>TrafficSystem</c>):
/// káry, povozy a náklaďáky jezdí po tom, co hráč postavil. Hustota roste
/// s populací a vozidla se mění s érou (kára → povoz → náklaďák →
/// vznášedlo), takže je na první pohled poznat vesnice od velkoměsta i postup
/// v čase.
///
/// <para>Čistě vizuální vrstva (living-map.md): do simulace nezapisuje a nic
/// nevozí. Vozidla existují jen u kamery — vznikají ve výřezu a mimo něj
/// zanikají (LOD + culling z CLAUDE.md). Trasa se nehledá: vozidlo jede rovně
/// a na křižovatce si vybere z volných směrů — pár dotazů na dlaždici za
/// snímek, ne prohledávání grafu.</para>
///
/// <para>Pevný bazén struktur, žádné alokace; náhoda ze seedu (MonoGame bral
/// <c>Random.Shared</c>).</para>
/// </summary>
public sealed class Traffic
{
    /// <summary>Strop vozidel — na prázdné silnici velkoměsta bylo poznat, že ulice jen předstírá život.</summary>
    public const int MaxVehicles = 72;

    /// <summary>Pod tímhle přiblížením je vozidlo pixel a nemá smysl ho počítat.</summary>
    public const float MinZoom = 0.5f;

    /// <summary>Na kolik obyvatel připadá jedno vozidlo v provozu.</summary>
    public const double PeoplePerVehicle = 22.0;

    private const float SpawnCooldownSeconds = 0.25f;
    private const float DespawnMargin = 64f;
    private const int MinRoadTiles = 3;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Vehicle[] _vehicles = new Vehicle[MaxVehicles];
    private readonly List<int> _eligibleDefs = new();
    private readonly Random _random;
    private float _spawnTimer;
    private int _eligibleEra = int.MinValue;

    public Traffic(GameContent content, int seed = 0x7AFF1C)
    {
        _content = content;
        _random = new Random(seed);
    }

    /// <summary>Kolik vozidel je právě na silnicích.</summary>
    public int Count { get; private set; }

    /// <summary>Vozidlo <paramref name="index"/> (0 až <see cref="Count"/> − 1).</summary>
    public ref readonly Vehicle this[int index] => ref _vehicles[index];

    /// <summary>Kolik vozidel má být v provozu — provoz roste s městem.</summary>
    public static int DesiredCount(Simulation simulation) =>
        Math.Min(MaxVehicles, (int)(simulation.Population / PeoplePerVehicle));

    /// <summary>
    /// Posune provoz a případně vypustí další vozidlo do výřezu. Z dálky
    /// provoz zmizí celý (z výšky ho nikdo nevidí).
    /// </summary>
    /// <param name="minX">Levý okraj výřezu (světové pixely).</param>
    /// <param name="minY">Horní okraj výřezu.</param>
    /// <param name="maxX">Pravý okraj výřezu.</param>
    /// <param name="maxY">Dolní okraj výřezu.</param>
    public void Update(float dt, Simulation simulation, float zoom, float minX, float minY, float maxX, float maxY)
    {
        if (zoom < DetailLevel.Scale(MinZoom) || _content.Vehicles.Count == 0)
        {
            Count = 0;
            return;
        }

        Advance(dt, simulation, minX, minY, maxX, maxY);
        TrySpawn(dt, simulation, minX, minY, maxX, maxY);
    }

    /// <summary>
    /// O kolik se kresba otočí (radiány, po směru hodin na obrazovce). Kresby
    /// míří doprava; jízda doleva je otočení o půlkruh, ne zrcadlení — to by
    /// z pravostranného provozu udělalo levostranný.
    /// </summary>
    public static float Heading(int directionX, int directionY)
    {
        if (directionX > 0)
        {
            return 0f;
        }

        if (directionX < 0)
        {
            return MathF.PI;
        }

        return directionY > 0 ? MathF.PI / 2f : -MathF.PI / 2f;
    }

    private void Advance(float dt, Simulation simulation, float minX, float minY, float maxX, float maxY)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            ref var vehicle = ref _vehicles[i];
            var def = _content.Vehicles[vehicle.DefIndex];
            int beforeX = TileOf(vehicle.X);
            int beforeY = TileOf(vehicle.Y);
            vehicle.X += vehicle.DirectionX * def.Speed * dt;
            vehicle.Y += vehicle.DirectionY * def.Speed * dt;
            int nowX = TileOf(vehicle.X);
            int nowY = TileOf(vehicle.Y);

            // Rozhoduje se až při vjezdu do nové dlaždice — jinak by vozidlo
            // uprostřed políčka pořád přemýšlelo, kudy dál.
            if ((nowX != beforeX || nowY != beforeY) && !TurnIfNeeded(ref vehicle, simulation, nowX, nowY))
            {
                _vehicles[i] = _vehicles[--Count];
                continue;
            }

            if (vehicle.X < minX - DespawnMargin || vehicle.X > maxX + DespawnMargin
                || vehicle.Y < minY - DespawnMargin || vehicle.Y > maxY + DespawnMargin)
            {
                _vehicles[i] = _vehicles[--Count];
            }
        }
    }

    /// <summary>
    /// Udrží vozidlo na silnici: rovně, dokud to jde, jinak zabočí (zpátky jen
    /// když není zbytí — couvající provoz vypadá rozbitě). Slepá ulička =
    /// vozidlo zanikne; je to kulisa, ne zásilka.
    /// </summary>
    private bool TurnIfNeeded(ref Vehicle vehicle, Simulation simulation, int tileX, int tileY)
    {
        if (simulation.IsRoad(tileX, tileY))
        {
            return true;
        }

        int backX = -vehicle.DirectionX;
        int backY = -vehicle.DirectionY;
        int fromX = tileX - vehicle.DirectionX;
        int fromY = tileY - vehicle.DirectionY;

        Span<int> optionsX = stackalloc int[4];
        Span<int> optionsY = stackalloc int[4];
        int count = 0;
        AddIfRoad(simulation, fromX, fromY, 0, -1, backX, backY, optionsX, optionsY, ref count);
        AddIfRoad(simulation, fromX, fromY, 0, 1, backX, backY, optionsX, optionsY, ref count);
        AddIfRoad(simulation, fromX, fromY, -1, 0, backX, backY, optionsX, optionsY, ref count);
        AddIfRoad(simulation, fromX, fromY, 1, 0, backX, backY, optionsX, optionsY, ref count);
        if (count == 0)
        {
            return false;
        }

        int chosen = _random.Next(count);
        vehicle.DirectionX = optionsX[chosen];
        vehicle.DirectionY = optionsY[chosen];

        // Zpět doprostřed dlaždice, ze které se odbočuje — jinak by jelo mimo silnici.
        vehicle.X = fromX * TileSize + TileSize * 0.5f;
        vehicle.Y = fromY * TileSize + TileSize * 0.5f;
        return true;
    }

    private static void AddIfRoad(
        Simulation simulation, int fromX, int fromY, int directionX, int directionY, int backX, int backY,
        Span<int> optionsX, Span<int> optionsY, ref int count)
    {
        if ((directionX == backX && directionY == backY) || !simulation.IsRoad(fromX + directionX, fromY + directionY))
        {
            return;
        }

        optionsX[count] = directionX;
        optionsY[count] = directionY;
        count++;
    }

    private void TrySpawn(float dt, Simulation simulation, float minX, float minY, float maxX, float maxY)
    {
        _spawnTimer -= dt;
        if (_spawnTimer > 0f)
        {
            return;
        }

        _spawnTimer = SpawnCooldownSeconds;
        var roads = simulation.RoadTiles;
        if (roads.Count < MinRoadTiles || Count >= DesiredCount(simulation))
        {
            return;
        }

        RefreshEligible(simulation.CurrentEraIndex);
        if (_eligibleDefs.Count == 0)
        {
            return;
        }

        // Pár náhodných dlaždic sítě; ta ve výřezu vyhraje. Procházet celou síť
        // by u velkoměsta znamenalo statisíce dlaždic za snímek.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            var tile = roads[_random.Next(roads.Count)];
            float x = tile.X * TileSize + TileSize * 0.5f;
            float y = tile.Y * TileSize + TileSize * 0.5f;
            if (x < minX || x > maxX || y < minY || y > maxY)
            {
                continue;
            }

            if (!FirstRoadDirection(simulation, tile.X, tile.Y, out int directionX, out int directionY))
            {
                continue; // osamocená dlaždice — není kudy vyjet
            }

            _vehicles[Count++] = new Vehicle
            {
                X = x,
                Y = y,
                DirectionX = directionX,
                DirectionY = directionY,
                DefIndex = _eligibleDefs[_random.Next(_eligibleDefs.Count)],
                Shade = 0.8f + (float)_random.NextDouble() * 0.4f,
            };
            return;
        }
    }

    private static bool FirstRoadDirection(Simulation simulation, int x, int y, out int directionX, out int directionY)
    {
        directionX = 0;
        directionY = 0;
        if (simulation.IsRoad(x + 1, y))
        {
            directionX = 1;
        }
        else if (simulation.IsRoad(x - 1, y))
        {
            directionX = -1;
        }
        else if (simulation.IsRoad(x, y + 1))
        {
            directionY = 1;
        }
        else if (simulation.IsRoad(x, y - 1))
        {
            directionY = -1;
        }

        return directionX != 0 || directionY != 0;
    }

    /// <summary>Vozidla éry — přepočet jen při změně éry (jednou za hodiny hraní).</summary>
    private void RefreshEligible(int eraIndex)
    {
        int order = eraIndex >= 0 ? _content.Eras[eraIndex].Order : 0;
        if (order == _eligibleEra)
        {
            return;
        }

        _eligibleEra = order;
        _eligibleDefs.Clear();
        for (int i = 0; i < _content.Vehicles.Count; i++)
        {
            if (_content.Vehicles[i].FitsEra(order))
            {
                _eligibleDefs.Add(i);
            }
        }
    }

    private static int TileOf(float worldPixels) => (int)MathF.Floor(worldPixels / TileSize);

    /// <summary>Jedno vozidlo. Struktura, ne třída: je jich hodně a jsou malá.</summary>
    public struct Vehicle
    {
        /// <summary>Střed ve světových pixelech.</summary>
        public float X;

        /// <summary>Střed ve světových pixelech.</summary>
        public float Y;

        /// <summary>Směr jízdy (čtyřsměrný — po silnici se nejezdí šikmo).</summary>
        public int DirectionX;

        /// <summary>Směr jízdy, Y dolů.</summary>
        public int DirectionY;

        /// <summary>Typ vozidla (index v obsahu).</summary>
        public int DefIndex;

        /// <summary>Odstín korby, ať nejsou všechna stejná.</summary>
        public float Shade;
    }
}
