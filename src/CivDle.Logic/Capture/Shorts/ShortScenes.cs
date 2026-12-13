using CivDle.Core.Content;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.Logic.Capture.Shorts;

/// <summary>
/// Kulisy pro shorty: hotové město, velkoměsto, kolonie, svět od nuly, výzva —
/// a hledání míst, kam namířit kameru (pobřeží, biom, landmark, volná parcela).
///
/// <para>Většinu práce dělají fixtury fotek do obchodu (<see cref="StoreShots"/>,
/// <see cref="CityFixture"/>, <see cref="MetropolisFixture"/>,
/// <see cref="ColonyFixture"/>) — shorty mají ukazovat totéž, co obrázky na
/// Steamu, jen v pohybu.</para>
/// </summary>
public static class ShortScenes
{
    /// <summary>Svět jako fotka do obchodu (město, metropole, kolonie) ve chvíli daného námětu.</summary>
    public static Func<ShortWorlds, ShortStage> Store(ShotSubject subject, long seed, double minutes = 16, string? world = null, bool metropolis = false) =>
        worlds =>
        {
            var shot = new StoreShot($"short-{subject}", subject, minutes, 3f, seed, world, Hud: false, Metropolis: metropolis);
            var (sim, x, y) = StoreShots.Prepare(worlds.Galaxy, shot);
            return new ShortStage(sim, x, y);
        };

    /// <summary>
    /// Nový svět bez jediné stavby: táborák na místě startu. Populace roste
    /// <paramref name="growthBoost"/>× rychleji, ať časosběr stihne velkoměsto.
    /// </summary>
    public static Func<ShortWorlds, ShortStage> Fresh(long seed, double growthBoost = 6, int ascensions = 0) =>
        worlds =>
        {
            var home = worlds.Home;
            var fast = home.WithGameplay(home.Gameplay with
            {
                PopulationGrowthPerSecond = home.Gameplay.PopulationGrowthPerSecond * growthBoost,
            });
            var preset = fast.WorldGen.Presets[fast.WorldGen.DefaultPresetIndex];
            var sim = new Simulation(fast, new ProceduralTerrain(fast.Biomes, preset, seed), seed);
            sim.SkipTutorial();
            if (ascensions > 0)
            {
                sim.DebugGrantAscensionLevels(ascensions);
            }

            var (x, y) = StartSiteFinder.Find(sim);
            return new ShortStage(sim, x, y);
        };

    /// <summary>Výzva (jiná pravidla světa) odehraná náhradním hráčem po <paramref name="minutes"/> minut.</summary>
    public static Func<ShortWorlds, ShortStage> Challenge(string scenarioId, double minutes) =>
        worlds =>
        {
            var home = worlds.Home;
            int index = -1;
            for (int i = 0; i < home.Scenarios.Count; i++)
            {
                if (home.Scenarios[i].Id == scenarioId)
                {
                    index = i;
                }
            }

            if (index < 0)
            {
                throw new InvalidOperationException($"Výzva {scenarioId} v datech není.");
            }

            var sim = ScenarioWorld.Create(home, index);
            sim.SkipTutorial();
            var (x, y) = StartSiteFinder.Find(sim);
            var player = new OpeningPlayer(sim, x, y);
            player.Play((int)(minutes * 60 * Simulation.TicksPerSecond));
            sim.DebugCompleteConstruction();
            return new ShortStage(sim, sim.CityCenterX, sim.CityCenterY);
        };

    /// <summary>
    /// Naváže na svět předchozího záběru (stejné město o kus dál v čase):
    /// <paramref name="advance"/> posune simulaci a může vrátit nové ohnisko.
    /// </summary>
    /// <para>Svět se <b>zkopíruje</b> (uložení a načtení): scéna hry se hledá podle
    /// instance simulace a se stejnou instancí by se našla ještě ta stará, která
    /// se vzápětí zruší — i se světem záběru, který na ní visí.</para>
    public static Func<ShortWorlds, ShortStage> Continue(Func<Simulation, (int X, int Y)?>? advance = null) =>
        worlds =>
        {
            var previous = worlds.Previous ?? throw new InvalidOperationException("Navazující záběr nemá předchozí svět.");
            var sim = Copy(previous.Simulation);
            var focus = advance?.Invoke(sim);
            return focus is { } f ? new ShortStage(sim, f.X, f.Y) : new ShortStage(sim, previous.FocusX, previous.FocusY);
        };

    /// <summary>Kopie světa přes save (stejný stav, nová instance).</summary>
    public static Simulation Copy(Simulation sim)
    {
        var content = sim.Content;
        int preset = content.World.PresetIndex >= 0 ? content.World.PresetIndex : content.WorldGen.DefaultPresetIndex;
        var metadata = new SaveMetadata(sim.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
            content.WorldGen.Presets[preset].Id, DateTime.UtcNow);
        var serializer = new SaveGameSerializer();
        using var stream = new MemoryStream();
        serializer.Write(stream, sim, metadata);
        stream.Position = 0;
        return serializer.Read(stream, content).Simulation;
    }

    /// <summary>Upraví připravený svět (další krok kulisy) a vrátí nové ohnisko.</summary>
    public static Func<ShortWorlds, ShortStage> Then(this Func<ShortWorlds, ShortStage> stage, Func<ShortStage, ShortStage> next) =>
        worlds => next(stage(worlds));

    /// <summary>
    /// Přesune ohnisko na nejhustší vysokou zástavbu v okolí (buňky 12×12 vážené
    /// výškou budov). Velkoměsto má kolem středu parky — záběr „rozsvícené
    /// město" na ně mířil a z města byly jen stromy.
    /// </summary>
    public static ShortStage DenseFocus(ShortStage stage, int radius = 90)
    {
        const int cell = 12;
        var sim = stage.Simulation;
        var weights = new Dictionary<(int, int), double>();
        var buildings = sim.Buildings;
        for (int i = 0; i < buildings.Length; i++)
        {
            var b = buildings[i];
            if (Math.Abs(b.X - stage.FocusX) > radius || Math.Abs(b.Y - stage.FocusY) > radius)
            {
                continue;
            }

            var def = sim.Content.Buildings[b.DefIndex];
            double weight = def.FootprintWidth * def.FootprintHeight * (1 + def.VisualHeight);
            var key = (FloorDiv(b.X, cell), FloorDiv(b.Y, cell));
            weights[key] = weights.TryGetValue(key, out double w) ? w + weight : weight;
        }

        if (weights.Count == 0)
        {
            return stage;
        }

        // Nejtěžší buňka; při shodě bližší ke středu (ať záběr nesklouzne na okraj).
        var best = weights.OrderByDescending(pair => pair.Value)
            .ThenBy(pair => Math.Abs(pair.Key.Item1 * cell - stage.FocusX) + Math.Abs(pair.Key.Item2 * cell - stage.FocusY))
            .First().Key;
        return new ShortStage(sim, best.Item1 * cell + cell / 2, best.Item2 * cell + cell / 2);
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

    /// <summary>Hraje za hráče při časosběru (<see cref="ShortSegment.Advance"/>).</summary>
    public static void PlayOpening(ShortContext context, int ticks)
    {
        if (!context.State.TryGetValue("opening", out var stored))
        {
            stored = new OpeningPlayer(context.Simulation, context.FocusX, context.FocusY);
            context.State["opening"] = stored;
        }

        ((OpeningPlayer)stored).Play(ticks);
    }

    /// <summary>Odtiká simulaci (herní sekundy) — přetočení mezi záběry.</summary>
    public static void Skip(Simulation sim, double seconds)
    {
        long ticks = (long)(seconds * Simulation.TicksPerSecond);
        for (long t = 0; t < ticks; t++)
        {
            sim.Tick();
        }
    }

    /// <summary>Tiká, dokud podmínka neplatí (nejvýš <paramref name="hours"/> herních hodin).</summary>
    public static bool TickUntil(Simulation sim, Func<bool> condition, double hours = 6)
    {
        long limit = (long)(hours * 3600 * Simulation.TicksPerSecond);
        for (long t = 0; t < limit; t++)
        {
            if (condition())
            {
                return true;
            }

            sim.Tick();
        }

        return condition();
    }

    /// <summary>Tiká do chvíle, kdy nad městem začne dané počasí (podle id z <c>weather.json</c>).</summary>
    public static bool TickUntilWeather(Simulation sim, string weatherId, double hours = 12)
    {
        int index = -1;
        for (int i = 0; i < sim.Content.Weather.Count; i++)
        {
            if (sim.Content.Weather[i].Id == weatherId)
            {
                index = i;
            }
        }

        return index >= 0 && TickUntil(sim, () => sim.CurrentWeatherIndex == index, hours);
    }

    /// <summary>
    /// Nejbližší místo daného biomu (celý čtverec <paramref name="square"/>×<paramref name="square"/>),
    /// hledá se po soustředných čtvercích od města.
    /// </summary>
    public static (int X, int Y)? FindBiome(Simulation sim, IReadOnlyCollection<string> biomeIds, int fromX, int fromY, int square = 9, int maxRadius = 900, int step = 4)
    {
        var wanted = new HashSet<int>();
        for (int i = 0; i < sim.Content.Biomes.Count; i++)
        {
            if (biomeIds.Contains(sim.Content.Biomes[i].Id))
            {
                wanted.Add(i);
            }
        }

        if (wanted.Count == 0)
        {
            return null;
        }

        int half = square / 2;
        for (int r = 0; r <= maxRadius; r += step)
        {
            for (int dy = -r; dy <= r; dy += step)
            {
                for (int dx = -r; dx <= r; dx += step)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                    {
                        continue;
                    }

                    int x = fromX + dx;
                    int y = fromY + dy;
                    if (AllIn(sim, wanted, x - half, y - half, square))
                    {
                        return (x, y);
                    }
                }
            }
        }

        return null;
    }

    private static bool AllIn(Simulation sim, HashSet<int> wanted, int x0, int y0, int square)
    {
        for (int y = y0; y < y0 + square; y += 2)
        {
            for (int x = x0; x < x0 + square; x += 2)
            {
                if (!wanted.Contains(sim.BiomeAt(x, y)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Nejbližší landmark daného id (podle <c>landmarks.json</c>).</summary>
    public static (int X, int Y)? FindLandmark(Simulation sim, string landmarkId, int fromX, int fromY, int maxRadius = 700)
    {
        int wanted = sim.Content.Landmarks.IndexOf(landmarkId);
        if (wanted < 0)
        {
            return null;
        }

        for (int r = 0; r <= maxRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r && sim.LandmarkAt(fromX + dx, fromY + dy) == wanted)
                    {
                        return (fromX + dx, fromY + dy);
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Volná stavební parcela <paramref name="width"/>×<paramref name="height"/> co nejblíž
    /// k městu (bez budov, silnic a vody) — pro tažení zóny nebo stavbu před kamerou.
    /// </summary>
    public static (int X, int Y)? FindFreeLot(Simulation sim, int width, int height, int fromX, int fromY, int minRadius = 4, int maxRadius = 80)
    {
        int house = sim.Content.Buildings.IndexOf("house");
        for (int r = minRadius; r <= maxRadius; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                    {
                        continue;
                    }

                    int x0 = fromX + dx;
                    int y0 = fromY + dy;
                    if (IsFree(sim, house, x0, y0, width, height))
                    {
                        return (x0, y0);
                    }
                }
            }
        }

        return null;
    }

    private static bool IsFree(Simulation sim, int house, int x0, int y0, int width, int height)
    {
        for (int y = y0 - 1; y <= y0 + height; y++)
        {
            for (int x = x0 - 1; x <= x0 + width; x++)
            {
                bool inside = x >= x0 && x < x0 + width && y >= y0 && y < y0 + height;
                if (sim.IsOccupied(x, y) || (inside && sim.HasRoadAt(x, y)) || sim.Content.Biomes[sim.BiomeAt(x, y)].IsWater)
                {
                    return false;
                }

                if (inside && house >= 0 && sim.CanPlace(house, x, y) != PlacementResult.Ok)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
