using CivDle.Core.Content;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.Tests.Support;
using CivDle.Core.World;
using Xunit;

namespace CivDle.Core.Tests.Save;

public class SaveGameSerializerTests
{
    private static readonly SaveMetadata Metadata = new(
        Seed: 42, SizeId: "medium", PresetId: "continents",
        SavedAtUtc: new DateTime(2026, 7, 20, 12, 0, 0, DateTimeKind.Utc));

    /// <summary>
    /// Rozehraná hra nad skutečným procedurálním terénem (stejným, jaký si save
    /// zrekonstruuje z presetu + seedu). Budovy se kladou na první vhodné dlaždice.
    /// </summary>
    private static (GameContent Content, Simulation Sim) PlayedGame()
    {
        var content = TestData.LoadRealContent();
        var preset = content.WorldGen.Presets.Single(p => p.Id == "continents");
        var terrain = new ProceduralTerrain(content.Biomes, preset, 42);
        var sim = new Simulation(content, terrain, 42);

        // Dva domy (na road) + pila — na první nalezené vhodné dlaždice u počátku.
        PlaceSome(sim, content.Buildings.IndexOf("house"), 2);
        PlaceSome(sim, content.Buildings.IndexOf("lumber_camp"), 1);
        for (int i = 0; i < 25; i++)
        {
            sim.Tick();
        }

        return (content, sim);
    }

    /// <summary>Postaví N budov na první volné vhodné dlaždice ve spirále od počátku.</summary>
    private static void PlaceSome(Simulation sim, int defIndex, int count)
    {
        int placed = 0;
        for (int radius = 0; radius < 80 && placed < count; radius++)
        {
            for (int y = -radius; y <= radius && placed < count; y++)
            {
                for (int x = -radius; x <= radius && placed < count; x++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != radius)
                    {
                        continue; // jen okraj prstence, ať se místa neopakují
                    }

                    if (sim.TryPlaceBuilding(defIndex, x, y) == PlacementResult.Ok)
                    {
                        placed++;
                    }
                }
            }
        }

        Assert.Equal(count, placed);
    }

    private static MemoryStream Saved(Simulation sim, SaveMetadata metadata)
    {
        var stream = new MemoryStream();
        new SaveGameSerializer().Write(stream, sim, metadata);
        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// Ruční sběr přežije uložení: sázení (odemyká ho dřevo nasbírané rukou)
    /// po „Pokračovat" nezmizí a úkol na ruční sběr nezačne znovu od nuly.
    /// </summary>
    [Fact]
    public void RoundTrip_KeepsHandHarvestAndThePlantingTool()
    {
        var content = TestData.LoadRealContent();
        var original = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("forest")));
        int wood = content.Resources.IndexOf("wood");
        for (int x = 0; x < 400 && !original.IsFeatureUnlocked("plant"); x++)
        {
            original.TryHarvest(x, 0, out _, out _);
        }

        Assert.True(original.IsFeatureUnlocked("plant"), "ruční sběr v lese sázení odemkne");
        long harvested = original.GetHarvestedTotal(wood);

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        Assert.Equal(harvested, loaded.GetHarvestedTotal(wood));
        Assert.True(loaded.IsFeatureUnlocked("plant"), "sázení po načtení zůstane");
    }

    [Fact]
    public void RoundTrip_PreservesGameState()
    {
        var (content, original) = PlayedGame();

        using var stream = Saved(original, Metadata);
        var (loaded, metadata) = new SaveGameSerializer().Read(stream, content);

        Assert.Equal(Metadata, metadata);
        Assert.Equal(original.TickCount, loaded.TickCount);
        Assert.Equal(original.Population, loaded.Population);
        Assert.Equal(original.HousingCapacity, loaded.HousingCapacity);
        Assert.Equal(original.TotalWorkerSlots, loaded.TotalWorkerSlots);
        Assert.Equal(original.Seed, loaded.Seed);

        for (int i = 0; i < content.Resources.Count; i++)
        {
            Assert.Equal(original.GetResource(i), loaded.GetResource(i));
        }

        Assert.Equal(original.Buildings.Length, loaded.Buildings.Length);
        for (int i = 0; i < original.Buildings.Length; i++)
        {
            Assert.Equal(original.Buildings[i].DefIndex, loaded.Buildings[i].DefIndex);
            Assert.Equal(original.Buildings[i].X, loaded.Buildings[i].X);
            Assert.Equal(original.Buildings[i].Y, loaded.Buildings[i].Y);
            Assert.Equal(original.Buildings[i].Progress, loaded.Buildings[i].Progress);
        }

        // Silnice (save v3) se musí zachovat včetně pořadí.
        Assert.NotEmpty(original.RoadTiles);
        Assert.Equal(original.RoadTiles, loaded.RoadTiles);

        // Terén se rekonstruuje z presetu + seedu — musí být identický.
        Assert.Equal(original.BiomeAt(0, 0), loaded.BiomeAt(0, 0));
        Assert.Equal(original.BiomeAt(37, -12), loaded.BiomeAt(37, -12));
    }

    [Fact]
    public void RoundTrip_LoadedGameKeepsSimulating()
    {
        var (content, original) = PlayedGame();
        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        // Determinismus: originál i načtená kopie (stejný terén, seed) musí po
        // dalších ticích souhlasit.
        for (int i = 0; i < 100; i++)
        {
            original.Tick();
            loaded.Tick();
        }

        Assert.Equal(original.Population, loaded.Population);
        Assert.Equal(original.Buildings.Length, loaded.Buildings.Length);
        for (int i = 0; i < content.Resources.Count; i++)
        {
            Assert.Equal(original.GetResource(i), loaded.GetResource(i));
        }
    }

    [Fact]
    public void RoundTrip_KeepsRunningEventEffects()
    {
        // Ignorovaná povodeň nesmí zmizet uložením — jinak by se dal každý
        // postih z události obejít načtením hry. A doběhnout musí přesně
        // tolik, kolik mu zbývalo, jinak by se načtená hra rozešla s původní.
        var (content, original) = PlayedGame();
        int flood = content.Events.IndexOf("river_flood");
        int moveOn = content.Events[flood].Choices.ToList().FindIndex(c => c.Effect is not null);
        Assert.True(original.TryChooseEventOption(flood, moveOn));
        for (int i = 0; i < 30; i++)
        {
            original.Tick();
        }

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        var expected = Assert.Single(original.EventEffects.Active);
        var actual = Assert.Single(loaded.EventEffects.Active);
        Assert.Equal(expected, actual);

        for (int i = 0; i < 100; i++)
        {
            original.Tick();
            loaded.Tick();
        }

        for (int i = 0; i < content.Resources.Count; i++)
        {
            Assert.Equal(original.GetResource(i), loaded.GetResource(i));
        }
    }

    [Fact]
    public void RoundTrip_KeepsTheGovernorResearchChoice()
    {
        // Hráč, který nechal výzkum na guvernérovi, by po načtení našel strom
        // zase stát — a nevěděl by proč.
        var (content, original) = PlayedGame();
        original.Plan.SetChoosesResearch(true);

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        Assert.True(loaded.Plan.ChoosesResearch);
    }

    [Fact]
    public void RoundTrip_PreservesZones()
    {
        // Zóna (save v9) se ukládá přes stabilní ID typu a musí se vrátit beze změny.
        var (content, original) = PlayedGame();
        int residential = content.ZoneTypes.IndexOf("residential");
        Assert.True(original.AddZone(residential, 3, 4, 5, 6));

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        var zone = Assert.Single(loaded.Zones);
        Assert.Equal(residential, zone.TypeIndex);
        Assert.Equal(3, zone.X);
        Assert.Equal(4, zone.Y);
        Assert.Equal(5, zone.Width);
        Assert.Equal(6, zone.Height);
    }

    [Fact]
    public void RoundTrip_PreservesPolicies()
    {
        // Politika (save v10) se ukládá přes stabilní ID a její efekt se po načtení
        // přepočítá ve FinalizeLoad (proto kontrolujeme i odvozený BuildsPerInterval).
        var (content, original) = PlayedGame();
        int rapid = content.Policies.IndexOf("rapid_growth");
        Assert.True(original.TogglePolicy(rapid));
        Assert.Equal(3, original.BuildsPerInterval);

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        Assert.True(loaded.IsPolicyActive(rapid));
        Assert.Equal(3, loaded.BuildsPerInterval);
    }

    [Fact]
    public void RoundTrip_PreservesPollution()
    {
        // Zamoření je stav světa, ne odvozená veličina — kdyby se neukládalo,
        // stačilo by hru vypnout a zapnout, aby byl smog pryč.
        var (content, original) = PlayedGame();
        original.PollutionMap.Emit(12, 34, PollutionKind.Air, 7.5);
        original.PollutionMap.Emit(12, 34, PollutionKind.Soil, 2.25);

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        Assert.Equal(7.5, loaded.PollutionMap.At(12, 34, PollutionKind.Air), 6);
        Assert.Equal(2.25, loaded.PollutionMap.At(12, 34, PollutionKind.Soil), 6);
        Assert.Equal(0, loaded.PollutionMap.At(12, 34, PollutionKind.Water));
    }

    [Fact]
    public void RoundTrip_PreservesTheContractBoard()
    {
        // Nástěnka je rozehraný stav: bez uložení by vypnutí hry smazalo běžící
        // objednávky i to, jak velké nabídky už město dostává.
        var (content, original) = PlayedGame();
        for (int i = 0; i < 600; i++)
        {
            original.Tick(); // ať se stihne vypsat aspoň jedna zakázka
        }

        int slot = -1;
        for (int i = 0; i < original.ContractSlots.Length; i++)
        {
            if (original.ContractSlots[i].IsActive)
            {
                slot = i;
                break;
            }
        }

        Assert.True(slot >= 0, "Nástěnka měla po deseti minutách nabídnout aspoň jednu zakázku.");
        string offeredId = original.ContractAt(slot)!.Id;
        long demand = original.ContractSlots[slot].DemandAmount;

        using var stream = Saved(original, Metadata);
        var (loaded, _) = new SaveGameSerializer().Read(stream, content);

        Assert.Equal(offeredId, loaded.ContractAt(slot)?.Id);
        Assert.Equal(demand, loaded.ContractSlots[slot].DemandAmount);
        Assert.Equal(original.ContractsCompleted, loaded.ContractsCompleted);
    }

    [Fact]
    public void Load_RemapsResourceIdsWhenContentIsReordered()
    {
        // Obsah A: [wood, planks]; obsah B má stejná ID v opačném pořadí.
        var biomes = new[] { TestContent.WaterBiome(), TestContent.LandBiome("grass") };
        var woodFirst = new[]
        {
            new Resource("wood", new RgbColor(1, 1, 1), 5, 1000),
            new Resource("planks", new RgbColor(2, 2, 2), 0, 1000),
        };
        var planksFirst = new[] { woodFirst[1], woodFirst[0] };
        var building = TestContent.SimpleBuilding("hut", biomes.Length);

        var contentA = TestContent.Build(biomes, 1, woodFirst, new[] { building });
        var contentB = TestContent.Build(biomes, 1, planksFirst, new[] { building });

        var sim = new Simulation(contentA, new UniformTerrain(1));
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuilding(0, 2, 2)); // wood: 5 − 1 = 4

        using var stream = Saved(sim, Metadata with { PresetId = "test" });
        var (loaded, _) = new SaveGameSerializer().Read(stream, contentB);

        // V obsahu B je wood na indexu 1 — množství ho musí následovat.
        Assert.Equal(4, loaded.GetResource(contentB.Resources.IndexOf("wood")));
        Assert.Equal(0, loaded.GetResource(contentB.Resources.IndexOf("planks")));
        Assert.Equal(1, loaded.Buildings.Length);
    }

    [Fact]
    public void Load_UnknownBuildingId_SkipsItAndLoadsTheRest()
    {
        // Budova z odinstalovaného modu (nebo zrušeného obsahu) nesmí stát
        // hráče celé město — vynechá se jen ona (tolerantní savy).
        var biomes = new[] { TestContent.WaterBiome(), TestContent.LandBiome("grass") };
        var contentA = TestContent.Build(biomes, 1, buildings: new[]
        {
            TestContent.SimpleBuilding("stara_bouda", biomes.Length),
            TestContent.SimpleBuilding("chalupa", biomes.Length),
        });
        var contentB = TestContent.Build(biomes, 1, buildings: new[]
        {
            TestContent.SimpleBuilding("chalupa", biomes.Length),
        });

        var sim = new Simulation(contentA, new UniformTerrain(1));
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuilding(0, 1, 1)); // stara_bouda
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuilding(1, 5, 5)); // chalupa

        using var stream = Saved(sim, Metadata with { PresetId = "test" });
        var (loaded, _) = new SaveGameSerializer().Read(stream, contentB);

        var survivor = Assert.Single(loaded.Buildings.ToArray());
        Assert.Equal("chalupa", contentB.Buildings[survivor.DefIndex].Id);
    }

    [Fact]
    public void Load_UnknownPreset_FailsWithClearError()
    {
        var (content, sim) = PlayedGame();
        using var stream = Saved(sim, Metadata with { PresetId = "neexistuje" });

        var ex = Assert.Throws<SaveLoadException>(() => new SaveGameSerializer().Read(stream, content));

        Assert.Contains("neexistuje", ex.Message);
    }

    [Fact]
    public void Load_GarbageData_FailsWithSaveLoadException()
    {
        var content = TestData.LoadRealContent();
        using var garbage = new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 });

        Assert.Throws<SaveLoadException>(() => new SaveGameSerializer().Read(garbage, content));
    }

    [Fact]
    public void Load_WrongVersion_FailsWithVersionInMessage()
    {
        var (content, sim) = PlayedGame();
        using var stream = Saved(sim, Metadata);
        var bytes = stream.ToArray();
        bytes[4] = 99; // přepsat verzi v hlavičce (little-endian int za magic "CIVD")

        using var tampered = new MemoryStream(bytes);
        var ex = Assert.Throws<SaveLoadException>(() => new SaveGameSerializer().Read(tampered, content));

        Assert.Contains("99", ex.Message);
    }

    /// <summary>
    /// Useknutí kdekoli — i uprostřed hlavičky sekce. Dřív se konec streamu
    /// v hlavičce bral jako řádný konec těla a hra se načetla bez zbylých
    /// sekcí (tiše, s chybějícím stavem).
    /// </summary>
    [Fact]
    public void Load_TruncatedAnywhere_FailsGracefully()
    {
        var (content, sim) = PlayedGame();
        using var stream = Saved(sim, Metadata);
        var bytes = stream.ToArray();

        for (int tenth = 1; tenth <= 9; tenth++)
        {
            using var truncated = new MemoryStream(bytes, 0, bytes.Length * tenth / 10);
            Assert.Throws<SaveLoadException>(() => new SaveGameSerializer().Read(truncated, content));
        }
    }

    [Fact]
    public void Load_TruncatedFile_FailsGracefully()
    {
        var (content, sim) = PlayedGame();
        using var stream = Saved(sim, Metadata);
        var bytes = stream.ToArray();

        using var truncated = new MemoryStream(bytes, 0, bytes.Length / 3);

        Assert.Throws<SaveLoadException>(() => new SaveGameSerializer().Read(truncated, content));
    }
}
