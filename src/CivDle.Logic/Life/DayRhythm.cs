namespace CivDle.Logic.Life;

/// <summary>Kam chodec zrovna jde — podle denní doby.</summary>
public enum Errand
{
    /// <summary>Ráno do práce (dílny, provozy).</summary>
    Work,

    /// <summary>Večer domů.</summary>
    Home,

    /// <summary>Přes den a v noci kamkoli.</summary>
    Anywhere,
}

/// <summary>
/// Denní rytmus ulice (převod MonoGame <c>DayRhythm</c>): ráno se jde do
/// práce, večer domů, v noci je venku jen pár lidí — vylidněné město vypadá
/// jako vypnutá hra, ne jako spící město.
/// </summary>
public static class DayRhythm
{
    private const double MorningStart = 0.22; // ~5:20 — svítá, lidi vyrážejí
    private const double MorningEnd = 0.42;   // ~10:00 — všichni jsou v práci
    private const double EveningStart = 0.68; // ~16:20 — padla
    private const double EveningEnd = 0.88;   // ~21:00 — doma

    private const float NightCrowd = 0.18f;

    /// <summary>Kam se v tuhle dobu chodí.</summary>
    public static Errand ErrandAt(double timeOfDay01)
    {
        double t = Wrap(timeOfDay01);
        if (t >= MorningStart && t < MorningEnd)
        {
            return Errand.Work;
        }

        return t >= EveningStart && t < EveningEnd ? Errand.Home : Errand.Anywhere;
    }

    /// <summary>Kolik z plného počtu chodců je venku (0,18 v noci až 1 přes den).</summary>
    public static float CrowdAt(double timeOfDay01)
    {
        double t = Wrap(timeOfDay01);
        if (t < MorningStart)
        {
            return NightCrowd;
        }

        if (t < MorningEnd)
        {
            return Lerp(NightCrowd, 1f, (float)((t - MorningStart) / (MorningEnd - MorningStart)));
        }

        if (t < EveningStart)
        {
            return 1f;
        }

        if (t < EveningEnd)
        {
            return Lerp(1f, NightCrowd, (float)((t - EveningStart) / (EveningEnd - EveningStart)));
        }

        return NightCrowd;
    }

    /// <summary>Je noc (podle rytmu ulice, ne světla)?</summary>
    public static bool IsNight(double timeOfDay01)
    {
        double t = Wrap(timeOfDay01);
        return t < MorningStart || t >= EveningEnd;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * Math.Clamp(t, 0f, 1f);

    private static double Wrap(double t)
    {
        t %= 1.0;
        return t < 0 ? t + 1.0 : t;
    }
}
