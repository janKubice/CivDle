namespace CivDle.Core.Sim;

/// <summary>
/// Čísla za hráče, ne za svět: osídlené světy, hvězdy galaxie, obchodní trasy
/// a dohrané výzvy. Achievementy na ně odkazují stejně jako na metriky světa
/// (<see cref="MetricKinds.IsAccount"/>).
///
/// <para><b>Proč vstup simulace a ne vlastní vyhodnocování:</b> simulace profil
/// nezná a číst ho sama nemá (stejně jako <c>SetProfileUnlocks</c>). Hra jí
/// čísla předá a achievement se pak odemkne obvyklou cestou — oznámení,
/// zápis do profilu i na Steam. Neukládá se: je to funkce profilu, ne světa.</para>
/// </summary>
/// <param name="Colonies">Osídlené světy mimo Domovinu.</param>
/// <param name="GalaxyStars">Získané hvězdy světů celkem.</param>
/// <param name="MasterStars">Z toho mistrovské (✦).</param>
/// <param name="TradeRoutes">Vedoucí obchodní trasy.</param>
/// <param name="ChallengesWon">Dohrané výzvy (různé).</param>
public readonly record struct AccountMetrics(
    long Colonies, long GalaxyStars, long MasterStars, long TradeRoutes, long ChallengesWon)
{
    /// <summary>Hodnota metriky účtu; metrika světa → 0.</summary>
    public long Of(MetricKind kind) => kind switch
    {
        MetricKind.Colonies => Colonies,
        MetricKind.GalaxyStars => GalaxyStars,
        MetricKind.MasterStars => MasterStars,
        MetricKind.TradeRoutes => TradeRoutes,
        MetricKind.ChallengesWon => ChallengesWon,
        _ => 0,
    };
}
