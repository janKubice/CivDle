using System.Numerics;
using CivDle.Core.Sim;

namespace CivDle.Logic.Capture;

/// <summary>
/// Filmový záběr traileru (<c>--cinematic</c>): vypěstovaný svět
/// (<see cref="Setup"/> — stejný popis jako snímek do obchodu), jízda kamery
/// a volitelně časosběr denní doby.
///
/// <para>Na rozdíl od <c>CityShowcase</c> (přelet nad malým městečkem)
/// jde o záběry velkých měst a světů galaxie: dron se sune nad městem, západ
/// slunce přejde do noci a město se rozsvítí, kamera se vytáhne nad metropoli.
/// Všechno je data — nový záběr je nový řádek v <see cref="CinematicShots"/>.</para>
///
/// <para>Vrstva: čistá data a matematika kamery, žádná grafika — testovatelné.
/// Renderuje se mimo reálný čas pevným krokem (<see cref="VideoTiming"/>).</para>
/// </summary>
/// <param name="Name">Jméno složky se snímky (např. <c>04-svetla</c>).</param>
/// <param name="Setup">Svět, semínko, minuty růstu a chvíle záběru (poledne, noc, erupce…).</param>
/// <param name="Seconds">Délka záběru (s rezervou na střih).</param>
/// <param name="ZoomFrom">Přiblížení na začátku (jako <see cref="StoreShot.Zoom"/>, pro 1920×1080).</param>
/// <param name="ZoomTo">Přiblížení na konci.</param>
/// <param name="PanFrom">Posun kamery od ohniska na začátku (dlaždice).</param>
/// <param name="PanTo">Posun kamery od ohniska na konci (dlaždice).</param>
/// <param name="DayFrom">Denní doba na začátku časosběru; <c>null</c> = jak ji nastaví <see cref="Setup"/>.</param>
/// <param name="DayTo">Denní doba na konci (může přetéct přes půlnoc, např. 1,1); <c>null</c> = bez časosběru.</param>
/// <param name="SimSpeed">Kolikrát rychleji než ve hře běží město (stavba v časosběru); 1 = jako hra.</param>
public sealed record CinematicShot(
    string Name,
    StoreShot Setup,
    double Seconds,
    float ZoomFrom,
    float ZoomTo,
    Vector2 PanFrom,
    Vector2 PanTo,
    double? DayFrom = null,
    double? DayTo = null,
    float SimSpeed = 1f)
{
    /// <summary>
    /// Jak moc se pohyb kamery rozjíždí a dobržďuje (0 = stálá rychlost,
    /// 1 = plné zpomalení na krajích). Napůl: záběr se dá střihnout v pohybu
    /// a přesto začíná a končí klidně.
    /// </summary>
    public const float EaseAmount = 0.5f;

    /// <summary>Kolik snímků záběr má.</summary>
    public int FrameCount => VideoTiming.FrameCount(Seconds);

    /// <summary>Má záběr časosběr denní doby?</summary>
    public bool IsTimeLapse => DayFrom is not null && DayTo is not null;

    /// <summary>
    /// Kamera ve snímku: posun od ohniska (dlaždice) a přiblížení. Přiblížení
    /// se prolíná logaritmicky — oddálení z 4 na 0,4 pak působí stejnoměrně,
    /// ne jako pád, který se na konci zastaví.
    /// </summary>
    public (Vector2 PanTiles, float Zoom) CameraAt(int frameIndex)
    {
        float t = Ease(Progress(frameIndex));
        var pan = PanFrom + (PanTo - PanFrom) * t;
        float zoom = MathF.Exp(MathF.Log(ZoomFrom) + (MathF.Log(ZoomTo) - MathF.Log(ZoomFrom)) * t);
        return (pan, zoom);
    }

    /// <summary>
    /// Denní doba ve snímku (0–1) při časosběru; <c>null</c> = nechat simulaci.
    /// Časosběr běží stálou rychlostí — slunce se nezastavuje na krajích záběru.
    /// </summary>
    public double? TimeOfDayAt(int frameIndex)
    {
        if (DayFrom is not { } from || DayTo is not { } to)
        {
            return null;
        }

        double time = from + (to - from) * Progress(frameIndex);
        return time - Math.Floor(time);
    }

    /// <summary>
    /// Kolik tiků simulace odtikat před snímkem (zrychlené město). Stejně jako
    /// <see cref="VideoTiming.TicksBeforeFrame"/> rozdíl celočíselných součtů,
    /// takže se zaokrouhlení nesčítá.
    /// </summary>
    public int TicksBeforeFrame(int frameIndex)
    {
        if (frameIndex <= 0)
        {
            return 0;
        }

        return TotalTicksBy(frameIndex) - TotalTicksBy(frameIndex - 1);
    }

    private int TotalTicksBy(int frames) =>
        (int)(Math.Max(0, frames) * (double)Simulation.TicksPerSecond * Math.Max(0f, SimSpeed) / VideoTiming.Fps);

    /// <summary>Postup záběrem 0–1 (poslední snímek = 1).</summary>
    private float Progress(int frameIndex) =>
        FrameCount <= 1 ? 1f : Math.Clamp(frameIndex / (float)(FrameCount - 1), 0f, 1f);

    private static float Ease(float t)
    {
        float smooth = t * t * (3f - 2f * t);
        return t + (smooth - t) * EaseAmount;
    }
}
