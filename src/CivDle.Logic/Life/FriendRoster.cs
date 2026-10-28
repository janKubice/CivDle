namespace CivDle.Logic.Life;

/// <summary>Kamarád ze Steamu, jak ho vidí hra.</summary>
/// <param name="Name">Jak se mu píše v přátelích.</param>
/// <param name="Avatar">ID spritu s obrázkem profilu, nebo <c>null</c>, když ho nemá.</param>
public readonly record struct Friend(string Name, string? Avatar);

/// <summary>
/// Kamarádi, kteří vozí karavany (převod výběru z MonoGame <c>FriendRoster</c>).
///
/// <para><b>Bez Steamu je seznam prázdný</b> a karavany jezdí dál, jen bez
/// jmen — normální stav pro každého, kdo hru spustí napřímo. Seznam se
/// skládá jednou za spuštění (jména a obrázky dodá platforma); tahle třída
/// jen vybírá, kdo veze kterou jízdu.</para>
/// </summary>
public sealed class FriendRoster
{
    /// <summary>Nikdo — karavany bez jmen.</summary>
    public static readonly FriendRoster Empty = new(Array.Empty<Friend>());

    private readonly Friend[] _friends;

    public FriendRoster(IReadOnlyList<Friend> friends)
    {
        _friends = friends.ToArray();
    }

    /// <summary>Kolik kamarádů je k dispozici.</summary>
    public int Count => _friends.Length;

    /// <summary>
    /// Kamarád pro jízdu s klíčem <paramref name="key"/> (město, které karavanu
    /// posílá). Deterministicky, ne náhodně: jedna karavana patří jednomu
    /// člověku po celou cestu — jméno nad vozem nesmí blikat.
    /// </summary>
    public Friend? Pick(long key)
    {
        if (_friends.Length == 0)
        {
            return null;
        }

        ulong hash = unchecked((ulong)key * 0x9E3779B97F4A7C15UL);
        hash ^= hash >> 29;
        return _friends[(int)(hash % (ulong)_friends.Length)];
    }
}
