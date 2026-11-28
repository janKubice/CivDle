using System.Numerics;

namespace CivDle.Logic.Capture;

/// <summary>
/// Záběry traileru (<c>--cinematic</c>) v pořadí střihu.
///
/// <para><b>Dramaturgie</b> (střih je v taktech hudby, viz
/// <c>tools/promo/trailer.py</c>): úsvit nad vesnicí → poledne a přístav →
/// západ slunce přejde v noc a město se rozsvítí → oddálení nad metropoli →
/// šest světů galaxie rychlejším střihem → noční velkoměsto z výšky pod logem.
/// Metropole a finále jsou velkoměsto pozdní hry (<see cref="MetropolisFixture"/>).</para>
///
/// <para>Délky jsou takty (<see cref="BarSeconds"/>) a k nim
/// <see cref="Handle"/> rezervy — střih si vybere, kde přesně začít.
/// Světy a chvíle jsou ty z propagačních snímků (<see cref="StoreShots.Promo"/>),
/// takže semínka i přiblížení jsou prověřená.</para>
/// </summary>
public static class CinematicShots
{
    /// <summary>Tempo hudby traileru.</summary>
    public const double Bpm = 100;

    /// <summary>Délka taktu (4/4) v sekundách.</summary>
    public const double BarSeconds = 4 * 60 / Bpm;

    /// <summary>Rezerva na střih na konci každého záběru (s).</summary>
    public const double Handle = 0.8;

    /// <summary>Záběry v pořadí střihu.</summary>
    public static IReadOnlyList<CinematicShot> Trailer { get; } = new[]
    {
        // Úvod: slunce vychází nad městečkem u zálivu, kamera se pomalu snáší.
        // (Pobřeží s lesem — v zimní pláni stejných srubů by úvod nic neřekl.)
        Shot("01-usvit", new StoreShot("usvit", ShotSubject.Coast, Minutes: 16, Zoom: 3.4f, Seed: 777001, Hud: false),
            bars: 4, zoomFrom: 2.6f, zoomTo: 3.6f, panFrom: new(4f, -5f), panTo: new(0f, 0f), dayFrom: 0.21, dayTo: 0.33),

        // Poledne: dron se sune nad ulicemi.
        Shot("02-poledne", new StoreShot("poledne", ShotSubject.City, Minutes: 16, Zoom: 3.4f, Seed: 20260728, Hud: false),
            bars: 2, zoomFrom: 3.5f, zoomTo: 3.2f, panFrom: new(-6f, 1f), panTo: new(4f, -1f)),

        // Přístav v podvečer: odlesk na vodě.
        Shot("03-pristav", new StoreShot("pristav", ShotSubject.Coast, Minutes: 16, Zoom: 3.2f, Seed: 20260728, Hud: false),
            bars: 2, zoomFrom: 3.0f, zoomTo: 3.5f, panFrom: new(0f, 3f), panTo: new(0f, -2f)),

        // Velký okamžik: západ slunce přejde v noc a město se rozsvítí.
        Shot("04-svetla", new StoreShot("svetla", ShotSubject.GoldenHour, Minutes: 16, Zoom: 3.2f, Seed: 20260728, Hud: false),
            bars: 4, zoomFrom: 3.3f, zoomTo: 2.0f, panFrom: new(0f, 0f), panTo: new(0f, 2f), dayFrom: 0.74, dayTo: 0.98),

        // Oddálení nad metropoli: z ulic mezi věžáky až nad celé velkoměsto.
        Shot("05-metropole", new StoreShot("metropole", ShotSubject.Scale, Minutes: 0, Zoom: 0.5f, Seed: 4242, Hud: false, Metropolis: true),
            bars: 3, zoomFrom: 2.4f, zoomTo: 0.42f, panFrom: new(6f, 4f), panTo: new(0f, 0f)),

        // Galaxie: šest světů, každý dva takty.
        Shot("06-duna", new StoreShot("duna", ShotSubject.GoldenHour, Minutes: 75, Zoom: 4.0f, Seed: 11, World: "dune", Hud: false),
            bars: 2, zoomFrom: 4.2f, zoomTo: 3.6f, panFrom: new(-3f, 0f), panTo: new(3f, 0f)),
        // Polární noc za jasna (StoreShots čeká na jasno); simulace stojí, aby
        // se během záběru nerozjela vánice (animace vody, kouře a záře jdou dál).
        Shot("07-mraz", new StoreShot("mraz", ShotSubject.WinterNight, Minutes: 75, Zoom: 3.8f, Seed: 11, World: "frost", Hud: false),
            bars: 2, zoomFrom: 3.3f, zoomTo: 3.9f, panFrom: new(0f, 3f), panTo: new(0f, -1f), simSpeed: 0f),
        Shot("08-souostrovi", new StoreShot("souostrovi", ShotSubject.Coast, Minutes: 75, Zoom: 3.8f, Seed: 11, World: "archipelago", Hud: false),
            bars: 2, zoomFrom: 3.9f, zoomTo: 3.3f, panFrom: new(3f, 2f), panTo: new(-2f, -1f)),
        Shot("09-vyhen", new StoreShot("vyhen", ShotSubject.Eruption, Minutes: 60, Zoom: 3.6f, Seed: 11, World: "forge", Hud: false),
            bars: 2, zoomFrom: 3.0f, zoomTo: 3.8f, panFrom: new(0f, 0f), panTo: new(0f, 0f)),
        // Kamera míří na okraj paluby (StoreShots); posun dolů drží palubu ve
        // spodních dvou třetinách a nad ní oblačné moře.
        Shot("10-nebesa", new StoreShot("nebesa", ShotSubject.GoldenHour, Minutes: 75, Zoom: 4.0f, Seed: 11, World: "gas_giant", Hud: false),
            bars: 2, zoomFrom: 3.6f, zoomTo: 3.0f, panFrom: new(-3f, 4f), panTo: new(2f, 2f)),
        Shot("11-xeno", new StoreShot("xeno", ShotSubject.DeepNight, Minutes: 75, Zoom: 4.0f, Seed: 11, World: "xeno", Hud: false),
            bars: 2, zoomFrom: 3.5f, zoomTo: 4.2f, panFrom: new(2f, 2f), panTo: new(0f, 0f)),

        // Finále: noční velkoměsto z výšky; poslední tři takty pod logem.
        Shot("12-finale", new StoreShot("finale", ShotSubject.NightScale, Minutes: 0, Zoom: 0.4f, Seed: 20260816, Hud: false, Metropolis: true),
            bars: 9, zoomFrom: 1.6f, zoomTo: 0.36f, panFrom: new(0f, 8f), panTo: new(0f, 0f)),
    };

    /// <summary>Celková délka střihu v taktech (bez rezerv).</summary>
    public static int TotalBars => Trailer.Sum(shot => (int)Math.Round((shot.Seconds - Handle) / BarSeconds));

    private static CinematicShot Shot(
        string name, StoreShot setup, int bars, float zoomFrom, float zoomTo, Vector2 panFrom, Vector2 panTo,
        double? dayFrom = null, double? dayTo = null, float simSpeed = 1f) =>
        new(name, setup, bars * BarSeconds + Handle, zoomFrom, zoomTo, panFrom, panTo, dayFrom, dayTo, simSpeed);
}
