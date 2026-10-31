namespace CivDle.Core.Platform;

/// <summary>
/// Sdílené žebříčky, které chodí ze sítě se zpožděním (Steam). Volitelná
/// schopnost platformy vedle <see cref="IPlatformServices"/> — lokální
/// platforma ji nemá, má jen osobní rekordy.
///
/// <para><b>Proč zvlášť:</b> <see cref="IPlatformServices.TopScores"/> vrací,
/// co je po ruce; obrazovka žebříčků ale potřebuje vědět, kdy dorazilo něco
/// nového (a kolikátý je hráč, i když není v první desítce), aby se
/// překreslila jen tehdy.</para>
/// </summary>
public interface ILeaderboardFeed
{
    /// <summary>Roste pokaždé, když dorazí nová data — obrazovka se překreslí jen při změně.</summary>
    int Revision { get; }

    /// <summary>Hráčův zápis v žebříčku (pořadí mezi všemi), nebo <c>null</c>, dokud ho platforma nezná.</summary>
    LeaderboardEntry? PlayerEntry(string leaderboardId);

    /// <summary>Požádá o čerstvou špičku a hráčovo pořadí (výsledek dorazí později, <see cref="Revision"/>).</summary>
    void Refresh(string leaderboardId);
}
