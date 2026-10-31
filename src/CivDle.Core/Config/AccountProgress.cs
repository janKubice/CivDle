using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Sim;

namespace CivDle.Core.Config;

/// <summary>
/// Spočítá čísla účtu hráče (<see cref="AccountMetrics"/>) z profilu a galaxie
/// — podklad achievementů a žebříčků, které nepatří jednomu světu.
///
/// <para><b>Co je mistrovská hvězda, ví obsah světa</b> (skupina úkolu), ne
/// profil: profil drží jen ID splněných hvězd. Svět, který v galaxii už není
/// (mod ho odebral), se nepočítá — achievement nesmí padnout kvůli datům.</para>
/// </summary>
public static class AccountProgress
{
    /// <param name="profile">Profil hráče (sbírka galaxie, dohrané výzvy).</param>
    /// <param name="galaxy">Obsah světů (které hvězdy jsou mistrovské).</param>
    /// <param name="state">Rozehraná galaxie (obchodní trasy); <c>null</c> = žádná.</param>
    /// <param name="scenarios">Výzvy ve hře — dohraná výzva, která už neexistuje, se nepočítá.</param>
    public static AccountMetrics Measure(
        PlayerProfile profile, GalaxyContent galaxy, GalaxyState? state, ScenarioCatalog scenarios)
    {
        long colonies = 0, stars = 0, master = 0;
        foreach (var (worldId, collection) in profile.Galaxy)
        {
            if (worldId == WorldScope.HomeId || galaxy.Catalog.Find(worldId) is null)
            {
                continue;
            }

            colonies++;
            stars += collection.Stars.Count;
            master += CountMasterStars(galaxy.For(worldId), collection.Stars);
        }

        long challenges = 0;
        for (int i = 0; i < scenarios.Count; i++)
        {
            if (profile.WonChallenges.Contains(scenarios[i].Id))
            {
                challenges++;
            }
        }

        long routes = state?.Trade.Routes.Count ?? 0;
        return new AccountMetrics(colonies, stars, master, routes, challenges);
    }

    private static long CountMasterStars(GameContent world, IReadOnlyList<string> stars)
    {
        long count = 0;
        foreach (string star in stars)
        {
            if (world.Quests.TryIndexOf(star, out int index) && world.Quests[index].Group == QuestGroup.StarMaster)
            {
                count++;
            }
        }

        return count;
    }
}
