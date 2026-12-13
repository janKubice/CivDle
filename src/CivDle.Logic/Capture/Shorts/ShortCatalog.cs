using System.Numerics;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.Logic.Capture.Shorts;

/// <summary>
/// Všechny shorty (svislá videa na sítě) — čísla odpovídají rozpisu
/// <c>docs/steam/shorts-plan.md</c>, odkud se berou i háčky a texty.
///
/// <para>Kód = jak (záběr, kamera, režie), data = co (háček, popisky, datum):
/// texty pro sítě jsou v rozpisu, sem patří jen to, co se natáčí.</para>
/// </summary>
public static class ShortCatalog
{
    /// <summary>Semínko hlavního města záběrů (stejné jako fotky do obchodu).</summary>
    public const long CitySeed = 20260728;

    public static IReadOnlyList<ShortSpec> All { get; } = Build();

    /// <summary>Short podle čísla nebo jména složky (<c>--zabery 1,2,forge-lava</c>).</summary>
    public static IEnumerable<ShortSpec> Select(string? only)
    {
        if (string.IsNullOrWhiteSpace(only))
        {
            return All;
        }

        var wanted = only!.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()).ToHashSet();
        // Jen přesná shoda: „2" nesmí vybrat i 12, 22 a 24.
        return All.Where(spec => wanted.Contains(spec.Number.ToString()) || wanted.Contains(spec.Name));
    }

    private static IReadOnlyList<ShortSpec> Build() => new[]
    {
        OneHutToMetropolis(),
        CityLightsUp(),
        HowBigCanItGet(),
        FourSeasons(),
        GovernorBuilds(),
        SatisfyingBuild(),
        Animals(),
        Ascend(),
        OneHourVsTenHours(),
        HeavensCloudCity(),
        FrostPolarNight(),
        ForgeLava(),
        SixWorlds(),
        FirstSnow(),
        Harbour(),
        NightCityRelax(),
        TrafficThroughTheAges(),
        HutsToSkyscrapers(),
        DrawARoad(),
        Terraforming(),
        NaturalWonders(),
        IntoTheFog(),
        Ufo(),
        MeteorPrayer(),
        DefenceWave(),
        GrandWork(),
        LakeDrain(),
        BackAfterEightHours(),
        StreetToPlanet(),
        StarGate(),
        PlanetIsYourMap(),
        ColonyLanding(),
        Dune(),
        ArchipelagoTides(),
        XenoLivingForest(),
        Challenge(36, "36-flooded-world", "great_flood", "archipelago", zoomFrom: 1.4f, zoomTo: 0.9f),
        Challenge(37, "37-only-sand", "only_sand", "dune"),
        Challenge(38, "38-eternal-night", "eternal_night", "home", night: true, zoomFrom: 3.6f, zoomTo: 3.0f),
    };

    // --- 1 Z jedné chatrče velkoměsto -----------------------------------------------

    private static ShortSpec OneHutToMetropolis() => new(1, "01-one-hut-to-metropolis", "home", new[]
    {
        // Od jara: časosběr projde jarem a létem a skončí na podzim, ne pod sněhem.
        new ShortSegment(18, ShortScenes.Fresh(seed: 777001, growthBoost: 8).Then(stage =>
            {
                CityFixture.TickUntilSeason(stage.Simulation, "spring");
                return stage;
            }), ZoomFrom: 4.6f, ZoomTo: 1.5f,
            SpeedCurve: p => 5 * Math.Pow(90, p),
            Advance: ShortScenes.PlayOpening,
            Direct: FollowGrowth),

        // …a roste dál: velkoměsto, ke kterému hra dojde za desítky hodin.
        new ShortSegment(6, ShortScenes.Store(ShotSubject.Scale, 4242, minutes: 0, metropolis: true),
            ZoomFrom: 1.3f, ZoomTo: 0.62f, ZoomSteps: 2),
    });

    /// <summary>Kamera se během růstu přesune z táboráku nad těžiště města.</summary>
    private static void FollowGrowth(ShortContext context)
    {
        var sim = context.Simulation;
        var start = new Vector2(context.FocusX + 0.5f, context.FocusY + 0.5f);
        var center = new Vector2(sim.CityCenterX + 0.5f, sim.CityCenterY + 0.5f);
        if (sim.Buildings.Length < 4)
        {
            center = start;
        }

        float pull = (float)Math.Pow(context.Progress, 1.6);
        context.CameraTile = Vector2.Lerp(start, center, pull);

        // Den a noc by se při stonásobném zrychlení střídaly několikrát za
        // sekundu a obraz by blikal; světlo drží pozdní dopoledne.
        Hold(context, 0.46);
    }

    /// <summary>
    /// Drží denní dobu v obraze (renderer ji ukáže přes
    /// <see cref="Simulation.DebugShowTimeOfDay"/>, hodiny simulace jdou dál).
    /// Při zrychlení by se jinak den s nocí střídaly a obraz blikal.
    /// </summary>
    private static void Hold(ShortContext context, double timeOfDay) => context.TimeOfDay = timeOfDay;

    // --- 2 Město se rozsvítí ---------------------------------------------------------

    private static ShortSpec CityLightsUp() => new(2, "02-city-lights-up", "home", new[]
    {
        // Velkoměsto: vesnička měla na telefonu v noci jen pár oken a obraz byl tmavý.
        new ShortSegment(12, ShortScenes.Store(ShotSubject.GoldenHour, 20260816, minutes: 0, metropolis: true).Then(s => ShortScenes.DenseFocus(s)),
            ZoomFrom: 2.4f, ZoomTo: 3.2f, PanFrom: new Vector2(-3f, 2f), PanTo: new Vector2(1f, 0f), DayFrom: 0.72, DayTo: 0.93),
    });

    // --- 3 Jak velké to může být? ------------------------------------------------------

    private static ShortSpec HowBigCanItGet() => new(3, "03-how-big-can-it-get", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.NightScale, 20260816, minutes: 0, metropolis: true).Then(s => ShortScenes.DenseFocus(s)),
            ZoomFrom: 3.4f, ZoomTo: 0.3f, PanFrom: Vector2.Zero, PanTo: Vector2.Zero, ZoomSteps: 6),
    });

    // --- 4 Čtyři roční období ----------------------------------------------------------

    private static ShortSpec FourSeasons()
    {
        Func<Simulation, (int X, int Y)?> season(string id) => sim =>
        {
            CityFixture.TickUntilSeason(sim, id);
            CityFixture.TickUntilPostcardMoment(sim, sim.Content, from: 0.42, to: 0.56);
            return null;
        };

        return new(4, "04-four-seasons", "home", new[]
        {
            new ShortSegment(5.5, ShortScenes.Store(ShotSubject.City, 4711, minutes: 12).Then(stage =>
                {
                    season("spring")(stage.Simulation);
                    return stage;
                }), ZoomFrom: 3.3f, ZoomTo: 3.2f, PanFrom: new Vector2(-3f, 0f), PanTo: new Vector2(-1.5f, 0f)),
            new ShortSegment(5.5, ShortScenes.Continue(season("summer")), ZoomFrom: 3.2f, ZoomTo: 3.1f,
                PanFrom: new Vector2(-1.5f, 0f), PanTo: new Vector2(0f, 0f)),
            new ShortSegment(5.5, ShortScenes.Continue(season("autumn")), ZoomFrom: 3.1f, ZoomTo: 3.0f,
                PanFrom: new Vector2(0f, 0f), PanTo: new Vector2(1.5f, 0f)),
            new ShortSegment(6, ShortScenes.Continue(season("winter")), ZoomFrom: 3.0f, ZoomTo: 2.8f,
                PanFrom: new Vector2(1.5f, 0f), PanTo: new Vector2(3f, 0f)),
        }, Captions: new[]
        {
            new ShortCaption("Spring", 2.4, 4.6),
            new ShortCaption("Summer", 5.2, 9.5),
            new ShortCaption("Autumn", 10.1, 14.4),
            new ShortCaption("Winter", 15.0, 19.6),
        }, Crossfade: 0.6);
    }

    // --- 10 Guvernér staví za tebe ------------------------------------------------------

    private const int LotWidth = 12;
    private const int LotHeight = 10;

    private static ShortSpec GovernorBuilds() => new(10, "10-governor-builds", "home", new[]
    {
        new ShortSegment(20, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var lot = ShortScenes.FindFreeLot(stage.Simulation, LotWidth, LotHeight, stage.FocusX, stage.FocusY, minRadius: 10)
                    ?? (stage.FocusX + 20, stage.FocusY);
                return new ShortStage(stage.Simulation, lot.X + LotWidth / 2, lot.Y + LotHeight / 2);
            }), ZoomFrom: 3.0f, ZoomTo: 2.6f,
            Direct: PaintZoneThenWatch),
    });

    /// <summary>Kurzor přijede k rohu parcely, táhne zónu, pustí; guvernér ji zastaví.</summary>
    private static void PaintZoneThenWatch(ShortContext context)
    {
        int x0 = context.FocusX - LotWidth / 2;
        int y0 = context.FocusY - LotHeight / 2;
        var outside = new Vector2(x0 - 6f, y0 + LotHeight + 4f);
        var corner = new Vector2(x0 + 0.3f, y0 + 0.3f);
        var far = new Vector2(x0 + LotWidth - 0.3f, y0 + LotHeight - 0.3f);
        double t = context.Seconds;
        int residential = ZoneType(context, "residential");

        context.CursorVisible = t < 5.0;
        if (t < 1.2)
        {
            context.CursorTile = ShortContext.Glide(outside, corner, 0.1, 1.1, t);
        }
        else if (t < 3.0)
        {
            context.CursorDown = true;
            context.CursorTile = ShortContext.Glide(corner, far, 1.25, 2.9, t, arc: 0.03f);
            int w = Math.Max(1, (int)Math.Ceiling(context.CursorTile.X - x0));
            int h = Math.Max(1, (int)Math.Ceiling(context.CursorTile.Y - y0));
            context.ZonePreview = (residential, x0, y0, w, h);
        }
        else if (!context.State.ContainsKey("zoned"))
        {
            context.State["zoned"] = true;
            context.CursorDown = false;
            context.ZonePreview = null;
            context.Click();
            context.Simulation.AddZone(residential, x0, y0, LotWidth, LotHeight);
            context.Simulation.DebugBoostAutoBuild(25, 600);
            context.Simulation.DebugFillStorages();
        }
        else
        {
            context.CursorTile = ShortContext.Glide(far, far + new Vector2(5f, 4f), 3.3, 4.8, t);
        }

        // Po namalování se čas zrychlí — guvernér staví čtvrť před očima. Světlo
        // drží den: při zrychlení by se den a noc střídaly a obraz blikal.
        context.Speed = t < 3.0 ? 1 : Math.Min(22, 4 + (t - 3.0) * 8);
        Hold(context, 0.48);
    }

    private static int ZoneType(ShortContext context, string id)
    {
        int index = context.Content.ZoneTypes.IndexOf(id);
        return index < 0 ? 0 : index;
    }

    // --- 12 Uspokojivá stavba ----------------------------------------------------------

    private static ShortSpec SatisfyingBuild() => new(12, "12-satisfying-build", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var lot = ShortScenes.FindFreeLot(stage.Simulation, 10, 8, stage.FocusX, stage.FocusY, minRadius: 6)
                    ?? (stage.FocusX + 14, stage.FocusY);
                return new ShortStage(stage.Simulation, lot.X + 4, lot.Y + 3);
            }), ZoomFrom: 6.0f, ZoomTo: 5.4f, DriftPixels: 6f,
            Direct: PlaceHouseGrid),
    });

    /// <summary>
    /// Kurzor pokládá domy do husté mřížky 5×4; každý se postaví před očima
    /// (lešení → hotový dům) — stavba za plnou cenu, ať je vidět staveniště.
    /// </summary>
    private static void PlaceHouseGrid(ShortContext context)
    {
        var sim = context.Simulation;
        int house = context.Content.Buildings.IndexOf("house");
        int x0 = context.FocusX - 4;
        int y0 = context.FocusY - 3;
        const double first = 0.6;
        const double every = 0.42;
        double t = context.Seconds;
        int placed = context.State.TryGetValue("placed", out var p) ? (int)p : 0;
        var spots = new List<Vector2>();
        for (int row = 0; row < 4; row++)
        {
            for (int col = 0; col < 5; col++)
            {
                spots.Add(new Vector2(x0 + col * 2, y0 + row * 2));
            }
        }

        context.CursorVisible = t < first + every * spots.Count + 0.8;
        int target = (int)Math.Floor((t - first) / every);
        if (target >= 0 && target < spots.Count)
        {
            var from = target == 0 ? spots[0] + new Vector2(-4f, 3f) : spots[target - 1];
            double start = first + target * every;
            context.CursorTile = ShortContext.Glide(from + new Vector2(0.5f, 0.5f), spots[target] + new Vector2(0.5f, 0.5f), start, start + every * 0.6, t, arc: 0.05f);
            if (placed <= target && t >= start + every * 0.62)
            {
                context.Click();
                sim.DebugFillStorages();
                if (sim.TryPlaceBuilding(house, (int)spots[target].X, (int)spots[target].Y) != PlacementResult.Ok)
                {
                    sim.TryPlaceBuildingFree(house, (int)spots[target].X, (int)spots[target].Y);
                }

                context.State["placed"] = target + 1;
            }
        }
        else if (target >= spots.Count)
        {
            var last = spots[spots.Count - 1] + new Vector2(0.5f, 0.5f);
            double start = first + spots.Count * every;
            context.CursorTile = ShortContext.Glide(last, last + new Vector2(4f, 3f), start, start + 0.8, t);
        }

        // Stavba běží o něco rychleji než ve hře, ať lešení stihne zmizet.
        context.Speed = 8;
    }

    // --- 14 Zvířata --------------------------------------------------------------------

    private static ShortSpec Animals()
    {
        var tour = new (string[] Biomes, float Zoom)[]
        {
            (new[] { "forest" }, 6.4f),
            (new[] { "savanna" }, 6.0f),
            (new[] { "desert" }, 6.0f),
            (new[] { "jungle" }, 6.2f),
            (new[] { "taiga", "tundra" }, 6.0f),
            (new[] { "ice_shelf", "glacier", "pack_ice" }, 5.8f),
            (new[] { "swamp", "mangrove" }, 6.2f),
            (new[] { "ocean", "deep_ocean" }, 4.6f),
        };
        var segments = new List<ShortSegment>();
        for (int i = 0; i < tour.Length; i++)
        {
            var (biomes, zoom) = tour[i];
            var stage = i == 0
                ? ShortScenes.Store(ShotSubject.City, CitySeed).Then(s => AtBiome(s, biomes))
                : ShortScenes.Continue(sim =>
                {
                    var found = ShortScenes.FindBiome(sim, biomes, sim.CityCenterX, sim.CityCenterY);
                    return found;
                });
            segments.Add(new ShortSegment(2.8, stage, ZoomFrom: zoom, ZoomTo: zoom * 0.94f,
                PanFrom: new Vector2(-1.2f, 0.4f), PanTo: new Vector2(1.2f, -0.4f)));
        }

        return new(14, "14-animals", "home", segments, Crossfade: 0.35);
    }

    private static ShortStage AtBiome(ShortStage stage, string[] biomes)
    {
        var sim = stage.Simulation;
        var found = ShortScenes.FindBiome(sim, biomes, sim.CityCenterX, sim.CityCenterY) ?? (stage.FocusX, stage.FocusY);
        return new ShortStage(sim, found.X, found.Y);
    }

    // --- 22 Vzestup ---------------------------------------------------------------------

    private static ShortSpec Ascend() => new(22, "22-ascend", "home", new[]
    {
        new ShortSegment(5, ShortScenes.Store(ShotSubject.GoldenHour, CitySeed), ZoomFrom: 2.6f, ZoomTo: 2.2f),
        new ShortSegment(5.5, ShortScenes.Continue(), ZoomFrom: 2.2f, ZoomTo: 2.2f, Layout: ShortLayout.Card,
            Screen: "ascension", DriftPixels: 0f),
        new ShortSegment(11, ShortScenes.Fresh(seed: 31337, growthBoost: 40, ascensions: 6), ZoomFrom: 4.2f, ZoomTo: 1.8f,
            SpeedCurve: p => 8 * Math.Pow(40, p), Advance: ShortScenes.PlayOpening, Direct: FollowGrowth),
    });

    // --- 24 Hodina vs. deset hodin -------------------------------------------------------

    private static ShortSpec OneHourVsTenHours() => new(24, "24-1h-vs-10h", "home", new[]
    {
        new ShortSegment(7.5, ShortScenes.Store(ShotSubject.City, CitySeed, minutes: 4), ZoomFrom: 1.9f, ZoomTo: 1.7f),
        new ShortSegment(8, ShortScenes.Store(ShotSubject.Scale, 4242, minutes: 0, metropolis: true), ZoomFrom: 0.62f, ZoomTo: 0.5f),
    }, Captions: new[]
    {
        new ShortCaption("1 hour", 2.4, 7.2),
        new ShortCaption("10 hours", 7.4, 14.6),
    });

    // --- 30 Mráz -----------------------------------------------------------------------

    private static ShortSpec FrostPolarNight() => new(30, "30-frost-polar-night", "frost", new[]
    {
        // Simulace stojí: za jasné polární noci by se během záběru mohla rozjet vánice.
        // Polární poledne: slunce nevyjde, ale soumrak stačí, aby bylo město vidět (v noci byla tma).
        new ShortSegment(20, ShortScenes.Store(ShotSubject.WinterNight, 11, minutes: 75, world: "frost"),
            ZoomFrom: 3.6f, ZoomTo: 3.0f, PanFrom: new Vector2(-4f, 3f), PanTo: new Vector2(3f, -1f), Speed: 0,
            Direct: context => Hold(context, 0.5)),
    });

    // --- 32 Výheň -----------------------------------------------------------------------

    private static ShortSpec ForgeLava() => new(32, "32-forge-lava", "forge", new[]
    {
        // Semínko 57: láva teče 25 dlaždic z kopce a zastaví ji hráz před domky
        // (LavaAgainstAWall). Pozdní odpoledne: láva svítí a krajina je vidět.
        new ShortSegment(20, ShortScenes.Store(ShotSubject.GoldenHour, 57, minutes: 40, world: "forge").Then(LavaAgainstAWall),
            ZoomFrom: 3.0f, ZoomTo: 2.6f, Speed: 3, Direct: context =>
            {
                FollowLava(context);
                Hold(context, 0.68);
            }),
    });

    /// <summary>
    /// Začátek erupce: láva teprve vytéká z průduchu, ve videu steče po svahu
    /// k hradbě (fotka do obchodu čekala, až dráha poteče, a ve videu už stála).
    /// </summary>
    private static ShortStage EruptionStart(ShortStage stage)
    {
        var sim = stage.Simulation;

        ShortScenes.TickUntil(sim, () =>
        {
            var (_, front) = sim.ActiveLava;
            return front >= 0 && front <= 2;
        }, hours: 8);
        var (path, at) = sim.ActiveLava;
        if (at < 0 || path.Count == 0)
        {
            return stage;
        }

        // Ohnisko o kus po proudu: záběr ukáže průduch i místo, kam láva poteče.
        var head = path[Math.Min(path.Count - 1, 6)];
        return new ShortStage(sim, Core.World.TileKey.X(head), Core.World.TileKey.Y(head));
    }

    /// <summary>
    /// Láva proti hrázi: při varování před erupcí je dráha známá (předpověď
    /// jako u seismické stanice); kde se přiblíží k domům, postaví se napříč
    /// hráz (jako by ji postavil hráč) a záběr začne, když láva vytéká.
    ///
    /// <para>Proč takhle: guvernér staví hráze hned u průduchu a dlouhé toky
    /// vedou do prázdna, takže „láva teče daleko a zastaví ji zeď před domy"
    /// sám od sebe na žádném semínku nevznikne.</para>
    /// </summary>
    private static ShortStage LavaAgainstAWall(ShortStage stage)
    {
        var sim = stage.Simulation;
        ShortScenes.TickUntil(sim, () => sim.CurrentHazard is { Phase: HazardPhase.Warning, SecondsToStart: < 3 }, hours: 2);
        var path = new List<long>(sim.PredictedLavaPath);
        int wall = sim.Content.Buildings.IndexOf("lava_wall");
        if (path.Count < 12 || wall < 0)
        {
            return EruptionStart(stage);
        }

        // Hráz těsně před první budovou, přes kterou by láva tekla (bez budov
        // na dráze ve dvou třetinách toku); když je dlaždice zastavěná,
        // posune se proti proudu.
        int first = path.Count * 2 / 3 + 1;
        for (int i = 1; i < path.Count - 1; i++)
        {
            if (sim.TryGetBuildingAt(TileKey.X(path[i]), TileKey.Y(path[i]), out _))
            {
                first = i;
                break;
            }
        }

        for (int stop = Math.Min(first - 1, path.Count - 2); stop >= 5; stop--)
        {
            int cx = TileKey.X(path[stop]), cy = TileKey.Y(path[stop]);
            if (PlaceWall(sim, wall, cx, cy) != PlacementResult.Ok)
            {
                continue;
            }

            int dx = Math.Sign(TileKey.X(path[stop + 1]) - TileKey.X(path[stop - 1]));
            int dy = Math.Sign(TileKey.Y(path[stop + 1]) - TileKey.Y(path[stop - 1]));
            for (int j = -4; j <= 4; j++)
            {
                // Napříč tokem; u šikmého toku dvě řady, aby láva neproklouzla rohem.
                PlaceWall(sim, wall, cx - dy * j, cy + dx * j);
                if (dx != 0 && dy != 0)
                {
                    PlaceWall(sim, wall, cx - dy * j + dx, cy + dx * j);
                }
            }

            // Za hrází domky, které chrání (kde už stojí město, místo nenajdou).
            int hut = sim.Content.Buildings.IndexOf("basalt_hut");
            for (int k = stop + 2; hut >= 0 && k < Math.Min(stop + 6, path.Count); k++)
            {
                for (int j = -1; j <= 1; j++)
                {
                    sim.DebugPlaceBuilding(hut, TileKey.X(path[k]) - dy * j, TileKey.Y(path[k]) + dx * j);
                }
            }

            break;
        }

        sim.DebugCompleteConstruction();
        return EruptionStart(stage);
    }

    /// <summary>Hráz i přes silnici (láva ráda teče po cestách) — hráč by ji tam postavil taky.</summary>
    private static PlacementResult PlaceWall(Simulation sim, int wall, int x, int y)
    {
        if (sim.HasRoadAt(x, y) && !sim.TryGetBuildingAt(x, y, out _))
        {
            sim.TryRemoveRoad(x, y);
        }

        return sim.DebugPlaceBuilding(wall, x, y);
    }

    /// <summary>Kamera jede s čelem lávy (pomalu, ať obraz neskáče s každou dlaždicí).</summary>
    private static void FollowLava(ShortContext context)
    {
        var (path, front) = context.Simulation.ActiveLava;
        var focus = new Vector2(context.FocusX + 0.5f, context.FocusY + 0.5f);
        if (front >= 0 && front < path.Count)
        {
            var lava = new Vector2(Core.World.TileKey.X(path[front]) + 0.5f, Core.World.TileKey.Y(path[front]) + 0.5f);
            var previous = context.State.TryGetValue("lavaCam", out var stored) ? (Vector2)stored : focus;
            var next = Vector2.Lerp(previous, lava, 0.02f);
            context.State["lavaCam"] = next;
            context.CameraTile = next;
        }
    }

    // --- 33 Nebesa -----------------------------------------------------------------------

    private static ShortSpec HeavensCloudCity() => new(33, "33-heavens-cloud-city", "gas_giant", new[]
    {
        new ShortSegment(10, ShortScenes.Store(ShotSubject.GoldenHour, 11, minutes: 75, world: "gas_giant"),
            ZoomFrom: 3.8f, ZoomTo: 3.0f, PanFrom: new Vector2(-3f, 4f), PanTo: new Vector2(2f, 2f)),
        new ShortSegment(10.5, ShortScenes.Store(ShotSubject.Storm, 2024, minutes: 60, world: "gas_giant"),
            ZoomFrom: 2.6f, ZoomTo: 3.0f, PanFrom: new Vector2(2f, 0f), PanTo: new Vector2(-1f, 0f)),
    });

    // --- 35 Šest světů -----------------------------------------------------------------

    private static ShortSpec SixWorlds() => new(35, "35-six-worlds", "galaxy", new[]
    {
        new ShortSegment(5.2, ShortScenes.Store(ShotSubject.GoldenHour, 11, minutes: 75, world: "dune"),
            ZoomFrom: 4.0f, ZoomTo: 3.5f, PanFrom: new Vector2(-2f, 0f), PanTo: new Vector2(2f, 0f)),
        new ShortSegment(5.2, ShortScenes.Store(ShotSubject.WinterNight, 11, minutes: 75, world: "frost"),
            ZoomFrom: 3.3f, ZoomTo: 3.8f, PanFrom: new Vector2(0f, 2f), PanTo: new Vector2(0f, -1f), Speed: 0,
            Direct: context => Hold(context, 0.5)),
        new ShortSegment(5.2, ShortScenes.Store(ShotSubject.Coast, 11, minutes: 75, world: "archipelago"),
            ZoomFrom: 3.8f, ZoomTo: 3.3f, PanFrom: new Vector2(2f, 1f), PanTo: new Vector2(-2f, -1f)),
        // Stejná erupce jako v záběru 32 (láva teče k hrázi před domky).
        new ShortSegment(5.2, ShortScenes.Store(ShotSubject.GoldenHour, 57, minutes: 40, world: "forge").Then(LavaAgainstAWall),
            ZoomFrom: 3.0f, ZoomTo: 2.7f, Speed: 4, Direct: context =>
            {
                FollowLava(context);
                Hold(context, 0.68);
            }),
        new ShortSegment(5.2, ShortScenes.Store(ShotSubject.GoldenHour, 11, minutes: 75, world: "gas_giant"),
            ZoomFrom: 3.6f, ZoomTo: 3.0f, PanFrom: new Vector2(-3f, 4f), PanTo: new Vector2(2f, 2f)),
        new ShortSegment(5.8, ShortScenes.Store(ShotSubject.DeepNight, 11, minutes: 75, world: "xeno"),
            ZoomFrom: 3.5f, ZoomTo: 4.1f, PanFrom: new Vector2(2f, 2f), PanTo: Vector2.Zero),
    }, Crossfade: 0.4);

    // --- 5 První sníh -----------------------------------------------------------------

    /// <summary>
    /// Konec podzimu, pak zima: město před očima zasněží (plynulý přechod období).
    /// Délka podzimu se změří na kopii světa; záběr začne 6 % podzimu před zimou
    /// a pokryje celé zasněžení (čtvrtinu zimy) a chvíli po něm — rychlost se
    /// z toho dopočítá.
    /// </summary>
    private static ShortSpec FirstSnow()
    {
        const double seconds = 16;
        double speed = 60;
        Func<ShortWorlds, ShortStage> stage = ShortScenes.Store(ShotSubject.City, CitySeed).Then(s =>
        {
            var sim = s.Simulation;
            CityFixture.TickUntilSeason(sim, "autumn");
            var probe = ShortScenes.Copy(sim);
            long start = probe.TickCount;
            CityFixture.TickUntilSeason(probe, "winter");
            long autumn = probe.TickCount - start;

            // Sníh v obraze přibývá celou první čtvrtinu zimy (SeasonBlend);
            // video začne kousek před zimou a skončí chvíli po plném sněhu.
            long lead = autumn * 6 / 100;
            long snowfall = (long)(autumn * Scene.SeasonBlend.TransitionShare);
            for (long t = 0; t < autumn - lead; t++)
            {
                sim.Tick();
            }

            speed = (lead + snowfall + lead) / (double)Simulation.TicksPerSecond / seconds;
            return s;
        });

        return new(5, "05-first-snow", "home", new[]
        {
            new ShortSegment(seconds, stage, ZoomFrom: 3.4f, ZoomTo: 2.8f, PanFrom: new Vector2(-2f, 1f), PanTo: new Vector2(2f, -1f),
                Direct: context =>
                {
                    context.Speed = speed;
                    Hold(context, 0.47);
                }),
        });
    }

    // --- 6 Přístav ---------------------------------------------------------------------

    private static ShortSpec Harbour() => new(6, "06-harbour-asmr", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.Coast, 777001), ZoomFrom: 4.0f, ZoomTo: 3.5f,
            PanFrom: new Vector2(-2f, 1f), PanTo: new Vector2(2f, -1f), DriftPixels: 8f),
    });

    // --- 7 Noční město -----------------------------------------------------------------

    private static ShortSpec NightCityRelax() => new(7, "07-night-city-relax", "home", new[]
    {
        // Velkoměsto: ve vesničce svítilo v noci pár oken a obraz byl na telefonu tmavý.
        new ShortSegment(30, ShortScenes.Store(ShotSubject.NightScale, 20260816, minutes: 0, metropolis: true).Then(s => ShortScenes.DenseFocus(s)),
            ZoomFrom: 3.2f, ZoomTo: 2.4f,
            PanFrom: new Vector2(-6f, 4f), PanTo: new Vector2(5f, -3f), DriftPixels: 6f),
    }, Loop: true);

    // --- 8 Doprava v průběhu věků ---------------------------------------------------------

    private static ShortSpec TrafficThroughTheAges() => new(8, "08-traffic-through-the-ages", "home", new[]
    {
        new ShortSegment(6.5, ShortScenes.Store(ShotSubject.City, 4711, minutes: 5), ZoomFrom: 5.8f, ZoomTo: 5.4f,
            PanFrom: new Vector2(-2f, 0f), PanTo: new Vector2(2f, 0f)),
        new ShortSegment(6.5, ShortScenes.Store(ShotSubject.City, CitySeed, minutes: 16), ZoomFrom: 5.4f, ZoomTo: 5.0f,
            PanFrom: new Vector2(2f, -1f), PanTo: new Vector2(-2f, 1f)),
        new ShortSegment(8, ShortScenes.Store(ShotSubject.City, 4242, minutes: 0, metropolis: true), ZoomFrom: 4.8f, ZoomTo: 3.8f,
            PanFrom: new Vector2(-3f, 2f), PanTo: new Vector2(2f, -1f)),
    });

    // --- 9 Od chatrčí k mrakodrapům ---------------------------------------------------------

    private static ShortSpec HutsToSkyscrapers() => new(9, "09-huts-to-skyscrapers", "home", new[]
    {
        new ShortSegment(6.5, ShortScenes.Fresh(seed: 4711, growthBoost: 8).Then(stage =>
            {
                var player = new OpeningPlayer(stage.Simulation, stage.FocusX, stage.FocusY);
                player.Play((int)(6 * 60 * Simulation.TicksPerSecond));
                CityFixture.TickUntilPostcardMoment(stage.Simulation, stage.Simulation.Content, 0.42, 0.56);
                return stage;
            }), ZoomFrom: 4.4f, ZoomTo: 4.0f),
        new ShortSegment(6.5, ShortScenes.Store(ShotSubject.City, CitySeed, minutes: 16), ZoomFrom: 3.4f, ZoomTo: 3.0f),
        new ShortSegment(8, ShortScenes.Store(ShotSubject.City, 4242, minutes: 0, metropolis: true), ZoomFrom: 2.8f, ZoomTo: 2.2f),
    }, Captions: new[]
    {
        new ShortCaption("Village", 2.4, 6.2),
        new ShortCaption("Town", 6.6, 12.2),
        new ShortCaption("Metropolis", 12.6, 19.6),
    });

    // --- 11 Silnice -----------------------------------------------------------------------

    private const int RoadLength = 12;

    private static ShortSpec DrawARoad() => new(11, "11-draw-a-road", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.City, CitySeed).Then(RoadStart), ZoomFrom: 4.6f, ZoomTo: 4.2f,
            Direct: DrawRoadThenHouses),
    });

    /// <summary>Konec silnice na okraji města, odkud jde rovně ven přes volnou zem.</summary>
    private static ShortStage RoadStart(ShortStage stage)
    {
        var sim = stage.Simulation;
        int house = sim.Content.Buildings.IndexOf("house");
        for (int r = 4; r < 60; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = stage.FocusX + dx;
                    int y = stage.FocusY + dy;
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r || !sim.HasRoadAt(x, y))
                    {
                        continue;
                    }

                    if (FreeRun(sim, house, x, y))
                    {
                        // Ohnisko doprostřed budoucí silnice; začátek je v FocusX − RoadLength/2.
                        return new ShortStage(sim, x + RoadLength / 2, y);
                    }
                }
            }
        }

        return stage;
    }

    private static bool FreeRun(Simulation sim, int house, int x, int y)
    {
        for (int i = 1; i <= RoadLength; i++)
        {
            for (int side = -2; side <= 2; side++)
            {
                int tx = x + i;
                int ty = y + side;
                if (sim.IsOccupied(tx, ty) || sim.HasRoadAt(tx, ty) || sim.Content.Biomes[sim.BiomeAt(tx, ty)].IsWater)
                {
                    return false;
                }
            }

            if (sim.CanPlace(house, x + i, y - 1) != PlacementResult.Ok)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Kurzor táhne silnici z konce ulice ven, pak k ní položí domy.</summary>
    private static void DrawRoadThenHouses(ShortContext context)
    {
        var sim = context.Simulation;
        int startX = context.FocusX - RoadLength / 2;
        int y = context.FocusY;
        double t = context.Seconds;
        var begin = new Vector2(startX + 0.5f, y + 0.5f);
        var end = new Vector2(startX + RoadLength + 0.5f, y + 0.5f);
        context.CursorVisible = t < 10.5;
        int built = context.State.TryGetValue("road", out var b) ? (int)b : 0;
        if (t < 1.0)
        {
            context.CursorTile = ShortContext.Glide(begin + new Vector2(-3f, 4f), begin, 0.1, 0.95, t);
        }
        else if (t < 3.4)
        {
            context.CursorDown = true;
            context.CursorTile = ShortContext.Glide(begin, end, 1.0, 3.3, t, arc: 0f);
            int reach = (int)Math.Floor(context.CursorTile.X - startX);
            for (; built < Math.Min(RoadLength, reach); built++)
            {
                sim.TryBuildRoad(startX + built + 1, y);
            }

            context.State["road"] = built;
        }
        else
        {
            if (context.CursorDown)
            {
                context.CursorDown = false;
                context.Click();
                for (; built < RoadLength; built++)
                {
                    sim.TryBuildRoad(startX + built + 1, y);
                }

                context.State["road"] = built;
                sim.DebugFillStorages();
            }

            // Domy podél nové silnice, jeden za druhým.
            int house = context.Content.Buildings.IndexOf("house");
            int placed = context.State.TryGetValue("houses", out var h) ? (int)h : 0;
            double first = 4.0;
            double every = 0.9;
            int target = (int)Math.Floor((t - first) / every);
            var spot = new Vector2(startX + 2 + Math.Max(0, target) * 2 + 0.5f, y - 0.5f);
            var previous = target <= 0 ? end : new Vector2(startX + 2 + (target - 1) * 2 + 0.5f, y - 0.5f);
            if (target >= 0 && target < 6)
            {
                double start = first + target * every;
                context.CursorTile = ShortContext.Glide(previous, spot, start, start + every * 0.6, t, arc: 0.05f);
                if (placed <= target && t >= start + every * 0.62)
                {
                    context.Click();
                    sim.TryPlaceBuildingFree(house, startX + 2 + target * 2, y - 1);
                    context.State["houses"] = target + 1;
                }
            }
            else if (target >= 6)
            {
                context.CursorTile = ShortContext.Glide(previous, previous + new Vector2(3f, 3f), first + 6 * every, first + 6 * every + 0.8, t);
            }
        }

        context.Speed = t < 3.4 ? 1 : 5;
    }

    // --- 13 Terraformace ---------------------------------------------------------------

    private static ShortSpec Terraforming() => new(13, "13-terraforming", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                // Terraformace se odemyká výzkumem — bez něj štětec nic nedělal.
                GrantAllTech(stage.Simulation);
                var lot = ShortScenes.FindFreeLot(stage.Simulation, 10, 8, stage.FocusX, stage.FocusY, minRadius: 8)
                    ?? (stage.FocusX + 16, stage.FocusY);
                return new ShortStage(stage.Simulation, lot.X + 5, lot.Y + 4);
            }), ZoomFrom: 4.2f, ZoomTo: 3.8f, Direct: DigALake),
    });

    /// <summary>Kurzor „maluje" jezero po dlaždicích (zaplavení), pak kolem vysází les.</summary>
    private static void DigALake(ShortContext context)
    {
        var sim = context.Simulation;
        int flood = Terraform(sim, "flood");
        int afforest = Terraform(sim, "afforest");
        double t = context.Seconds;
        var center = new Vector2(context.FocusX + 0.5f, context.FocusY + 0.5f);
        sim.DebugFillStorages();
        context.CursorVisible = t < 12;
        context.CursorDown = t > 1.0 && t < 11.5;
        if (t < 1.0)
        {
            context.CursorTile = ShortContext.Glide(center + new Vector2(-6f, 5f), center + new Vector2(-3f, 0f), 0.1, 0.95, t);
            return;
        }

        // Spirála štětce: nejdřív voda uprostřed, pak les na okraji.
        double phase = (t - 1.0) / 10.5;
        float radius = phase < 0.6 ? (float)(3.2 * phase / 0.6) : 3.6f + (float)((phase - 0.6) / 0.4) * 1.6f;
        float angle = (float)(t * 4.2);
        context.CursorTile = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.8f) * Math.Max(0.6f, radius);
        int tx = (int)Math.Floor(context.CursorTile.X);
        int ty = (int)Math.Floor(context.CursorTile.Y);
        int action = phase < 0.6 ? flood : afforest;
        if (action >= 0 && context.Frame % 3 == 0)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    sim.TryTerraform(action, tx + dx, ty + dy);
                }
            }
        }

        context.Speed = 2;
    }

    private static int Terraform(Simulation sim, string id)
    {
        return sim.Content.Terraform.IndexOf(id);
    }

    // --- 15 Divy krajiny ----------------------------------------------------------------

    private static ShortSpec NaturalWonders()
    {
        string[] ids = { "stone_circle", "volcano", "waterfall", "geyser", "oasis", "ice_arch", "shipwreck", "ancient_ruins" };
        var segments = new List<ShortSegment>();
        for (int i = 0; i < ids.Length; i++)
        {
            string id = ids[i];
            Func<ShortWorlds, ShortStage> stage = i == 0
                ? ShortScenes.Store(ShotSubject.City, CitySeed).Then(s =>
                {
                    var found = ShortScenes.FindLandmark(s.Simulation, id, s.FocusX, s.FocusY) ?? (s.FocusX, s.FocusY);
                    return new ShortStage(s.Simulation, found.X, found.Y);
                })
                : ShortScenes.Continue(sim => ShortScenes.FindLandmark(sim, id, sim.CityCenterX, sim.CityCenterY));
            segments.Add(new ShortSegment(2.8, stage, ZoomFrom: 6.2f, ZoomTo: 5.8f,
                PanFrom: new Vector2(-0.8f, 0.3f), PanTo: new Vector2(0.8f, -0.3f)));
        }

        return new(15, "15-natural-wonders", "home", segments, Crossfade: 0.35);
    }

    // --- 16 Mlha a objevování ------------------------------------------------------------

    private static ShortSpec IntoTheFog() => new(16, "16-into-the-fog", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var sim = stage.Simulation;
                var cities = new List<NpcCity>();
                sim.CollectCitiesNear(sim.CityCenterX, sim.CityCenterY, 600, cities);
                var nearest = cities.Where(c => !sim.IsCityDiscovered(c))
                    .OrderBy(c => (c.X - sim.CityCenterX) * (c.X - sim.CityCenterX) + (c.Y - sim.CityCenterY) * (c.Y - sim.CityCenterY))
                    .Cast<NpcCity?>().FirstOrDefault();
                if (nearest is { } city)
                {
                    // Ohnisko mezi městem a cizím městem, kurzor jede tam.
                    sim.Fog.Reveal(sim.CityCenterX, sim.CityCenterY, 30);
                    return new ShortStage(sim, (sim.CityCenterX + city.X) / 2, (sim.CityCenterY + city.Y) / 2);
                }

                return stage;
            }), ZoomFrom: 1.6f, ZoomTo: 1.3f, Fog: true, TiltShift: false, Direct: RevealTowardsCity),
    });

    /// <summary>Kurzor klikne do mlhy, výprava odkrývá pás mlhy až k cizímu městu.</summary>
    private static void RevealTowardsCity(ShortContext context)
    {
        var sim = context.Simulation;
        var home = new Vector2(sim.CityCenterX, sim.CityCenterY);
        var focus = new Vector2(context.FocusX, context.FocusY);
        var far = focus + (focus - home);
        double t = context.Seconds;

        // Renderer před záběrem odkryje okolí kamery; mlha se vrátí a zůstane
        // odkryté jen město, ať je kam objevovat.
        if (context.Frame == 0)
        {
            sim.Fog.Clear();
            sim.Fog.Reveal(sim.CityCenterX, sim.CityCenterY, 26);
        }

        context.CursorVisible = t < 3.2;
        if (t < 1.6)
        {
            context.CursorTile = ShortContext.Glide(home, far, 0.1, 1.5, t);
            return;
        }

        if (!context.State.ContainsKey("sent"))
        {
            context.State["sent"] = true;
            context.Click();
        }

        // Odkrývání jede z města k cílovému městu (pás šířky ~14 dlaždic).
        double reveal = Math.Clamp((t - 1.8) / 9.0, 0, 1);
        var point = Vector2.Lerp(home, far, (float)reveal);
        sim.Fog.Reveal((int)point.X, (int)point.Y, 14);
        context.CursorTile = ShortContext.Glide(far, far + new Vector2(5f, 6f), 1.8, 3.0, t);
    }

    // --- 17 UFO --------------------------------------------------------------------------

    private static ShortSpec Ufo() => new(17, "17-ufo", "home", new[]
    {
        new ShortSegment(12, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var sim = stage.Simulation;
                if (ShortScenes.TickUntil(sim, () => sim.IsUfoVisible, hours: 72))
                {
                    var (x, y) = sim.UfoTarget;
                    return new ShortStage(sim, x, y);
                }

                return stage;
            }), ZoomFrom: 3.0f, ZoomTo: 3.6f),
    });

    // --- 18 Modlitba: meteorit -----------------------------------------------------------

    private static ShortSpec MeteorPrayer() => new(18, "18-meteor-prayer", "home", new[]
    {
        new ShortSegment(12, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var sim = stage.Simulation;
                GrantAllTech(sim);
                var lot = ShortScenes.FindFreeLot(sim, 6, 6, stage.FocusX, stage.FocusY, minRadius: 6) ?? (stage.FocusX + 12, stage.FocusY);
                return new ShortStage(sim, lot.X + 3, lot.Y + 3);
            }), ZoomFrom: 4.4f, ZoomTo: 4.0f, Direct: CallMeteor),
    });

    private static void CallMeteor(ShortContext context)
    {
        var sim = context.Simulation;
        double t = context.Seconds;
        var target = new Vector2(context.FocusX + 0.5f, context.FocusY + 0.5f);
        context.CursorVisible = t < 3.2;
        context.CursorTile = ShortContext.Glide(target + new Vector2(-5f, 6f), target, 0.2, 1.6, t);
        if (t >= 1.8 && !context.State.ContainsKey("prayed"))
        {
            context.State["prayed"] = true;
            context.Click();
            int faith = sim.Content.Faith.FaithResourceIndex;
            int meteor = -1;
            for (int i = 0; i < sim.Content.Faith.Prayers.Count; i++)
            {
                if (sim.Content.Faith.Prayers[i].Id == "meteor")
                {
                    meteor = i;
                }
            }

            // Modlitba může nevyjít; ve videu má vyjít napoprvé.
            for (int attempt = 0; attempt < 30 && meteor >= 0; attempt++)
            {
                sim.DebugSetResource(faith, 100000);
                if (sim.TryPray(meteor, 1, context.FocusX, context.FocusY) == PrayerOutcome.Answered)
                {
                    context.Prayer = (sim.Content.Faith.Prayers[meteor].Effect, PrayerOutcome.Answered, target);
                    break;
                }
            }
        }
    }

    private static void GrantAllTech(Simulation sim)
    {
        for (int i = 0; i < sim.Content.Techs.Count; i++)
        {
            sim.DebugGrantTech(i);
        }
    }

    // --- 19 Obrana ----------------------------------------------------------------------

    private static ShortSpec DefenceWave() => new(19, "19-defence-wave", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Challenge("on_the_walls", 25), ZoomFrom: 3.4f, ZoomTo: 3.0f, Speed: 2,
            Direct: FollowTheRaid),
    });

    /// <summary>Vlna útočníků za dne; kamera jede za jejich těžištěm (pomalu, bez cukání).</summary>
    private static void FollowTheRaid(ShortContext context)
    {
        var sim = context.Simulation;
        Hold(context, 0.45);
        if (context.Frame == 0 && sim.Frontier.Count == 0)
        {
            sim.Frontier.DebugForceWave(sim);
        }

        var attackers = sim.Frontier.Attackers;
        if (attackers.Length == 0)
        {
            return;
        }

        float x = 0f, y = 0f;
        for (int i = 0; i < attackers.Length; i++)
        {
            x += attackers[i].X;
            y += attackers[i].Y;
        }

        var raid = new Vector2(x / attackers.Length, y / attackers.Length);
        var city = new Vector2(sim.CityCenterX + 0.5f, sim.CityCenterY + 0.5f);

        // Mezi útočníky a městem, blíž útočníkům: je vidět, kam míří.
        var target = Vector2.Lerp(city, raid, 0.65f);
        var previous = context.State.TryGetValue("raidCam", out var stored) ? (Vector2)stored : target;
        var next = Vector2.Lerp(previous, target, 0.04f);
        context.State["raidCam"] = next;
        context.CameraTile = next;
    }

    // --- 20 Velké dílo ------------------------------------------------------------------

    private static ShortSpec GrandWork() => new(20, "20-grand-work", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var sim = stage.Simulation;
                GrantAllTech(sim);
                int pit = sim.Content.Buildings.IndexOf("great_pit");
                var lot = ShortScenes.FindFreeLot(sim, 6, 6, stage.FocusX, stage.FocusY, minRadius: 6) ?? (stage.FocusX + 12, stage.FocusY);
                if (pit >= 0 && sim.DebugPlaceBuilding(pit, lot.X, lot.Y) == PlacementResult.Ok)
                {
                    sim.DebugCompleteConstruction();
                }

                return new ShortStage(sim, lot.X + 2, lot.Y + 2);
            }), ZoomFrom: 4.0f, ZoomTo: 3.2f, Direct: DeepenTheGrandWork),
    });

    /// <summary>Každé ~1,1 s další stupeň díla (vklad všeho, co chce) — terasy, lešení, jeřáb.</summary>
    private static void DeepenTheGrandWork(ShortContext context)
    {
        var sim = context.Simulation;
        int wanted = 1 + (int)(context.Seconds / 1.1);
        for (int guard = 0; guard < 6 && sim.GrandWorkStage < Math.Min(wanted, 26); guard++)
        {
            sim.DebugGrantEveryResource(1e9);
            foreach (var need in sim.GrandWorkCost())
            {
                sim.InvestInGrandWork(need.ResourceIndex);
            }
        }

        // Poslední tři sekundy noc: od desátého stupně svítí.
        if (context.Seconds > 11.5)
        {
            Hold(context, 0.92);
        }
    }

    // --- 21 Vysušení jezera ---------------------------------------------------------------

    private static ShortSpec LakeDrain() => new(21, "21-lake-drain", "home", new[]
    {
        new ShortSegment(15, ShortScenes.Store(ShotSubject.City, CitySeed).Then(stage =>
            {
                var sim = stage.Simulation;
                int drain = sim.Content.Buildings.IndexOf("lake_drain");
                var shore = CityFixture.TryFindShore(sim, out int sx, out int sy) ? (sx, sy) : (stage.FocusX, stage.FocusY);
                var lot = ShortScenes.FindFreeLot(sim, 3, 3, shore.Item1, shore.Item2, minRadius: 1, maxRadius: 30) ?? shore;
                if (drain >= 0)
                {
                    sim.DebugPlaceBuilding(drain, lot.Item1, lot.Item2);
                }

                return new ShortStage(sim, shore.Item1, shore.Item2);
            }), ZoomFrom: 1.8f, ZoomTo: 1.5f, Direct: DrainStageByStage),
    });

    private static void DrainStageByStage(ShortContext context)
    {
        var sim = context.Simulation;
        int drain = sim.Content.Buildings.IndexOf("lake_drain");
        if (context.Frame % 50 != 0 || drain < 0)
        {
            return;
        }

        sim.DebugGrantEveryResource(1e9);
        var buildings = sim.Buildings;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].DefIndex == drain && sim.IsProjectSite(i))
            {
                sim.TryInvestInProject(i);
            }
        }
    }

    // --- 23 Po osmi hodinách ---------------------------------------------------------------

    private static ShortSpec BackAfterEightHours() => new(23, "23-back-after-8-hours", "home", new[]
    {
        new ShortSegment(6, ShortScenes.Store(ShotSubject.Night, CitySeed, minutes: 8), ZoomFrom: 2.0f, ZoomTo: 1.9f),
        new ShortSegment(7, ShortScenes.Continue(sim =>
            {
                sim.DebugBoostAutoBuild(3, 8 * 3600);
                ShortScenes.Skip(sim, 8 * 3600);
                CityFixture.TickUntilPostcardMoment(sim, sim.Content, 0.30, 0.40);
                sim.DebugCompleteConstruction();
                return (sim.CityCenterX, sim.CityCenterY);
            }), ZoomFrom: 1.9f, ZoomTo: 1.6f),
    }, Captions: new[]
    {
        new ShortCaption("Good night", 2.4, 5.4),
        new ShortCaption("8 hours later", 5.8, 12.2),
    });

    // --- 25 Od ulice až na planetu -----------------------------------------------------------

    private static ShortSpec StreetToPlanet() => new(25, "25-street-to-planet", "galaxy", new[]
    {
        new ShortSegment(10, ShortScenes.Store(ShotSubject.Scale, 4242, minutes: 0, metropolis: true),
            ZoomFrom: 4.2f, ZoomTo: 0.14f, PanFrom: new Vector2(5f, 3f), PanTo: Vector2.Zero, ZoomSteps: 6),
        new ShortSegment(5.5, ShortScenes.Continue(), ZoomFrom: 1f, ZoomTo: 1f, Layout: ShortLayout.Card,
            Screen: "galaxy", DriftPixels: 0f),
    });

    // --- 26 Hvězdná brána -------------------------------------------------------------------

    private static ShortSpec StarGate() => new(26, "26-star-gate", "galaxy", new[]
    {
        new ShortSegment(9, ShortScenes.Store(ShotSubject.City, 4242, minutes: 0, metropolis: true).Then(stage =>
            {
                var sim = stage.Simulation;
                int gate = sim.Content.Buildings.IndexOf("star_gate");
                var lot = ShortScenes.FindFreeLot(sim, 9, 9, stage.FocusX, stage.FocusY, minRadius: 10, maxRadius: 120)
                    ?? (stage.FocusX + 40, stage.FocusY);
                if (gate >= 0)
                {
                    sim.DebugPlaceBuilding(gate, lot.X + 1, lot.Y + 1);
                }

                return new ShortStage(sim, lot.X + 4, lot.Y + 4);
            }), ZoomFrom: 3.4f, ZoomTo: 2.8f, Direct: BuildTheGate),
        new ShortSegment(10, ShortScenes.Continue(sim =>
            {
                CityFixture.TickUntilPostcardMoment(sim, sim.Content, 0.90, 0.98);
                return null;
            }), ZoomFrom: 2.6f, ZoomTo: 0.5f, ZoomSteps: 3),
    });

    /// <summary>Vklady do brány stupeň po stupni (asi co dvě sekundy), čtvrtý ji otevře.</summary>
    private static void BuildTheGate(ShortContext context)
    {
        var sim = context.Simulation;
        int gate = sim.Content.Buildings.IndexOf("star_gate");
        if (gate < 0 || context.Frame % 120 != 60)
        {
            return;
        }

        sim.DebugGrantEveryResource(1e9);
        var buildings = sim.Buildings;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (buildings[i].DefIndex == gate && sim.IsProjectSite(i))
            {
                sim.TryInvestInProject(i);
            }
        }
    }

    // --- 27 Planeta = tvoje mapa -------------------------------------------------------------

    private static ShortSpec PlanetIsYourMap() => new(27, "27-planet-is-your-map", "galaxy", new[]
    {
        new ShortSegment(5, ShortScenes.Store(ShotSubject.NightScale, 20260816, minutes: 0, metropolis: true),
            ZoomFrom: 0.8f, ZoomTo: 0.3f),
        new ShortSegment(8, ShortScenes.Continue(), ZoomFrom: 1f, ZoomTo: 1f, Layout: ShortLayout.Card,
            Screen: "galaxy", DriftPixels: 0f),
    });

    // --- 28 Přistání kolonie ----------------------------------------------------------------

    private static ShortSpec ColonyLanding() => new(28, "28-colony-landing", "galaxy", new[]
    {
        new ShortSegment(5, ShortScenes.Store(ShotSubject.City, CitySeed), ZoomFrom: 1f, ZoomTo: 1f, Layout: ShortLayout.Card,
            Screen: "galaxy", DriftPixels: 0f),
        new ShortSegment(15, ShortScenes.Store(ShotSubject.GoldenHour, 2024, minutes: 1, world: "dune"),
            ZoomFrom: 4.4f, ZoomTo: 2.2f, SpeedCurve: p => 6 * Math.Pow(40, p),
            Direct: context => Hold(context, 0.74)),
    });

    // --- 29 Duna --------------------------------------------------------------------------

    private static ShortSpec Dune() => new(29, "29-dune", "dune", new[]
    {
        new ShortSegment(9, ShortScenes.Store(ShotSubject.GoldenHour, 11, minutes: 75, world: "dune"),
            ZoomFrom: 4.0f, ZoomTo: 3.4f, PanFrom: new Vector2(-3f, 0f), PanTo: new Vector2(3f, 0f)),
        new ShortSegment(11.5, ShortScenes.Store(ShotSubject.Storm, 11, minutes: 75, world: "dune"),
            ZoomFrom: 2.6f, ZoomTo: 3.0f, Speed: 1.5),
    });

    // --- 31 Souostroví -------------------------------------------------------------------

    private static ShortSpec ArchipelagoTides() => new(31, "31-archipelago-tides", "archipelago", new[]
    {
        // Celý cyklus přílivu (10 herních minut) za 20 s; světlo drží podvečer.
        new ShortSegment(20, ShortScenes.Store(ShotSubject.Coast, 11, minutes: 75, world: "archipelago"),
            ZoomFrom: 3.0f, ZoomTo: 2.6f, Speed: 30, Direct: context => Hold(context, 0.70)),
    });

    // --- 34 Xeno ----------------------------------------------------------------------------

    private static ShortSpec XenoLivingForest() => new(34, "34-xeno-living-forest", "xeno", new[]
    {
        new ShortSegment(8, ShortScenes.Store(ShotSubject.DeepNight, 11, minutes: 75, world: "xeno"),
            ZoomFrom: 3.6f, ZoomTo: 3.2f, PanFrom: new Vector2(2f, 2f), PanTo: Vector2.Zero),
        new ShortSegment(12.5, ShortScenes.Store(ShotSubject.City, 2024, minutes: 40, world: "xeno"),
            ZoomFrom: 2.0f, ZoomTo: 1.7f, Speed: 50, Direct: context => Hold(context, 0.55)),
    });

    // --- 36–38 Výzvy ------------------------------------------------------------------------

    private static ShortSpec Challenge(int number, string name, string scenario, string music, bool night = false, float zoomFrom = 2.6f, float zoomTo = 1.8f) =>
        new(number, name, music, new[]
        {
            new ShortSegment(15, ShortScenes.Challenge(scenario, 40), ZoomFrom: zoomFrom, ZoomTo: zoomTo,
                PanFrom: new Vector2(-4f, 3f), PanTo: new Vector2(2f, -1f),
                Direct: night ? null : context => Hold(context, 0.5)),
        });
}
