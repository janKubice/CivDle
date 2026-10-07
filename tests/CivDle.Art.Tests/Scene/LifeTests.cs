using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Life;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Ambientní život (docs/unity/04-roadmapa.md, F4 bod 6): mozky v Logic
/// (provoz, …) a jejich kresba — jen u kamery, s městem roste, nic
/// nealokuje a do simulace nezapisuje.
/// </summary>
public sealed class LifeTests
{
    [Fact]
    public void TrafficDrivesOnTheRoadsOnlyNearTheCameraAndGrowsWithTheCity()
    {
        var (content, sim) = RoadGrid();
        var traffic = new Traffic(content, seed: 3);

        // Bez lidí žádný provoz.
        Step(traffic, sim, 2f, 50);
        Assert.Equal(0, traffic.Count);

        sim.SetPopulationForTest(Traffic.PeoplePerVehicle * 20);
        Step(traffic, sim, 2f, 400);
        Assert.InRange(traffic.Count, 1, Traffic.DesiredCount(sim));
        for (int i = 0; i < traffic.Count; i++)
        {
            ref readonly var vehicle = ref traffic[i];
            Assert.True(sim.IsRoad((int)MathF.Floor(vehicle.X / 16f), (int)MathF.Floor(vehicle.Y / 16f)), "vozidlo jede po silnici");
            Assert.True(Math.Abs(vehicle.DirectionX) + Math.Abs(vehicle.DirectionY) == 1, "po silnici se nejezdí šikmo");
        }

        // Z výšky provoz zmizí.
        traffic.Update(0.05f, sim, 0.3f, 0f, 0f, 640f, 640f);
        Assert.Equal(0, traffic.Count);
    }

    [Fact]
    public void VehiclesAreDrawnTurnedAlongTheRoadWithAShadowAndNightLights()
    {
        var (content, sim) = RoadGrid();
        sim.SetPopulationForTest(Traffic.PeoplePerVehicle * 20);
        var traffic = new Traffic(content, seed: 5);
        Step(traffic, sim, 2f, 200);
        Assert.True(traffic.Count > 0);

        var painter = new TrafficPainter(content, new SpriteCatalog(content.Fauna, content.Buildings.All));
        var day = new RecordingSink();
        painter.Paint(traffic, nightFactor: 0f, day);
        // Každé vozidlo: stín (nebo náhradní obdélník, když sprite chybí) — ve dne nic víc.
        Assert.Equal(traffic.Count, day.Fills.Count);
        Assert.All(day.Rotated, sprite => Assert.StartsWith("vehicle.", sprite.Id));

        var night = new RecordingSink();
        painter.Paint(traffic, nightFactor: 1f, night);
        Assert.True(night.Fills.Count >= day.Fills.Count);
        Assert.Equal(0f, Traffic.Heading(1, 0));
        Assert.Equal(MathF.PI, Traffic.Heading(-1, 0));
    }

    [Fact]
    public void BalloonsRiseOnlyFromTheirHomeInTheRightEraAndCastAShadow()
    {
        var (content, sim) = RoadGrid();
        var air = new AirTraffic(content, seed: 9);
        int home = content.Buildings.IndexOf("scout_balloon");
        Assert.Equal(PlacementResult.Ok, sim.DebugPlaceBuilding(home, 12, 12));
        sim.DebugCompleteConstruction();

        // Před dobou železnou balon nelétá.
        Fly(air, sim, 40);
        Assert.Equal(0, air.Count);

        Assert.True(sim.DebugGrantTech(content.Techs.IndexOf("iron_working")));
        Fly(air, sim, 40);
        Assert.True(air.Count > 0, "od vyhlídkové stanice vzlétl balon");
        Assert.Equal("balloon", content.Aircraft[air[0].DefIndex].Id);

        var painter = new AirTrafficPainter(content, new SpriteCatalog(content.Fauna, content.Buildings.All));
        var sink = new RecordingSink();
        painter.Paint(air, sink);
        Assert.Equal(air.Count * 2, sink.Sprites.Count);
        Assert.Contains(sink.Sprites, sprite => sprite.Tint == AirTrafficPainter.Shadow);

        air.Update(0.05f, sim, 0.2f, 0f, 0f, 640f, 640f);
        Assert.Equal(0, air.Count);
    }

    [Fact]
    public void HerdsGrazeOnOpenLandAndShyAnimalsFleeFromPeople()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.DebugSetTimeOfDay(0.5);
        var fauna = new Fauna(content, seed: 11);
        for (int i = 0; i < 200; i++)
        {
            fauna.Update(0.05f, sim, 2f, 0f, 0f, 960f, 540f);
        }

        Assert.InRange(fauna.Count, 2, Fauna.MaxCritters);
        Assert.NotEmpty(fauna.SeenSpecies);
        for (int i = 0; i < fauna.Count; i++)
        {
            Assert.True(content.Fauna[fauna[i].DefIndex].BiomeMask[content.Biomes.IndexOf("grassland")], "zvíře žije ve svém biomu");
        }

        // Člověk přímo mezi zvířaty: plachá se dají na útěk.
        int shy = -1;
        for (int i = 0; i < fauna.Count && shy < 0; i++)
        {
            shy = content.Fauna[fauna[i].DefIndex].Shy ? i : -1;
        }

        if (shy >= 0)
        {
            fauna.People = new OnePerson(fauna[shy].X + 4f, fauna[shy].Y);
            fauna.Update(0.016f, sim, 2f, 0f, 0f, 960f, 540f);
            Assert.True(fauna.FleeingCount > 0, "plaché zvíře utíká před člověkem");
        }

        var painter = new FaunaPainter(content, new SpriteCatalog(content.Fauna, content.Buildings.All));
        var sink = new RecordingSink();
        painter.Paint(fauna, sink);
        Assert.Equal(fauna.Count, sink.Sprites.Count + sink.Fills.Count);

        fauna.Update(0.05f, sim, 0.3f, 0f, 0f, 960f, 540f);
        Assert.Equal(0, fauna.Count);
    }

    [Fact]
    public void PeopleWalkOnErrandsArriveLingerAndWearPaths()
    {
        var (content, sim) = RoadGrid();
        int house = content.Buildings.IndexOf("house");
        for (int by = 0; by < 40; by += 5)
        {
            for (int bx = 0; bx < 40; bx += 5)
            {
                sim.TryPlaceBuildingFree(house, bx + 1, by + 1);
                sim.TryPlaceBuildingFree(house, bx + 3, by + 2);
            }
        }

        sim.DebugCompleteConstruction();
        sim.DebugSetTimeOfDay(0.55); // odpoledne — plná ulice
        sim.SetPopulationForTest(800);
        var agents = new Agents(content, seed: 13);
        for (int i = 0; i < 3000; i++)
        {
            agents.Update(0.05f, sim, 2f, 0f, 0f, 640f, 640f);
        }

        Assert.InRange(agents.Count, 10, Agents.DesiredCount(sim));
        Assert.True(agents.Arrivals > 0, "někdo někam došel");
        Assert.True(agents.Footfall.Count > 0, "lidé šlapou mimo cesty");
        // Kulisa nehledá cestu: kdo jde rovnou k cíli, může projít rohem domu.
        // Většina ale musí být venku — v domě se nepostává (práh je pod půdorysem).
        int inside = 0;
        for (int i = 0; i < agents.Count; i++)
        {
            ref readonly var agent = ref agents[i];
            if (agent.Kind != AgentKind.Boat && sim.IsOccupied((int)MathF.Floor(agent.X / 16f), (int)MathF.Floor(agent.Y / 16f)))
            {
                inside++;
            }
        }

        Assert.True(inside * 4 <= agents.Count, $"v budovách stojí {inside} z {agents.Count}");

        // V noci je venku míň lidí.
        sim.DebugSetTimeOfDay(0.02);
        Assert.True(Agents.DesiredCount(sim) < Agents.MaxAgents / 2);

        var painter = new AgentPainter(new SpriteCatalog(content.Fauna, content.Buildings.All));
        var sink = new RecordingSink();
        painter.Paint(agents, sink);
        Assert.Equal(agents.Count, sink.Sprites.Count);

        Assert.True(agents.TryPoke(agents[0].X + 2f, agents[0].Y, 10f, out float pokedX, out _));
        Assert.Equal(agents[0].X, pokedX);

        agents.Update(0.05f, sim, 0.3f, 0f, 0f, 640f, 640f);
        Assert.Equal(0, agents.Count);
    }

    [Fact]
    public void WornPathsShowWhereFeetGoButNotOnRoadsOrUnderHouses()
    {
        var (content, sim) = RoadGrid();
        var footfall = new FootfallMap();
        for (int i = 0; i < 20; i++)
        {
            footfall.Step(2, 2);   // louka
            footfall.Step(0, 0);   // silnice
        }

        footfall.Step(3, 3);       // jeden krok — ještě nic
        var sink = new RecordingSink();
        int painted = WornPathPainter.Paint(footfall, sim, new Logic.Primitives.RectI(-50, -50, 400, 400), sink);
        Assert.Equal(1, painted);
        Assert.Equal(new Logic.Primitives.RectI(32, 32, 16, 16), sink.Fills[0].Rect);

        // Stopy vyprchají.
        for (int i = 0; i < 200; i++)
        {
            footfall.Update(2f);
        }

        Assert.Equal(0, footfall.Count);
    }

    private sealed class OnePerson : IPeoplePositions
    {
        private readonly float _x;
        private readonly float _y;

        public OnePerson(float x, float y)
        {
            _x = x;
            _y = y;
        }

        public int PeopleCount => 1;

        public void PersonAt(int index, out float x, out float y)
        {
            x = _x;
            y = _y;
        }
    }

    private static void Fly(AirTraffic air, Simulation sim, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            air.Update(0.1f, sim, 2f, 0f, 0f, 640f, 640f);
        }
    }

    /// <summary>Mřížka silnic 40×40 dlaždic s ulicí každou pátou řadou i sloupec.</summary>
    private static (GameContent Content, Simulation Sim) RoadGrid()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugFillStorages();
        for (int a = 0; a < 40; a++)
        {
            for (int b = 0; b < 40; b += 5)
            {
                sim.AddRoadTileForTest(a, b);
                sim.AddRoadTileForTest(b, a);
            }
        }

        return (content, sim);
    }

    private static void Step(Traffic traffic, Simulation sim, float zoom, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            traffic.Update(0.05f, sim, zoom, 0f, 0f, 640f, 640f);
        }
    }
}
