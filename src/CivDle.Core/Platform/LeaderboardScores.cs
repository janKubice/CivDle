namespace CivDle.Core.Platform;

/// <summary>Jak se hodnota žebříčku vejde do 32 bitů Steamu.</summary>
public enum LeaderboardScale
{
    /// <summary>Počet: posílá se, jak je, nad <see cref="int.MaxValue"/> se zastaví na stropu.</summary>
    Count,

    /// <summary>
    /// Násobek, který roste o řády (síla civilizace ×N): posílá se tisícinásobek
    /// dekadického logaritmu. Pořadí zůstane přesné a vejde se cokoli do 10^308;
    /// hra si hodnotu převede zpět.
    /// </summary>
    Logarithmic,

    /// <summary>Čas v milisekundách (nižší je lepší).</summary>
    Milliseconds,
}

/// <summary>
/// Převod hodnot žebříčku na skóre Steamu a zpět.
///
/// <para><b>Proč:</b> Steam drží skóre jako <c>int32</c>. Populace pozdní hry
/// (miliardy) i síla civilizace ×N ho přerostou — přetečení by z rekordu udělalo
/// záporné číslo na konci žebříčku. Lokální platforma drží <c>long</c> a převod
/// nepotřebuje.</para>
/// </summary>
public static class LeaderboardScores
{
    /// <summary>Hodnota → skóre Steamu.</summary>
    public static int ToPlatform(LeaderboardScale scale, long value)
    {
        if (scale == LeaderboardScale.Logarithmic)
        {
            return value <= 1 ? 0 : (int)Math.Round(Math.Log10(value) * 1000.0);
        }

        return (int)Math.Max(0, Math.Min(int.MaxValue, value));
    }

    /// <summary>Skóre Steamu → hodnota (u logaritmické přibližně, na tři platné cifry).</summary>
    public static long FromPlatform(LeaderboardScale scale, int score)
    {
        if (scale == LeaderboardScale.Logarithmic)
        {
            double value = Math.Pow(10.0, score / 1000.0);
            return value >= long.MaxValue ? long.MaxValue : (long)Math.Round(value);
        }

        return score;
    }
}
