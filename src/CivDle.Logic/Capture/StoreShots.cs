using CivDle.Core.Content;
using CivDle.Core.Sim;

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
    public static (Simulation Simulation, int FocusX, int FocusY) Prepare(GameContent content, StoreShot shot)
    {
        var sim = CityFixture.Grow(content, shot.Seed, shot.Minutes);
        int focusX = sim.CityCenterX;
        int focusY = sim.CityCenterY;

        // Denní záběry chtějí polední světlo — ve hře se stmívá a noční vrstva
        // by město ztmavila tak, že z něj není nic vidět.
        if (shot.Subject is ShotSubject.City or ShotSubject.Scale or ShotSubject.Wonder)
        {
            CityFixture.TickUntilPostcardMoment(sim, content, from: 0.40, to: 0.58);
        }

        switch (shot.Subject)
        {
            case ShotSubject.Night:
            case ShotSubject.NightScale:
                CityFixture.TickUntilTimeOfDay(sim, from: 0.90, to: 0.98);
                break;

            case ShotSubject.Winter:
                CityFixture.TickUntilSeason(sim, "winter");
                CityFixture.TickUntilPostcardMoment(sim, content, from: 0.40, to: 0.58);
                break;

            case ShotSubject.Coast:
                // Podvečer: nízké světlo dá vodě odlesk a budovám dlouhé stíny.
                CityFixture.TickUntilTimeOfDay(sim, from: 0.72, to: 0.78);
                if (CityFixture.TryFindShore(sim, out int shoreX, out int shoreY))
                {
                    (focusX, focusY) = (shoreX, shoreY);
                }

                break;

            case ShotSubject.GoldenHour:
                CityFixture.TickUntilTimeOfDay(sim, from: 0.76, to: 0.82);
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
                    (focusX, focusY) = (wonderX, wonderY);
                }

                break;
        }

        return (sim, focusX, focusY);
    }
}
