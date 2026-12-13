using CivDle.Core.Content;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Scene;

/// <summary>
/// Co dělá právě běžící období se zemí.
///
/// <para><b>Proč se to nese jako hodnota:</b> barva se zapéká do chunku, takže
/// musí být známá ve chvíli pečení a pak už se nemění. Kdyby si ji painter
/// držel jako měnitelné pole, přestala by být <c>Tile</c> čistá funkce a testy
/// stínování i skály by musely hlídat, v jakém stavu ho nechal test
/// předchozí.</para>
///
/// <para>Prázdná hodnota (<see cref="None"/>) znamená léto: neutrální
/// základ, ke kterému se ostatní období vztahují.</para>
/// </summary>
/// <param name="Tint">Barva, ke které se zem posune (podzimní hněď, jarní zeleň).</param>
/// <param name="Strength">Jak moc se posune (0 = vůbec, 1 = úplně).</param>
/// <param name="Snow">Kolik sněhu leží na zemi (0 = nic, 1 = bílá plocha).</param>
public readonly record struct SeasonGround(Rgba Tint, float Strength, float Snow)
{
    /// <summary>Léto: zem si drží vlastní barvu.</summary>
    public static SeasonGround None => new(Rgba.White, 0f, 0f);

    /// <summary>Přečte vzhled země z definice období. <c>null</c> = neutrální.</summary>
    public static SeasonGround From(SeasonDef? season)
    {
        if (season is null || !season.RepaintsGround)
        {
            return None;
        }

        var tint = season.GroundTint?.ToRgba() ?? Rgba.White;
        return new SeasonGround(tint, (float)season.GroundTintStrength, (float)season.GroundSnow);
    }

    /// <summary>
    /// Země mezi dvěma obdobími (<paramref name="t"/> = 0 → <paramref name="a"/>,
    /// 1 → <paramref name="b"/>). Nádech se míchá vážený svou silou: léto žádný
    /// nádech nemá, takže přechod do podzimu nesmí začít bílou barvou —
    /// podzimní hněď jen pomalu nabírá na síle.
    /// </summary>
    public static SeasonGround Blend(SeasonGround a, SeasonGround b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        if (t <= 0f)
        {
            return a;
        }

        if (t >= 1f)
        {
            return b;
        }

        float weightA = a.Strength * (1f - t);
        float weightB = b.Strength * t;
        float strength = weightA + weightB;
        var tint = strength > 0.0001f ? Rgba.Lerp(a.Tint, b.Tint, weightB / strength) : Rgba.White;
        return new SeasonGround(tint, strength, a.Snow + (b.Snow - a.Snow) * t);
    }

    /// <summary>Dělá tohle období se zemí vůbec něco?</summary>
    public bool Changes => Strength > 0.001f || Snow > 0.001f;

    /// <summary>
    /// Klíč pro cache upečených chunků. Když se změní, musí se napéct znovu —
    /// jinak by na jaře zůstal na mapě podzim.
    ///
    /// <para>Kvantizuje se na setiny: období se mění po dnech, ne plynule,
    /// a přepékat celou mapu kvůli zaokrouhlení ve třetí desetině by bylo
    /// škubnutí bez důvodu.</para>
    /// </summary>
    public int CacheKey =>
        (Tint.PackedValue.GetHashCode() * 397) ^ ((int)(Strength * 100) * 31 + (int)(Snow * 100));
}
