namespace CivDle.Logic.Scene;

/// <summary>
/// Kácení stromů a lámání kamene kliknutím — čistě vizuální stav (převod
/// části MonoGame <c>HarvestableRenderer</c>): každý klik strom viditelně
/// zmenší, po <see cref="ClicksToFell"/> klicích spadne (anticipace + payoff,
/// game-feel-wow.md) a chvíli je z něj pařez, než doroste.
///
/// <para>Simulace o tom neví: uzly jsou nekonečné a bezstavové, tohle je
/// řídká mapa naklikaných dlaždic jen pro obraz. Dlaždice, které tu jsou,
/// kreslí synchronizace zvlášť (hýbou se), ostatní stromy stojí v síti.</para>
/// </summary>
public sealed class HarvestChops
{
    /// <summary>Kliků do pádu stromu.</summary>
    public const int ClicksToFell = 4;

    /// <summary>Jak dlouho strom padá.</summary>
    public const float FallSeconds = 0.5f;

    /// <summary>Jak dlouho dorůstá pařez.</summary>
    public const float RegrowSeconds = 6f;

    private readonly Dictionary<long, ChopState> _chops = new();
    private readonly List<long> _finished = new();

    /// <summary>Zvedne se, kdykoli dlaždice přibude nebo zmizí (síť stromů se překreslí).</summary>
    public int Revision { get; private set; }

    /// <summary>Kolik dlaždic je právě naklikaných.</summary>
    public int Count => _chops.Count;

    /// <summary>Dlaždice se stavem (klíč <see cref="Key"/>) — pro kreslení animace.</summary>
    public Dictionary<long, ChopState>.Enumerator GetEnumerator() => _chops.GetEnumerator();

    /// <summary>Zaznamená klik na těžitelnou dlaždici. Vrací true, když strom právě spadl (payoff).</summary>
    public bool RegisterChop(int tileX, int tileY)
    {
        long key = Key(tileX, tileY);
        if (!_chops.TryGetValue(key, out var state))
        {
            state = new ChopState();
            _chops[key] = state;
            Revision++;
        }

        if (state.RegrowTimer > 0f)
        {
            return false; // pařez ještě dorůstá — klik se nepočítá do kácení
        }

        state.Clicks++;
        if (state.Clicks >= ClicksToFell)
        {
            state.FallTimer = FallSeconds;
            return true;
        }

        return false;
    }

    /// <summary>Posune pády a dorůstání; dorostlé dlaždice zapomene.</summary>
    public void Update(float dt)
    {
        _finished.Clear();
        foreach (var pair in _chops)
        {
            var state = pair.Value;
            if (state.FallTimer > 0f)
            {
                state.FallTimer -= dt;
                if (state.FallTimer <= 0f)
                {
                    state.RegrowTimer = RegrowSeconds; // spadl → pařez
                }
            }
            else if (state.RegrowTimer > 0f)
            {
                state.RegrowTimer -= dt;
                if (state.RegrowTimer <= 0f)
                {
                    _finished.Add(pair.Key); // dorostl → zpět do plného stavu
                }
            }
        }

        for (int i = 0; i < _finished.Count; i++)
        {
            _chops.Remove(_finished[i]);
        }

        if (_finished.Count > 0)
        {
            Revision++;
        }
    }

    /// <summary>Stav naklikané dlaždice; <c>null</c> = strom stojí nedotčený.</summary>
    public ChopState? StateAt(int tileX, int tileY) => _chops.TryGetValue(Key(tileX, tileY), out var state) ? state : null;

    /// <summary>Klíč dlaždice (x v horních 32 bitech).</summary>
    public static long Key(int x, int y) => ((long)x << 32) | (uint)y;

    /// <summary>Dlaždice z klíče.</summary>
    public static (int X, int Y) Unpack(long key) => ((int)(key >> 32), (int)key);

    /// <summary>Stav jednoho stromu.</summary>
    public sealed class ChopState
    {
        /// <summary>Kliků od posledního dorůstání.</summary>
        public int Clicks { get; set; }

        /// <summary>&gt; 0 = právě padá.</summary>
        public float FallTimer { get; set; }

        /// <summary>&gt; 0 = pařez dorůstá.</summary>
        public float RegrowTimer { get; set; }
    }
}
