using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Life;

/// <summary>Druh chodce.</summary>
public enum AgentKind
{
    /// <summary>Chodec, který někam jde.</summary>
    Person,

    /// <summary>Vozík po silnici.</summary>
    Cart,

    /// <summary>Loďka od rybářské budovy.</summary>
    Boat,

    /// <summary>Někdo, kdo se nikam nežene — postává, sedí, kouká.</summary>
    Idler,

    /// <summary>Rybář u vody s prutem — nehýbe se, jen pokyvuje.</summary>
    Fisherman,
}

/// <summary>
/// Lidé ve městě — mozek (převod logiky MonoGame <c>AgentSystem</c>,
/// „chci vidět lidičky chodit"): chodci a vozíky kolem budov a po cestách,
/// loďky od rybářů, kdo postává a kdo rybaří.
///
/// <list type="bullet">
/// <item><description><b>Pochůzky:</b> chodec jde k prahu budovy podle denní
/// doby (<see cref="DayRhythm"/> — ráno do práce, večer domů), dojde a chvíli
/// postojí. Rozdíl mezi „lidi se hýbou" a „lidi někam jdou".</description></item>
/// <item><description><b>Silnice:</b> vozy jedou vždy po síti, chodci zhruba
/// napůl; krok po síti si vybírá souseda, který přiblíží k cíli.</description></item>
/// <item><description><b>Událost:</b> když se něco děje (<see cref="Attraction"/> —
/// trh, slavnost), půlka lidí jde tam; dav, který se sbíhá, je na události
/// to, co je opravdu vidět.</description></item>
/// <item><description><b>Stezky:</b> došlapy mimo cesty hlásí do
/// <see cref="Footfall"/> — jednou za vstup na dlaždici, ne za snímek.</description></item>
/// </list>
///
/// <para>Čistě vizuální kulisa: existují jen u kamery, počet roste se
/// zástavbou i populací a ve dne je venku víc lidí než v noci. Pevný bazén,
/// náhoda ze seedu, bez alokací (hledání cíle si půjčuje seznam). Do simulace
/// nezapisuje. Pro zvěř hlásí, kde stojí lidé (<see cref="IPeoplePositions"/>).</para>
/// </summary>
public sealed class Agents : IPeoplePositions
{
    /// <summary>Strop chodců — velkoměsto má vypadat živěji než vesnice.</summary>
    public const int MaxAgents = 96;

    /// <summary>Pod tímhle přiblížením chodci zmizí.</summary>
    public const float MinZoom = 0.6f;

    /// <summary>Kolik obyvatel přidá jednoho chodce navíc (nad počet z budov).</summary>
    public const double PeoplePerAgent = 25.0;

    /// <summary>Kolik lodí smí být na hladině naráz — loďka je koření, ne hlavní chod.</summary>
    public const int MaxBoats = 6;

    private const float SpawnCooldownSeconds = 0.25f;
    private const float DespawnMargin = 120f;
    private const float PersonSpeed = 22f;
    private const float CartSpeed = 40f;
    private const float BoatSpeed = 30f;
    private const float PedestrianRoadShare = 0.5f;
    private const float BoatChance = 0.1f;
    private const float IdlerChance = 0.22f;
    private const float MinLingerSeconds = 4f;
    private const float MaxLingerSeconds = 12f;
    private const float AttractionShare = 0.5f;
    private const int AttractionRangeTiles = 22;
    private const int ErrandRadiusTiles = 14;
    private const int TileSize = BuildingGeometry.TileSize;
    private const float ArrivalRadiusSquared = TileSize * 0.6f * (TileSize * 0.6f);

    private readonly GameContent _content;
    private readonly Agent[] _agents = new Agent[MaxAgents];
    private readonly List<int> _nearby = new();
    private readonly bool[] _worksOnWater;
    private readonly Random _random;
    private float _spawnTimer;

    public Agents(GameContent content, int seed = 0xA6E)
    {
        _content = content;
        _random = new Random(seed);
        _worksOnWater = new bool[content.Buildings.Count];
        for (int i = 0; i < _worksOnWater.Length; i++)
        {
            _worksOnWater[i] = WorksOnWater(content, content.Buildings[i]);
        }
    }

    /// <summary>Kolik lidí (a loděk, vozíků) je na scéně.</summary>
    public int Count { get; private set; }

    /// <summary>Kolikrát už někdo došel, kam šel (testy — dřív se nikdo nikam nedostal).</summary>
    public int Arrivals { get; private set; }

    /// <summary>Chodec <paramref name="index"/> (0 až <see cref="Count"/> − 1).</summary>
    public ref readonly Agent this[int index] => ref _agents[index];

    /// <summary>Kudy se chodí — kreslí se z toho vyšlapané stezky.</summary>
    public FootfallMap Footfall { get; } = new();

    /// <summary>Místo, kam se zrovna stojí za to jít (trh, slavnost); <c>null</c> = nic.</summary>
    public (float X, float Y)? Attraction { get; set; }

    /// <inheritdoc />
    public int PeopleCount => Count;

    /// <inheritdoc />
    public void PersonAt(int index, out float x, out float y)
    {
        x = _agents[index].X;
        y = _agents[index].Y;
    }

    /// <summary>Kolik chodců má být venku: zástavba + populace, krát denní rytmus.</summary>
    public static int DesiredCount(Simulation simulation)
    {
        int full = 4 + simulation.Buildings.Length + (int)(simulation.Population / PeoplePerAgent);
        return Math.Min(MaxAgents, Math.Max(3, (int)(full * DayRhythm.CrowdAt(simulation.TimeOfDay01))));
    }

    /// <summary>Posune lidi, nechá je dojít a postát, vypustí další do výřezu.</summary>
    public void Update(float dt, Simulation simulation, float zoom, float minX, float minY, float maxX, float maxY)
    {
        // Stezky zarůstají, i když se hráč dívá jinam.
        Footfall.Update(dt);
        if (zoom < DetailLevel.Scale(MinZoom) || simulation.Buildings.Length == 0)
        {
            Count = 0;
            return;
        }

        var errand = DayRhythm.ErrandAt(simulation.TimeOfDay01);
        Advance(dt, simulation, minX, minY, maxX, maxY, errand);
        TrySpawn(dt, simulation, minX, minY, maxX, maxY, errand);
    }

    /// <summary>Klik na obyvatele poblíž bodu — vrátí jeho polohu (hra ukáže myšlenku).</summary>
    public bool TryPoke(float worldX, float worldY, float radius, out float x, out float y)
    {
        float radiusSquared = radius * radius;
        for (int i = 0; i < Count; i++)
        {
            float dx = _agents[i].X - worldX;
            float dy = _agents[i].Y - worldY;
            if (dx * dx + dy * dy <= radiusSquared)
            {
                x = _agents[i].X;
                y = _agents[i].Y;
                return true;
            }
        }

        x = 0f;
        y = 0f;
        return false;
    }

    /// <summary>
    /// Pracuje budova na vodě? Z dat: potřebuje vodu, nebo smí stát jen na pár
    /// pobřežních biomech (rybářská chatrč stojí na pláži a vodu „nepotřebuje").
    /// </summary>
    public static bool WorksOnWater(GameContent content, BuildingDef def)
    {
        if (def.NeedsWaterAccess)
        {
            return true;
        }

        int allowed = 0;
        bool shore = false;
        for (int i = 0; i < content.Biomes.Count; i++)
        {
            if (!def.IsBiomeAllowed(i))
            {
                continue;
            }

            allowed++;
            shore |= content.Biomes[i].Id is "beach" or "mangrove";
        }

        return shore && allowed <= 2;
    }

    private void Advance(float dt, Simulation simulation, float minX, float minY, float maxX, float maxY, Errand errand)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            ref var agent = ref _agents[i];
            agent.Phase += dt;

            // Kdo postává, nehýbe se; když mu čas dojde, vydá se dál (rybář se
            // stane kolemjdoucím a místo u vody se uvolní).
            if (agent.LingerSeconds > 0f)
            {
                agent.LingerSeconds -= dt;
                if (agent.LingerSeconds <= 0f)
                {
                    agent.Kind = AgentKind.Person;
                    agent.Speed = PersonSpeed;
                    agent.HasDestination = TryPickDestination(simulation, agent.X, agent.Y, errand, out agent.DestinationX, out agent.DestinationY);
                    NextStep(simulation, ref agent, 0f, 0f);
                }

                if (IsOutOfSight(agent.X, agent.Y, minX, minY, maxX, maxY))
                {
                    _agents[i] = _agents[--Count];
                }

                continue;
            }

            // Došel k prahu — chvíli se zdrží; z pohybu je pochůzka.
            if (agent.HasDestination && agent.Kind != AgentKind.Boat
                && Squared(agent.X - agent.DestinationX, agent.Y - agent.DestinationY) < ArrivalRadiusSquared)
            {
                agent.HasDestination = false;
                agent.LingerSeconds = MinLingerSeconds + (float)_random.NextDouble() * (MaxLingerSeconds - MinLingerSeconds);
                Arrivals++;
                continue;
            }

            float toX = agent.TargetX - agent.X;
            float toY = agent.TargetY - agent.Y;
            float distance = MathF.Sqrt(toX * toX + toY * toY);
            if (distance < 3f)
            {
                // Nový krok se hledá přednostně dopředu — vůz na silnici neposkakuje.
                float headingX = distance > 0.01f ? toX / distance : 0f;
                float headingY = distance > 0.01f ? toY / distance : 0f;
                if (agent.Kind == AgentKind.Boat)
                {
                    PickWaterTarget(simulation, agent.X, agent.Y, headingX, headingY, out agent.TargetX, out agent.TargetY);
                }
                else
                {
                    if (!agent.HasDestination)
                    {
                        agent.HasDestination = TryPickDestination(simulation, agent.X, agent.Y, errand, out agent.DestinationX, out agent.DestinationY);
                    }

                    NextStep(simulation, ref agent, headingX, headingY);
                }

                toX = agent.TargetX - agent.X;
                toY = agent.TargetY - agent.Y;
                distance = MathF.Sqrt(toX * toX + toY * toY);
            }

            if (distance > 0.01f)
            {
                float stepX = toX / distance * agent.Speed * dt;
                agent.X += stepX;
                agent.Y += toY / distance * agent.Speed * dt;
                agent.FaceLeft = stepX < 0f;

                // Došlap při vstupu na NOVOU dlaždici, a jen mimo cesty.
                int tileX = TileOf(agent.X);
                int tileY = TileOf(agent.Y);
                if ((tileX != agent.LastTileX || tileY != agent.LastTileY)
                    && agent.Kind != AgentKind.Boat
                    && !simulation.HasRoadAt(tileX, tileY))
                {
                    Footfall.Step(tileX, tileY);
                }

                agent.LastTileX = tileX;
                agent.LastTileY = tileY;
            }

            if (IsOutOfSight(agent.X, agent.Y, minX, minY, maxX, maxY))
            {
                _agents[i] = _agents[--Count];
            }
        }
    }

    private void TrySpawn(float dt, Simulation simulation, float minX, float minY, float maxX, float maxY, Errand errand)
    {
        _spawnTimer -= dt;
        if (_spawnTimer > 0f || Count >= DesiredCount(simulation))
        {
            return;
        }

        _spawnTimer = SpawnCooldownSeconds;

        // Loďky zvlášť a napřed — čekat na náhodný los rybářské chatrče mezi
        // stovkami budov znamenalo, že je hráč nikdy neviděl.
        if (_random.NextDouble() < BoatChance && CountBoats() < MaxBoats && TrySpawnBoat(simulation, minX, minY, maxX, maxY))
        {
            return;
        }

        if (!TryPickAnchor(simulation, out float centerX, out float centerY))
        {
            return;
        }

        if (centerX < minX || centerX > maxX || centerY < minY || centerY > maxY)
        {
            return; // budova mimo pohled — spawn počká na jinou
        }

        float x = centerX + ((float)_random.NextDouble() - 0.5f) * 6f * TileSize;
        float y = centerY + ((float)_random.NextDouble() - 0.5f) * 6f * TileSize;
        if (!IsPassable(simulation, x, y))
        {
            return;
        }

        // Vozíky jen když je kam jet; chodci se silnic drží zhruba napůl.
        bool anyRoads = simulation.RoadTiles.Count > 0 || simulation.NpcRoadTiles.Count > 0;
        bool cart = anyRoads && _random.NextDouble() < 0.25;
        bool followsRoads = cart || (anyRoads && _random.NextDouble() < PedestrianRoadShare);

        // Část lidí se nikam nežene; kdo stojí u vody, chytá ryby.
        var kind = cart ? AgentKind.Cart : AgentKind.Person;
        float linger = 0f;
        if (!cart && _random.NextDouble() < IdlerChance)
        {
            kind = IsNextToWater(simulation, x, y) ? AgentKind.Fisherman : AgentKind.Idler;
            linger = MinLingerSeconds + (float)_random.NextDouble() * (MaxLingerSeconds - MinLingerSeconds);
        }

        var agent = new Agent
        {
            X = x,
            Y = y,
            LastTileX = TileOf(x), // dlaždice, na které se objevil, se za došlap nepočítá
            LastTileY = TileOf(y),
            Kind = kind,
            FollowsRoads = followsRoads,
            Speed = kind == AgentKind.Cart ? CartSpeed : PersonSpeed,
            Phase = (float)_random.NextDouble() * 10f,
            LingerSeconds = linger,
            FaceLeft = _random.Next(2) == 0,
        };

        // Kdo postává nebo rybaří, nikam nejde.
        agent.HasDestination = kind != AgentKind.Idler && kind != AgentKind.Fisherman
            && TryPickDestination(simulation, x, y, errand, out agent.DestinationX, out agent.DestinationY);
        PickTarget(simulation, x, y, followsRoads, 0f, 0f, out agent.TargetX, out agent.TargetY);
        _agents[Count++] = agent;
    }

    private int CountBoats()
    {
        int boats = 0;
        for (int i = 0; i < Count; i++)
        {
            boats += _agents[i].Kind == AgentKind.Boat ? 1 : 0;
        }

        return boats;
    }

    /// <summary>Loďka od budovy, která pracuje na vodě — hledá se cíleně mezi viditelnými.</summary>
    private bool TrySpawnBoat(Simulation simulation, float minX, float minY, float maxX, float maxY)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            var buildings = pass == 0 ? simulation.Buildings : simulation.NpcBuildings;
            if (buildings.Length == 0)
            {
                continue;
            }

            int start = _random.Next(buildings.Length);
            for (int step = 0; step < buildings.Length; step++)
            {
                ref readonly var building = ref buildings[(start + step) % buildings.Length];
                float x = (building.X + 0.5f) * TileSize;
                float y = (building.Y + 0.5f) * TileSize;
                if (x < minX || x > maxX || y < minY || y > maxY)
                {
                    continue;
                }

                if (!_worksOnWater[building.DefIndex] || !TryFindWaterNear(simulation, building, out float launchX, out float launchY))
                {
                    continue;
                }

                var boat = new Agent
                {
                    X = launchX,
                    Y = launchY,
                    Kind = AgentKind.Boat,
                    Speed = BoatSpeed,
                    Phase = (float)_random.NextDouble() * 10f,
                };
                PickWaterTarget(simulation, launchX, launchY, 0f, 0f, out boat.TargetX, out boat.TargetY);
                _agents[Count++] = boat;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Dům, u kterého se někdo objeví — hráčovy budovy i domy objevených cizích
    /// měst (cizí napřed v třetině případů, jinak by se na ně nedostalo).
    /// </summary>
    private bool TryPickAnchor(Simulation simulation, out float centerX, out float centerY)
    {
        var foreign = simulation.NpcBuildings;
        var buildings = _random.Next(3) == 0 && foreign.Length > 0 ? foreign : simulation.Buildings;
        if (buildings.Length == 0)
        {
            centerX = 0f;
            centerY = 0f;
            return false;
        }

        ref readonly var anchor = ref buildings[_random.Next(buildings.Length)];
        centerX = (anchor.X + 0.5f) * TileSize;
        centerY = (anchor.Y + 0.5f) * TileSize;
        return true;
    }

    /// <summary>
    /// Další krok: s cílem po síti (soused, který přiblíží) nebo rovnou o dlaždici;
    /// do neprůchodného se nejde — cíl se zahodí (obcházení by bylo hledání cesty).
    /// Bez cíle staré toulání.
    /// </summary>
    private void NextStep(Simulation simulation, ref Agent agent, float headingX, float headingY)
    {
        if (!agent.HasDestination)
        {
            PickTarget(simulation, agent.X, agent.Y, agent.FollowsRoads, headingX, headingY, out agent.TargetX, out agent.TargetY);
            return;
        }

        float goalX = agent.DestinationX - agent.X;
        float goalY = agent.DestinationY - agent.Y;
        float length = MathF.Sqrt(goalX * goalX + goalY * goalY);
        if (length > 0.1f)
        {
            goalX /= length;
            goalY /= length;
        }

        if (agent.FollowsRoads && TryStepAlongRoad(simulation, agent.X, agent.Y, goalX, goalY, out agent.TargetX, out agent.TargetY))
        {
            return;
        }

        float stepX = agent.X + goalX * TileSize;
        float stepY = agent.Y + goalY * TileSize;
        if (IsPassable(simulation, stepX, stepY))
        {
            agent.TargetX = stepX;
            agent.TargetY = stepY;
            return;
        }

        agent.HasDestination = false;
        PickTarget(simulation, agent.X, agent.Y, agent.FollowsRoads, headingX, headingY, out agent.TargetX, out agent.TargetY);
    }

    /// <summary>
    /// Budova, ke které chodec jde — podle pochůzky, z okolí přes index zástavby
    /// (ani ve městě o statisících budov to nestojí víc). Půlka lidí jde
    /// k události, je-li poblíž.
    /// </summary>
    private bool TryPickDestination(Simulation simulation, float fromX, float fromY, Errand errand, out float destinationX, out float destinationY)
    {
        destinationX = 0f;
        destinationY = 0f;
        int x = TileOf(fromX);
        int y = TileOf(fromY);

        if (Attraction is { } attraction && _random.NextDouble() < AttractionShare
            && Squared(fromX - attraction.X, fromY - attraction.Y) < Squared(AttractionRangeTiles * TileSize, 0f))
        {
            // Rozptyl kolem stánků — dav se shlukne, ne stojí v jednom bodě.
            destinationX = attraction.X + ((float)_random.NextDouble() - 0.5f) * 3f * TileSize;
            destinationY = attraction.Y + ((float)_random.NextDouble() - 0.5f) * 3f * TileSize;
            return true;
        }

        simulation.BuildingsIn(x - ErrandRadiusTiles, y - ErrandRadiusTiles, x + ErrandRadiusTiles, y + ErrandRadiusTiles, _nearby);
        if (_nearby.Count == 0)
        {
            return false;
        }

        // Losuje se z těch, co k pochůzce sedí (reservoir sampling); rezervou kterákoli.
        var buildings = simulation.Buildings;
        int chosen = -1;
        int matches = 0;
        int fallback = _nearby[_random.Next(_nearby.Count)];
        for (int i = 0; i < _nearby.Count; i++)
        {
            int index = _nearby[i];
            if (index < 0 || index >= buildings.Length || !Suits(errand, _content.Buildings[buildings[index].DefIndex]))
            {
                continue;
            }

            matches++;
            if (_random.Next(matches) == 0)
            {
                chosen = index;
            }
        }

        if (chosen < 0)
        {
            chosen = fallback;
            if (chosen < 0 || chosen >= buildings.Length)
            {
                return false;
            }
        }

        // Práh, ne střed — k budově se dochází zvenčí. Oproti MonoGame (vždy
        // Y + 1,15) pod spodní hranou půdorysu: u budovy 2×2 a větší by jinak
        // chodec došel doprostřed domu a postával v něm.
        ref readonly var building = ref buildings[chosen];
        var def = _content.Buildings[building.DefIndex];
        destinationX = (building.X + def.FootprintWidth * 0.5f) * TileSize;
        destinationY = (building.Y + def.FootprintHeight + 0.15f) * TileSize;
        return true;
    }

    private static bool Suits(Errand errand, BuildingDef def) => errand switch
    {
        Errand.Home => def.HousingCapacity > 0,
        Errand.Work => def.HousingCapacity == 0 && def.WorkerSlots > 0,
        _ => true,
    };

    /// <summary>Kdo se drží silnic, míří na sousední dlaždici cesty; ostatní se toulají.</summary>
    private void PickTarget(Simulation simulation, float fromX, float fromY, bool followsRoads, float headingX, float headingY, out float targetX, out float targetY)
    {
        if (followsRoads && TryStepAlongRoad(simulation, fromX, fromY, headingX, headingY, out targetX, out targetY))
        {
            return;
        }

        for (int attempt = 0; attempt < 8; attempt++)
        {
            float x = fromX + ((float)_random.NextDouble() - 0.5f) * 10f * TileSize;
            float y = fromY + ((float)_random.NextDouble() - 0.5f) * 10f * TileSize;
            if (IsPassable(simulation, x, y))
            {
                targetX = x;
                targetY = y;
                return;
            }
        }

        targetX = fromX; // nic vhodného → počkej na místě
        targetY = fromY;
    }

    /// <summary>
    /// Krok po síti: ze čtyř sousedů cesta, která nejlíp drží směr (plus špetka
    /// náhody, ať se doprava na křižovatkách rozdělí), s rozptylem napříč cestou.
    /// </summary>
    private bool TryStepAlongRoad(Simulation simulation, float fromX, float fromY, float headingX, float headingY, out float targetX, out float targetY)
    {
        int x = TileOf(fromX);
        int y = TileOf(fromY);
        bool hasHeading = headingX * headingX + headingY * headingY > 0.01f;
        float bestScore = float.MinValue;
        int bestDx = 0;
        int bestDy = 0;
        bool found = false;
        for (int i = 0; i < 4; i++)
        {
            int dx = i == 0 ? 1 : i == 1 ? -1 : 0;
            int dy = i == 2 ? 1 : i == 3 ? -1 : 0;
            if (!simulation.HasRoadAt(x + dx, y + dy))
            {
                continue;
            }

            float score = (hasHeading ? headingX * dx + headingY * dy : 0f) + (float)_random.NextDouble() * 0.35f;
            if (score > bestScore)
            {
                bestScore = score;
                bestDx = dx;
                bestDy = dy;
                found = true;
            }
        }

        if (!found)
        {
            targetX = fromX;
            targetY = fromY;
            return false;
        }

        float jitter = ((float)_random.NextDouble() - 0.5f) * TileSize * 0.35f;
        targetX = (x + bestDx + 0.5f) * TileSize + (bestDx == 0 ? jitter : 0f);
        targetY = (y + bestDy + 0.5f) * TileSize + (bestDy == 0 ? jitter : 0f);
        return true;
    }

    private bool TryFindWaterNear(Simulation simulation, in BuildingInstance building, out float x, out float y)
    {
        var def = _content.Buildings[building.DefIndex];
        for (int ty = building.Y - 1; ty <= building.Y + def.FootprintHeight; ty++)
        {
            for (int tx = building.X - 1; tx <= building.X + def.FootprintWidth; tx++)
            {
                if (IsOpenWater(simulation, tx, ty))
                {
                    x = (tx + 0.5f) * TileSize;
                    y = (ty + 0.5f) * TileSize;
                    return true;
                }
            }
        }

        x = 0f;
        y = 0f;
        return false;
    }

    /// <summary>Kam loďka popluje: náhodný bod poblíž, jen po volné vodě.</summary>
    private void PickWaterTarget(Simulation simulation, float fromX, float fromY, float headingX, float headingY, out float targetX, out float targetY)
    {
        bool hasHeading = headingX != 0f || headingY != 0f;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float angle = hasHeading
                ? MathF.Atan2(headingY, headingX) + ((float)_random.NextDouble() - 0.5f) * 1.2f
                : (float)_random.NextDouble() * MathF.PI * 2f;
            float distance = (2f + (float)_random.NextDouble() * 4f) * TileSize;
            float x = fromX + MathF.Cos(angle) * distance;
            float y = fromY + MathF.Sin(angle) * distance;
            if (IsOpenWater(simulation, TileOf(x), TileOf(y)))
            {
                targetX = x;
                targetY = y;
                return;
            }
        }

        targetX = fromX;
        targetY = fromY;
    }

    /// <summary>Volná voda — ne most, ne budova; loď po mostě neplave.</summary>
    private bool IsOpenWater(Simulation simulation, int x, int y) =>
        _content.Biomes[simulation.BiomeAt(x, y)].IsWater
        && !simulation.HasRoadAt(x, y) && !simulation.IsOccupied(x, y) && !simulation.IsNpcOccupied(x, y);

    private bool IsPassable(Simulation simulation, float worldX, float worldY)
    {
        int tileX = TileOf(worldX);
        int tileY = TileOf(worldY);
        return !simulation.IsOccupied(tileX, tileY) && !simulation.IsNpcOccupied(tileX, tileY)
            && !_content.Biomes[simulation.BiomeAt(tileX, tileY)].IsWater;
    }

    private static bool IsNextToWater(Simulation simulation, float x, float y)
    {
        int tileX = TileOf(x);
        int tileY = TileOf(y);
        return simulation.IsWaterAt(tileX + 1, tileY) || simulation.IsWaterAt(tileX - 1, tileY)
            || simulation.IsWaterAt(tileX, tileY + 1) || simulation.IsWaterAt(tileX, tileY - 1);
    }

    /// <summary>I ten, kdo stojí, musí zmizet za obzorem — jinak by se v bazénu nasčítali.</summary>
    private static bool IsOutOfSight(float x, float y, float minX, float minY, float maxX, float maxY) =>
        x < minX - DespawnMargin || x > maxX + DespawnMargin || y < minY - DespawnMargin || y > maxY + DespawnMargin;

    private static float Squared(float x, float y) => x * x + y * y;

    private static int TileOf(float worldPixels) => (int)MathF.Floor(worldPixels / TileSize);

    /// <summary>Jeden chodec (vozík, loďka). Struktura v plochém poli.</summary>
    public struct Agent
    {
        /// <summary>Poloha nohou ve světových pixelech.</summary>
        public float X;

        /// <summary>Poloha nohou ve světových pixelech.</summary>
        public float Y;

        /// <summary>Nejbližší bod, ke kterému jde (krok po silnici).</summary>
        public float TargetX;

        /// <summary>Nejbližší bod, ke kterému jde.</summary>
        public float TargetY;

        /// <summary>Kam má namířeno doopravdy — práh budovy.</summary>
        public float DestinationX;

        /// <summary>Kam má namířeno doopravdy.</summary>
        public float DestinationY;

        /// <summary>Má vůbec kam jít? Bez cíle se toulá.</summary>
        public bool HasDestination;

        /// <summary>Dlaždice minulého snímku (došlap jen při vstupu na novou).</summary>
        public int LastTileX;

        /// <summary>Dlaždice minulého snímku.</summary>
        public int LastTileY;

        /// <summary>Drží se silnic? Vozy vždy, lidé zhruba napůl.</summary>
        public bool FollowsRoads;

        /// <summary>Druh.</summary>
        public AgentKind Kind;

        /// <summary>Rychlost (světové pixely za s).</summary>
        public float Speed;

        /// <summary>Fáze kroku (poskakování, houpání).</summary>
        public float Phase;

        /// <summary>Dívá se doleva.</summary>
        public bool FaceLeft;

        /// <summary>Kolik sekund ještě postojí.</summary>
        public float LingerSeconds;
    }
}
