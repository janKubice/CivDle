using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Core.Platform;

/// <summary>
/// Co hráč právě dělá, jak to uvidí jeho přátelé na Steamu („Staví Trondheim
/// · 1,2M obyvatel"). Text skládá Steam z tokenů v hráčově jazyce
/// (<see cref="SteamworksExport.RichPresenceLocalization"/>); hra posílá jen
/// jméno tokenu a hodnoty.
/// </summary>
/// <param name="Display">Token stavu (<c>steam_display</c>).</param>
/// <param name="City">Jméno největšího sídla (vlastní jméno, nepřekládá se).</param>
/// <param name="Population">Počet obyvatel zkráceně (1,2M).</param>
/// <param name="World">ID světa kolonie — Steam ho přeloží vnořeným tokenem <c>#World_&lt;id&gt;</c>.</param>
/// <param name="Challenge">ID výzvy — přeloží se tokenem <c>#Challenge_&lt;id&gt;</c>.</param>
public readonly record struct PresenceState(string Display, string City, string Population, string World, string Challenge)
{
    /// <summary>Klíče pro <c>SetRichPresence</c>. Posílají se všechny — token odkazující na nenastavený klíč Steam neukáže.</summary>
    public IEnumerable<(string Key, string Value)> Keys()
    {
        yield return ("steam_display", Display);
        yield return ("city", City);
        yield return ("population", Population);
        yield return ("world", World);
        yield return ("challenge", Challenge);
    }
}

/// <summary>
/// Volitelná schopnost platformy: ukázat přátelům, co hráč dělá. Lokální
/// platforma ji nemá.
/// </summary>
public interface IRichPresence
{
    /// <summary>Nastaví stav (pošle se, jen když se změnil).</summary>
    void SetPresence(PresenceState state);
}

/// <summary>Tokeny Rich Presence a stav podle toho, co se hraje.</summary>
public static class RichPresence
{
    public const string MenuToken = "#Menu";
    public const string FoundingToken = "#Founding";
    public const string CityToken = "#City";
    public const string ColonyToken = "#Colony";
    public const string ChallengeToken = "#Challenge";

    /// <summary>Token → lokalizační klíč textu (texty jsou v <c>data/lang</c> s ostatními).</summary>
    public static IReadOnlyList<(string Token, string LocKey)> Tokens { get; } = new[]
    {
        (MenuToken, "presence.menu"),
        (FoundingToken, "presence.founding"),
        (CityToken, "presence.city"),
        (ColonyToken, "presence.colony"),
        (ChallengeToken, "presence.challenge"),
    };

    /// <summary>Hráč je v hlavním menu.</summary>
    public static PresenceState InMenu { get; } = new(MenuToken, string.Empty, string.Empty, string.Empty, string.Empty);

    /// <summary>Stav podle rozehrané simulace: výzva, kolonie, město, nebo teprve zakládání.</summary>
    public static PresenceState Of(Simulation simulation)
    {
        string population = Numbers.Format(simulation.Population);
        if (simulation.Scenario is { } scenario)
        {
            return new PresenceState(ChallengeToken, string.Empty, population, string.Empty, scenario.Id);
        }

        string city = LargestSettlementName(simulation);
        string world = simulation.Content.World.Id;
        if (world != WorldScope.HomeId)
        {
            return new PresenceState(ColonyToken, city, population, world, string.Empty);
        }

        return city.Length == 0
            ? new PresenceState(FoundingToken, string.Empty, population, string.Empty, string.Empty)
            : new PresenceState(CityToken, city, population, string.Empty, string.Empty);
    }

    private static string LargestSettlementName(Simulation simulation)
    {
        var settlements = simulation.Settlements;
        int best = -1;
        for (int i = 0; i < settlements.Count; i++)
        {
            if (best < 0 || settlements[i].BuildingCount > settlements[best].BuildingCount)
            {
                best = i;
            }
        }

        var names = simulation.Content.SettlementNames;
        return best < 0 || names.Count == 0 ? string.Empty : names[settlements[best].NameIndex % names.Count];
    }
}
