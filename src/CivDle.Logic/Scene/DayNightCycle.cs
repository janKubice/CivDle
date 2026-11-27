using System.Numerics;
using CivDle.Core.Content;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Scene;

/// <summary>
/// Křivka dne: síla noci, zlatá hodina, grading a barva světla (převod
/// výpočetní části MonoGame <c>DayNightCycle</c>). Čas dodává simulace,
/// barvy a síly jsou v datech (<see cref="DayNightConfig"/>, atmosféra
/// světa) — tady je jen „jak".
///
/// <para>Kreslení (překryv noci, násobení scény) je v Unity věc Global Light
/// 2D a Volume (F4); sem patří jen čísla, na kterých se musí všechny vrstvy
/// shodnout — noční záře města z výšky, okna, lampy.</para>
/// </summary>
public static class DayNightCycle
{
    // Svítání ~06:00 (t 0.25), soumrak ~19:00 (t 0.79); rampy ±7 % dne.
    private const float SunriseStart = 0.18f;
    private const float SunriseEnd = 0.32f;
    private const float SunsetStart = 0.72f;
    private const float SunsetEnd = 0.86f;

    // Kotvy gradingu: kdy je světlo teplé, kdy bílé a kdy studené.
    private const float Morning = 0.28f;
    private const float Noon = 0.50f;
    private const float Evening = 0.78f;

    /// <summary>Jak daleko od bílé posune grading světlo (krytí závoje × tohle).</summary>
    private const float GradeReach = 2.2f;

    /// <summary>Noc nesmí spadnout na čerň — zbytek světla je měsíc.</summary>
    private const float MinimumLight = 0.14f;

    /// <summary>Síla noci 0–1 (1 = hluboká noc). Plynulé rampy při svítání a soumraku.</summary>
    public static float NightFactor(double timeOfDay01)
    {
        float t = (float)timeOfDay01;
        if (t < SunriseStart || t >= SunsetEnd)
        {
            return 1f;
        }

        if (t < SunriseEnd)
        {
            return 1f - SmoothStep((t - SunriseStart) / (SunriseEnd - SunriseStart));
        }

        if (t < SunsetStart)
        {
            return 0f;
        }

        return SmoothStep((t - SunsetStart) / (SunsetEnd - SunsetStart));
    }

    /// <summary>Síla zlatavého nádechu 0–1 — vrcholí při svítání a soumraku.</summary>
    public static float DuskFactor(double timeOfDay01)
    {
        float t = (float)timeOfDay01;
        return MathF.Max(Bump(t, center: 0.25f, width: 0.09f), Bump(t, center: 0.79f, width: 0.09f));
    }

    /// <summary>
    /// Barevný nádech podle denní doby (grading): ráno teplé, poledne bílé,
    /// večer studené; kotvy a síla z atmosféry světa. V noci krytí klesne na
    /// nulu, aby zlom večer → ráno nebyl vidět.
    /// </summary>
    public static (Rgba Color, float Alpha) Grade(double timeOfDay01, AtmosphereProfile atmosphere)
    {
        float t = (float)(timeOfDay01 - Math.Floor(timeOfDay01));
        var morning = atmosphere.Morning.ToRgba();
        var noon = atmosphere.Noon.ToRgba();
        var evening = atmosphere.Evening.ToRgba();
        float morningAlpha = (float)atmosphere.MorningAlpha;
        float eveningAlpha = (float)atmosphere.EveningAlpha;
        float daylight = 1f - NightFactor(t);

        if (t < Noon)
        {
            float k = Math.Clamp((t - Morning) / (Noon - Morning), 0f, 1f);
            return (Rgba.Lerp(morning, noon, k), Lerp(morningAlpha, 0f, k) * daylight);
        }

        float e = Math.Clamp((t - Noon) / (Evening - Noon), 0f, 1f);
        return (Rgba.Lerp(noon, evening, e), Lerp(0f, eveningAlpha, e) * daylight);
    }

    /// <summary>
    /// Barva světla, kterou se násobí scéna: nádech světa, grading, období,
    /// zlatá hodina a noc (do modra, nikdy pod <see cref="MinimumLight"/>).
    /// Jediné místo pro celou hru — hra i fotky musí svítit stejně.
    /// </summary>
    public static Rgba LightColor(double timeOfDay01, DayNightConfig config, SeasonDef? season, AtmosphereProfile atmosphere)
    {
        var light = Vector3.One;

        if (atmosphere.TintStrength > 0.001)
        {
            light *= Lerp3(Vector3.One, ToVector3(atmosphere.Tint.ToRgba()), (float)atmosphere.TintStrength);
        }

        var (gradeColor, gradeAlpha) = Grade(timeOfDay01, atmosphere);
        if (gradeAlpha > 0.001f)
        {
            light *= Lerp3(Vector3.One, ToVector3(gradeColor), gradeAlpha * GradeReach);
        }

        if (season is { TintAlpha: > 0.001 })
        {
            light *= Lerp3(Vector3.One, ToVector3(season.TintColor.ToRgba()), (float)season.TintAlpha);
        }

        float dusk = DuskFactor(timeOfDay01);
        if (dusk > 0.001f)
        {
            light *= Lerp3(Vector3.One, ToVector3(config.DuskColor.ToRgba()), (float)(config.DuskAlpha * dusk));
        }

        float night = NightFactor(timeOfDay01);
        if (night > 0.001f)
        {
            // Tma nastupuje se čtvercem noci: za soumraku (noc 0,5) ztmaví
            // jen na čtvrtinu, takže zlatá hodina zůstane zlatá a teprve hluboká
            // noc je modrá. Rozsvěcení oken jde dál podle NightFactor — města
            // se rozsvítí ještě do světla, jako ve skutečnosti.
            var nightColor = ToVector3(config.NightColor.ToRgba());
            float strength = (float)(config.NightAlpha * night * night);
            light *= Lerp3(Vector3.One, Lerp3(nightColor, Vector3.Zero, 0.35f), strength);
            light = Vector3.Max(light, new Vector3(MinimumLight));
        }

        return new Rgba((int)(light.X * 255), (int)(light.Y * 255), (int)(light.Z * 255));
    }

    /// <summary>
    /// Síla záře (bloom) podle denní doby — výraznější za zlaté hodiny a v noci,
    /// kdy se rozlévají okna a lampy (ve dne by stejná síla rozmazala sníh).
    /// </summary>
    public static float BloomStrength(double timeOfDay01) =>
        0.10f + 0.16f * DuskFactor(timeOfDay01) + NightBloom * NightFactor(timeOfDay01);

    /// <summary>O kolik záře zesílí v hluboké noci.</summary>
    private const float NightBloom = 0.06f;

    /// <summary>
    /// Lineární prolnutí jako MonoGame (<c>a + (b − a) · t</c>). System.Numerics
    /// počítá <c>a · (1 − t) + b · t</c>, což se v posledním bitu liší — a po
    /// oříznutí na celé číslo by se světlo o jednotku rozešlo.
    /// </summary>
    private static Vector3 Lerp3(Vector3 a, Vector3 b, float t) =>
        new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);

    private static Vector3 ToVector3(Rgba color) => new(color.R / 255f, color.G / 255f, color.B / 255f);

    private static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);

    private static float Bump(float t, float center, float width) =>
        MathF.Max(0f, 1f - MathF.Abs(t - center) / width);
}
