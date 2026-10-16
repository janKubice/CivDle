using System.Text;
using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Kresba a mozky, které běží každý snímek, v ustáleném stavu nealokují
/// (CLAUDE.md: žádné alokace ve smyčce nad hodně entitami).
///
/// <para><b>Proč tady a ne jen v Unity:</b> Unity (Mono) neumí počítadlo
/// alokací vlákna a halda roste po 4 KB stránkách — PlayMode test pozná, že
/// se alokuje, ale ne kde. Tady .NET počítá na bajt a každá vrstva se měří
/// zvlášť, takže chyba ukáže na viníka. Malé rozdíly Mono (např. řazení
/// s delegátem) hlídá dál PlayMode test.</para>
/// </summary>
public sealed class SteadyAllocationTests
{
    // Zahřátí je dlouhé schválně: lidé napoprvé šlapou na nové dlaždice (stopy
    // ve slovníku) — to je ohraničený rozjezd, ne alokace za snímek.
    private const int WarmupFrames = 2400;
    private const int MeasuredFrames = 600;
    private const float Dt = 0.016f;

    [Theory]
    [InlineData(2.0f)]
    [InlineData(0.7f)]
    [InlineData(0.3f)]
    public void EveryFramePaintersAndLifeDoNotAllocate(float zoom)
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sim = SmallCity(content);
        var sprites = new SpriteCatalog(content.Fauna, content.Buildings.All);
        var sink = new NullSink();

        float centerX = sim.CityCenterX * 16f;
        float centerY = sim.CityCenterY * 16f;
        float halfW = 960f / zoom;
        float halfH = 540f / zoom;
        float minX = centerX - halfW, minY = centerY - halfH, maxX = centerX + halfW, maxY = centerY + halfH;
        var view = new RectI((int)MathF.Floor(minX), (int)MathF.Floor(minY), (int)MathF.Ceiling(maxX - minX), (int)MathF.Ceiling(maxY - minY));
        int tMinX = (int)MathF.Floor(minX / 16f), tMinY = (int)MathF.Floor(minY / 16f);
        int tMaxX = (int)MathF.Ceiling(maxX / 16f), tMaxY = (int)MathF.Ceiling(maxY / 16f);
        float time = 0f;

        // Paměť terénu (bloky 32×32) se plní líně, jak zvěř bloudí po okolí:
        // ohraničený rozjezd, ne ustálený stav. Okolí pohledu se nahřeje předem.
        for (int y = tMinY - 96; y < tMaxY + 96; y++)
        {
            for (int x = tMinX - 96; x < tMaxX + 96; x++)
            {
                sim.BiomeAt(x, y);
            }
        }

        // Mozky a malíři jako v LifeSync, OverlaySync a PropSync.
        var agents = new Agents(content);
        var traffic = new Traffic(content);
        var fauna = new Fauna(content) { People = agents };
        var air = new AirTraffic(content);
        var bubbles = new Bubbles(content);
        var golden = new GoldenSpawn(content);
        var caravans = new Caravans();
        var market = new Market();
        var festival = new Festival();
        var agentPainter = new AgentPainter(sprites);
        var trafficPainter = new TrafficPainter(content, sprites);
        var faunaPainter = new FaunaPainter(content, sprites);
        var airPainter = new AirTrafficPainter(content, sprites);
        var ambient = new AmbientLifePainter(content);
        var events = new TownEventsPainter(content, sprites);
        var zones = new ZonePainter(content);
        var districts = new DistrictPainter(content, sprites);
        var npcCities = new NpcCityPainter(content);
        var pollution = new PollutionPainter(content);
        var stalls = new StallOverlayPainter(content);
        var harvestables = new HarvestablePainter(content, sprites);
        var landmarks = new LandmarkPainter(content, sprites);
        var markers = new MarkerPainter(content, sprites);
        bool individuals = WorldLod.ShowsIndividuals(zoom);

        // Delegáty se vytvoří jednou — v měřené smyčce by alokoval sám test.
        Action<int, int> paintHarvest = (x, y) => harvestables.Paint(sim, x, y, 32, null, sink);
        Action<int, int> paintLandmarks = (x, y) => landmarks.Paint(sim, x, y, 32, sink);

        void EachChunk(Action<int, int> paint)
        {
            for (int y = FloorDiv(tMinY, 32) * 32; y < tMaxY; y += 32)
            {
                for (int x = FloorDiv(tMinX, 32) * 32; x < tMaxX; x += 32)
                {
                    paint(x, y);
                }
            }
        }

        var parts = new (string Name, Action Frame)[]
        {
            ("lidé", () =>
            {
                agents.Update(Dt, sim, zoom, minX, minY, maxX, maxY);
                agentPainter.Paint(agents, sink);
            }),
            ("stezky", () => WornPathPainter.Paint(agents.Footfall, sim, view, sink)),
            ("provoz", () =>
            {
                traffic.Update(Dt, sim, zoom, minX, minY, maxX, maxY);
                trafficPainter.Paint(traffic, 1f, sink);
            }),
            ("kouř a ptáci", () => ambient.Paint(sim, view, zoom, time += Dt, sink)),
            ("zvěř", () =>
            {
                fauna.Update(Dt, sim, zoom, minX, minY, maxX, maxY);
                faunaPainter.Paint(fauna, sink);
            }),
            ("letadla", () =>
            {
                air.Update(Dt, sim, zoom, minX, minY, maxX, maxY);
                airPainter.Paint(air, sink);
            }),
            ("karavana a trh", () =>
            {
                if (sim.IsFeatureUnlocked("roads"))
                {
                    caravans.Update(Dt, sim);
                }

                market.Update(Dt);
                agents.Attraction = market.DrawsCrowd ? market.Position : null;
                events.PaintTrade(caravans, market, sink);
            }),
            ("bubliny a zlato", () =>
            {
                bubbles.Update(Dt, sim);
                golden.Update(Dt, sim, zoom, minX, minY, maxX, maxY);
                events.PaintCollectibles(bubbles, golden, zoom, sink);
            }),
            ("slavnost", () =>
            {
                festival.Update(Dt, sim, minX, maxX, maxY);
                if (festival.IsVisible)
                {
                    FestivalPainter.Paint(festival, sim, view, sink);
                }
            }),
            ("zóny", () =>
            {
                zones.Paint(sim, view, sink);
                zones.PaintPreview(-1, 0, 0, 0, 0, view, sink);
            }),
            ("čtvrti", () => districts.Paint(sim, view, zoom, sink)),
            ("cizí města", () => npcCities.Paint(sim, (int)(centerX / 16f), (int)(centerY / 16f), zoom, sink)),
            ("znečištění", () => pollution.Paint(sim, view, sink)),
            ("hrdla", () => stalls.Paint(sim, view, sink)),
            ("mlha", () => FogPainter.Paint(sim.Fog, view, sink)),
            // Porost a landmarky se pečou do chunků, jen když jsou vidět (PropSync).
            ("porost", () =>
            {
                if (individuals && HarvestablePainter.IsVisible(zoom))
                {
                    EachChunk(paintHarvest);
                }
            }),
            ("landmarky", () =>
            {
                if (zoom >= DetailLevel.Scale(LandmarkPainter.MinZoom))
                {
                    EachChunk(paintLandmarks);
                }
            }),
            ("značky", () =>
            {
                if (individuals && MarkerPainter.ShowsDiscoveries(zoom))
                {
                    markers.PaintDiscoveries(sim, tMinX, tMinY, tMaxX, tMaxY, time, sink);
                }

                if (individuals)
                {
                    markers.PaintPointsOfInterest(sim, tMinX, tMinY, tMaxX, tMaxY, time, sink);
                }
            }),
        };

        for (int i = 0; i < WarmupFrames; i++)
        {
            foreach (var part in parts)
            {
                part.Frame();
            }
        }

        var report = new StringBuilder();
        long total = 0;
        foreach (var part in parts)
        {
            var frame = part.Frame;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < MeasuredFrames; i++)
            {
                frame();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated > 0)
            {
                report.AppendLine($"{part.Name}: {allocated} B za {MeasuredFrames} snímků");
                total += allocated;
            }
        }

        Assert.True(total == 0, $"zoom {zoom}:\n{report}");
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

    /// <summary>Čtvrť jako v PlayMode testu alokací: domy v blocích s ulicemi, v noci.</summary>
    private static Simulation SmallCity(GameContent content)
    {
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        int house = content.Buildings.IndexOf("house");
        for (int y = -30; y < 30; y++)
        {
            for (int x = -30; x < 30; x++)
            {
                if (Mod(x, 4) == 3 || Mod(y, 4) == 3)
                {
                    sim.TryBuildRoad(x, y);
                }
                else
                {
                    sim.DebugPlaceBuilding(house, x, y);
                }
            }
        }

        sim.DebugCompleteConstruction();
        sim.SetPopulationForTest(2000);
        sim.DebugSetTimeOfDay(0.95);
        return sim;
    }

    private static int Mod(int value, int divisor) => ((value % divisor) + divisor) % divisor;

    private sealed class NullSink : IQuadSink
    {
        public void Fill(RectI rect, Rgba color)
        {
        }

        public void Sprite(string id, float x, float y, float width, float height, Rgba tint, bool flipX = false)
        {
        }

        public void SpriteRotated(
            string id, float positionX, float positionY, float width, float height,
            float originX, float originY, float rotation, Rgba tint, bool flipX = false)
        {
        }
    }
}
