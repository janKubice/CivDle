using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Capture;

/// <summary>
/// Sady snímků do obchodu a příprava jejich světa (převod seznamů a přípravy
/// z MonoGame <c>CaptureDirector</c>). Engine už jen postaví scénu, položí
/// kameru a vyfotí; co se má nasimulovat a kam se dívat, je tady — bez
/// enginu a testovatelné.
/// </summary>
public static class StoreShots
{
    /// <summary>
    /// Základní sada: jak hra <em>vypadá</em>. Každý záběr ukazuje něco jiného —
    /// deset variant téhož města je horší než pět s jinou mechanikou.
    /// </summary>
    public static IReadOnlyList<StoreShot> Default { get; } = new[]
    {
        new StoreShot("01-city", ShotSubject.City, Minutes: 14, Zoom: 3.6f, Seed: 20260728),
        new StoreShot("02-night", ShotSubject.Night, Minutes: 14, Zoom: 3.6f, Seed: 20260728),
        new StoreShot("03-coast", ShotSubject.Coast, Minutes: 14, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("04-golden-hour", ShotSubject.GoldenHour, Minutes: 14, Zoom: 3.8f, Seed: 20260728),
        new StoreShot("05-winter", ShotSubject.Winter, Minutes: 12, Zoom: 3.4f, Seed: 4711),
        new StoreShot("06-scale", ShotSubject.Scale, Minutes: 16, Zoom: 0.6f, Seed: 20260728),
        new StoreShot("07-night-scale", ShotSubject.NightScale, Minutes: 16, Zoom: 0.35f, Seed: 20260728),
        new StoreShot("08-tech-tree", ShotSubject.Tech, Minutes: 10, Zoom: 3.0f, Seed: 991),
        new StoreShot("09-achievements", ShotSubject.Achievements, Minutes: 12, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("10-orbit", ShotSubject.Orbit, Minutes: 12, Zoom: 3.2f, Seed: 20260728),
    };

    /// <summary>
    /// Druhá sada (<c>--druha</c>): co se dá <em>dělat</em> — půlka z obrazovek
    /// (řetězce, Vzestup, obrana, kronika, statistiky), půlka ze světa s jinými
    /// semínky a v jiné denní době. Semínka jsou prověřená (týž seznam jako
    /// trailer): náhodné semínko postaví město s dírami v ulicích.
    /// </summary>
    public static IReadOnlyList<StoreShot> Second { get; } = new[]
    {
        new StoreShot("01-dawn", ShotSubject.Dawn, Minutes: 15, Zoom: 3.8f, Seed: 30313),
        new StoreShot("02-wonder", ShotSubject.Wonder, Minutes: 16, Zoom: 4.2f, Seed: 20260728),
        new StoreShot("03-chains", ShotSubject.Chains, Minutes: 14, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("04-harbour", ShotSubject.Coast, Minutes: 16, Zoom: 3.4f, Seed: 777001),
        new StoreShot("05-ascension", ShotSubject.Ascension, Minutes: 18, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("06-frontier", ShotSubject.Frontier, Minutes: 16, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("07-metropolis", ShotSubject.Scale, Minutes: 18, Zoom: 0.5f, Seed: 4242),
        new StoreShot("08-chronicle", ShotSubject.Chronicle, Minutes: 16, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("09-winter-dusk", ShotSubject.Winter, Minutes: 14, Zoom: 3.9f, Seed: 4711),
        new StoreShot("10-stats", ShotSubject.Stats, Minutes: 18, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("11-night-lights", ShotSubject.NightScale, Minutes: 18, Zoom: 0.4f, Seed: 20260816),
        new StoreShot("12-tech", ShotSubject.Tech, Minutes: 14, Zoom: 3.0f, Seed: 4242),
    };

    /// <summary>
    /// Propagační sada (<c>--promo</c>): jak hra vypadá <em>celá</em> — Domovina
    /// ve světle, které ji prodá, a šest světů galaxie, každý ve chvíli, kdy je
    /// vidět jeho pravidlo (voda Duny, polární záře Mrazu, láva Výhně, oblaka
    /// Nebes, světélkující flóra Xena). Většina bez HUD (fotorežim) — svět je
    /// tady hlavní; dva záběry s HUD ukážou, jak se hraje.
    ///
    /// <para>Kolonie roste s guvernérem hodinu až hodinu a čtvrt herního času;
    /// semínka jsou ta z hands-off testů světů (vždycky dojdou k městu).</para>
    /// </summary>
    public static IReadOnlyList<StoreShot> Promo { get; } = new[]
    {
        new StoreShot("01-city-golden-hour", ShotSubject.GoldenHour, Minutes: 16, Zoom: 3.8f, Seed: 20260728, Hud: false),
        new StoreShot("02-city-night", ShotSubject.DeepNight, Minutes: 16, Zoom: 3.6f, Seed: 20260728, Hud: false),
        new StoreShot("03-coast", ShotSubject.Coast, Minutes: 16, Zoom: 3.2f, Seed: 777001, Hud: false),
        new StoreShot("04-winter", ShotSubject.Winter, Minutes: 12, Zoom: 3.6f, Seed: 4711, Hud: false),
        new StoreShot("05-dune", ShotSubject.GoldenHour, Minutes: 75, Zoom: 4.0f, Seed: 11, World: "dune", Hud: false),
        new StoreShot("06-frost-polar-night", ShotSubject.WinterNight, Minutes: 75, Zoom: 3.8f, Seed: 11, World: "frost", Hud: false),
        new StoreShot("07-archipelago", ShotSubject.Coast, Minutes: 75, Zoom: 3.8f, Seed: 11, World: "archipelago", Hud: false),
        new StoreShot("08-forge-eruption", ShotSubject.Eruption, Minutes: 60, Zoom: 3.6f, Seed: 11, World: "forge", Hud: false),
        new StoreShot("09-gas-giant", ShotSubject.GoldenHour, Minutes: 75, Zoom: 4.0f, Seed: 11, World: "gas_giant", Hud: false),
        new StoreShot("10-xeno-night", ShotSubject.DeepNight, Minutes: 75, Zoom: 4.0f, Seed: 11, World: "xeno", Hud: false),
        new StoreShot("11-gas-giant-storm", ShotSubject.Storm, Minutes: 60, Zoom: 2.8f, Seed: 2024, World: "gas_giant", Hud: false),
        new StoreShot("12-city-hud", ShotSubject.City, Minutes: 16, Zoom: 3.4f, Seed: 20260728),
        new StoreShot("13-colony-hud", ShotSubject.City, Minutes: 75, Zoom: 3.2f, Seed: 2024, World: "xeno"),
        new StoreShot("14-achievements", ShotSubject.Achievements, Minutes: 12, Zoom: 3.2f, Seed: 20260728),
        new StoreShot("15-metropolis", ShotSubject.Scale, Minutes: 0, Zoom: 0.7f, Seed: 4242, Hud: false, Metropolis: true),
        new StoreShot("16-metropolis-night", ShotSubject.NightScale, Minutes: 0, Zoom: 0.55f, Seed: 4242, Hud: false, Metropolis: true),
    };

    /// <summary>
    /// Kontrolní sada vzhledu (<c>--look</c>): šest záběrů z <see cref="Promo"/>,
    /// na kterých je poznat každá změna vizuálu — den, noc, voda, poušť, láva
    /// a světélkující Xeno. Stejné scény jako propagační sada, takže snímky
    /// před a po změně jdou dát vedle sebe.
    /// </summary>
    public static IReadOnlyList<StoreShot> Look { get; } = Promo
        .Where(shot => shot.FileName is "01-city-golden-hour" or "02-city-night" or "03-coast"
            or "05-dune" or "08-forge-eruption" or "10-xeno-night")
        .ToArray();

    /// <summary>Rozměr snímku do obchodu (Steam chce aspoň 1920×1080, 16:9).</summary>
    public const int Width = 1920;

    /// <summary>Výška snímku do obchodu.</summary>
    public const int Height = 1080;

    /// <summary>
    /// Město pro kapsle (<c>--capsules</c>): prověřené semínko husté zástavby
    /// (vlastní semínko vyrostlo řídce a z kapsle byla z půlky prázdná mřížka
    /// silnic). Základní verze v poledne; druhá v pozdním odpoledni — dlouhé
    /// stíny a odlesk vody, ale slunce ještě nad obzorem (při 0,78 zbyla
    /// z města tmavá kaše).
    /// </summary>
    public static Simulation PrepareCapsuleCity(GameContent content, bool second)
    {
        var sim = CityFixture.Grow(content, seed: 20260728, minutes: 14);
        if (second)
        {
            CityFixture.TickUntilTimeOfDay(sim, from: 0.66, to: 0.70);
        }
        else
        {
            CityFixture.TickUntilPostcardMoment(sim, content, from: 0.40, to: 0.58);
        }

        return sim;
    }

    /// <summary>
    /// Vypěstuje svět záběru a dotiká ho do správné chvíle (poledne, noc,
    /// zima, podvečer…). Vrací dlaždici, na kterou se má kamera dívat —
    /// střed města, pobřeží nebo staveniště divu.
    /// </summary>
    public static (Simulation Simulation, int FocusX, int FocusY) Prepare(GameContent content, StoreShot shot) =>
        Settle(shot.Metropolis ? MetropolisFixture.Build(content, shot.Seed).Simulation : CityFixture.Grow(content, shot.Seed, shot.Minutes),
            content, shot);

    /// <summary>
    /// Totéž pro záběr libovolného světa galaxie: Domovina se vypěstuje jako
    /// dřív, kolonie přistane a vystaví ji guvernér (<see cref="ColonyFixture"/>).
    /// </summary>
    public static (Simulation Simulation, int FocusX, int FocusY) Prepare(GalaxyContent galaxy, StoreShot shot)
    {
        if (shot.World is null || shot.World == WorldScope.HomeId)
        {
            return Prepare(galaxy.Home, shot);
        }

        var content = galaxy.For(shot.World);
        var settled = Settle(ColonyFixture.Grow(content, shot.Seed, shot.Minutes), content, shot);

        // Guvernér staví pořád — bez dostavby by uprostřed každé kolonie
        // visely bílé rámy stavenišť a snímek by vypadal jako rozdělaný.
        settled.Simulation.DebugCompleteConstruction();
        return settled;
    }

    /// <summary>Herní hodiny, za které se čeká na erupci nebo bouři, než se záběr vzdá.</summary>
    private const double HazardWaitHours = 6;

    /// <summary>Plný den — žádná noc ani soumrak (záběry, které chtějí vidět město).</summary>
    private static bool IsBroadDaylight(double timeOfDay01) =>
        DayNightCycle.NightFactor(timeOfDay01) <= 0.01f && DayNightCycle.DuskFactor(timeOfDay01) <= 0.25f;

    /// <summary>Dotiká vypěstovaný svět do chvíle záběru a vrátí, kam se dívat.</summary>
    private static (Simulation Simulation, int FocusX, int FocusY) Settle(Simulation sim, GameContent content, StoreShot shot)
    {
        // Střed města se čte až po dotikání: kolonie roste i během čekání na
        // noc nebo erupci a střed se přepočítává (na nízké frekvenci).
        (int X, int Y)? focus = null;

        // Denní záběry chtějí polední světlo — ve hře se stmívá a noční vrstva
        // by město ztmavila tak, že z něj není nic vidět.
        if (shot.Subject is ShotSubject.City or ShotSubject.Scale or ShotSubject.Wonder)
        {
            CityFixture.TickUntilPostcardMoment(sim, content, from: 0.40, to: 0.58);
        }

        switch (shot.Subject)
        {
            // Noc za jasna: déšť přes rozsvícené město je na fotce jen šum.
            case ShotSubject.Night:
            case ShotSubject.NightScale:
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.90, to: 0.98);
                break;

            case ShotSubject.DeepNight:
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.97, to: 0.05);
                break;

            case ShotSubject.WinterNight:
                // Za jasna: ve vánici by z polární noci zbyl modrý opar.
                CityFixture.TickUntilSeason(sim, "winter");
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.97, to: 0.05);
                break;

            case ShotSubject.Eruption:
                if (TickUntilEruption(sim, out int lavaX, out int lavaY))
                {
                    // Na čelo lávy: střed mezi lávou a městem nechal lávu v rohu
                    // snímku a z erupce zbyl oranžový flíček.
                    focus = (lavaX, lavaY);
                }

                break;

            case ShotSubject.Storm:
                // Bouře ve dne a pás nad městem: v noci z ní zbyl tmavý šedý
                // opar, a když pás zrovna míjel okraj, na snímku nebyl.
                Func<bool> overCity = () => sim.StormActive && sim.CurrentHazard.Progress is >= 0.4 and <= 0.6;
                if (!TickUntil(sim, () => overCity() && IsBroadDaylight(sim.TimeOfDay01), HazardWaitHours))
                {
                    TickUntil(sim, overCity, HazardWaitHours);
                }

                if (sim.StormActive)
                {
                    // Kamera na čelo pásu: polovina záběru v bouři, polovina
                    // ještě za jasna — uprostřed pásu byla jen šedá plocha.
                    var band = sim.CurrentHazard;
                    var (moveX, moveY) = band.Movement;
                    double ahead = band.BandOffset + band.BandTiles * 0.6;
                    focus = ((int)Math.Round(band.CenterX + moveX * ahead), (int)Math.Round(band.CenterY + moveY * ahead));
                }

                break;

            case ShotSubject.Winter:
                CityFixture.TickUntilSeason(sim, "winter");
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.40, to: 0.58);
                break;

            case ShotSubject.Coast:
                // Podvečer: nízké světlo dá vodě odlesk a budovám dlouhé stíny.
                // Za jasna — v mlze z odlesků nic nezbude.
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.72, to: 0.78);
                if (CityFixture.TryFindShore(sim, out int shoreX, out int shoreY))
                {
                    focus = (shoreX, shoreY);
                }

                break;

            case ShotSubject.GoldenHour:
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.76, to: 0.82);
                break;

            case ShotSubject.Orbit:
                // Prázdná dráha není záběr — družice se opravdu vypustí.
                CityFixture.FillTheOrbit(sim, content);
                break;

            case ShotSubject.Dawn:
                // Rozbřesk, kdy světlo teprve přichází (0,20 byla ještě noc).
                CityFixture.TickUntilTimeOfDay(sim, from: 0.28, to: 0.33);
                break;

            case ShotSubject.Wonder:
                // Kamera na staveniště, ne na střed města — div by se ztratil mezi domky.
                if (CityFixture.PlaceWonder(sim, content, out int wonderX, out int wonderY))
                {
                    focus = (wonderX, wonderY);
                }

                break;
        }

        // Svět bez země (Nebesa): kamera na okraj paluby, ať je pod městem
        // vidět oblačné moře — uprostřed paluby by byla jen šedá mřížka.
        if (focus is null && content.World.Platform is { } platform)
        {
            if (CityFixture.TryFindEdge(sim, (x, y) => sim.BiomeAt(x, y) != platform.BiomeIndex && !sim.IsOccupied(x, y), out int edgeX, out int edgeY))
            {
                focus = (edgeX, edgeY);
            }
        }

        var (focusX, focusY) = focus ?? (sim.CityCenterX, sim.CityCenterY);
        return (sim, focusX, focusY);
    }

    /// <summary>
    /// Odtiká, dokud láva neteče aspoň kus cesty k městu, a vrátí dlaždici
    /// jejího čela. Erupce chodí podle rozvrhu ze seedu, takže je to vždycky
    /// tatáž chvíle; přednost má erupce v noci, kdy láva svítí do tmy, jinak
    /// první. false = svět erupce nemá nebo nepřišla včas.
    /// </summary>
    private static bool TickUntilEruption(Simulation sim, out int x, out int y)
    {
        x = y = 0;
        bool Flowing()
        {
            var (path, front) = sim.ActiveLava;
            return front >= 0 && front >= Math.Min(12, path.Count - 1);
        }

        bool FlowingAtNight() => Flowing() && DayNightCycle.NightFactor(sim.TimeOfDay01) >= 0.9f;

        if (!TickUntil(sim, FlowingAtNight, HazardWaitHours) && !TickUntil(sim, Flowing, HazardWaitHours))
        {
            return false;
        }

        var (path, front) = sim.ActiveLava;
        x = TileKey.X(path[front]);
        y = TileKey.Y(path[front]);
        return true;
    }

    /// <summary>Tiká, dokud podmínka neplatí, nejvýš daný počet herních hodin.</summary>
    private static bool TickUntil(Simulation sim, Func<bool> condition, double hours)
    {
        long limit = (long)(hours * 3600 * Simulation.TicksPerSecond);
        for (long tick = 0; tick < limit; tick++)
        {
            if (condition())
            {
                return true;
            }

            sim.Tick();
        }

        return condition();
    }
}
