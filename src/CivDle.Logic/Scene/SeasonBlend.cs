using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Scene;

/// <summary>
/// Roční období, jak je vidí obraz: na začátku nového období se vzhled
/// plynule přelévá z toho předchozího (sníh taje, listí hnědne, vločky
/// řídnou), místo aby se v jediném snímku vyměnil.
///
/// <para><b>Jen render.</b> Hra (úroda, topení, růst) mění období naráz podle
/// kalendáře a tak to zůstává — prolnutí je odvozený pohled na čas, nic
/// neukládá a do simulace nesahá.</para>
///
/// <para><b>Proč po krocích:</b> barva země se peče do chunků terénu a sníh
/// na střechách je v klíči řádků budov. Plynulá hodnota by je přepékala každý
/// snímek; <see cref="Steps"/> kroků za <see cref="TransitionShare"/> období
/// (při běžné rychlosti zhruba každých osm vteřin) je pro oko plynulé a pro
/// cache levné.</para>
/// </summary>
public readonly struct SeasonBlend
{
    /// <summary>Jakou část nového období trvá přechod (čtvrtina = půl herního dne).</summary>
    public const double TransitionShare = 0.25;

    /// <summary>Na kolik kroků se přechod dělí.</summary>
    public const int Steps = 16;

    /// <param name="from">Období, ze kterého se přechází (<c>null</c> = bez období).</param>
    /// <param name="to">Období, do kterého se přechází — to, které teď platí.</param>
    /// <param name="weight">0 = vypadá jako <paramref name="from"/>, 1 = jako <paramref name="to"/>.</param>
    public SeasonBlend(SeasonDef? from, SeasonDef? to, float weight)
    {
        From = from;
        To = to;
        Weight = Math.Clamp(weight, 0f, 1f);
    }

    /// <summary>Předchozí období.</summary>
    public SeasonDef? From { get; }

    /// <summary>Aktuální období (podle kalendáře hry).</summary>
    public SeasonDef? To { get; }

    /// <summary>Kolik z aktuálního období je už vidět (0–1, po krocích).</summary>
    public float Weight { get; }

    /// <summary>
    /// Prolnutí pro aktuální čas simulace. První období hry nemá z čeho
    /// přecházet — nová hra nezačíná táním sněhu, který nikdy nenapadl.
    /// </summary>
    public static SeasonBlend Of(Simulation simulation)
    {
        var current = simulation.CurrentSeason;
        if (current is null)
        {
            return new SeasonBlend(null, null, 1f);
        }

        var calendar = simulation.Content.Seasons;
        long previousDay = simulation.DayNumber - calendar.DaysPerSeason;
        if (previousDay < 1)
        {
            return new SeasonBlend(current, current, 1f);
        }

        var previous = calendar.Seasons[calendar.IndexForDay(previousDay)];
        return new SeasonBlend(previous, current, WeightAt(simulation.SeasonProgress01));
    }

    /// <summary>
    /// Váha aktuálního období podle toho, jak daleko období je: plynulý
    /// rozjezd i dojezd, zaokrouhlený na <see cref="Steps"/> kroků.
    /// </summary>
    public static float WeightAt(double progress01)
    {
        double t = Math.Clamp(progress01 / TransitionShare, 0.0, 1.0);
        double eased = t * t * (3.0 - 2.0 * t);
        return (float)(Math.Round(eased * Steps) / Steps);
    }

    /// <summary>Barva a sníh země (pečou se do terénu).</summary>
    public SeasonGround Ground => SeasonGround.Blend(SeasonGround.From(From), SeasonGround.From(To), Weight);

    /// <summary>Kolik sněhu leží na střechách (0–1).</summary>
    public float SnowCover => Mix((float)(From?.SnowCover ?? 0.0), (float)(To?.SnowCover ?? 0.0));

    /// <summary>Hustota toho, co poletuje vzduchem (plátky, listí, vločky).</summary>
    public float MoteDensity => Mix(Density(From), Density(To));

    /// <summary>Jak rychle to padá.</summary>
    public float MoteFall => Mix(Fall(From), Fall(To));

    /// <summary>Poletuje vůbec něco?</summary>
    public bool HasMotes => MoteDensity > 0.001f && MoteColor is not null;

    /// <summary>
    /// Barva poletujících částic: když je mají obě období, přelije se jedna do
    /// druhé (růžové plátky zbělají ve vločky); jinak barva toho, které je má.
    /// </summary>
    public Rgba? MoteColor
    {
        get
        {
            Rgba? from = From is { HasMotes: true } f ? f.MoteColor!.Value.ToRgba() : null;
            Rgba? to = To is { HasMotes: true } t ? t.MoteColor!.Value.ToRgba() : null;
            if (from is { } a && to is { } b)
            {
                return Rgba.Lerp(a, b, Weight);
            }

            return to ?? from;
        }
    }

    /// <summary>Barva světla scény — mezi světlem obou období.</summary>
    public Rgba LightColor(double timeOfDay01, DayNightConfig config, AtmosphereProfile atmosphere)
    {
        var to = DayNightCycle.LightColor(timeOfDay01, config, To, atmosphere);
        if (Weight >= 1f || ReferenceEquals(From, To))
        {
            return to;
        }

        var from = DayNightCycle.LightColor(timeOfDay01, config, From, atmosphere);
        return Rgba.Lerp(from, to, Weight);
    }

    private float Mix(float from, float to) => from + (to - from) * Weight;

    private static float Density(SeasonDef? season) => season is { HasMotes: true } ? (float)season.MoteDensity : 0f;

    private static float Fall(SeasonDef? season) => season is { HasMotes: true } ? (float)season.MoteFall : 0f;
}
