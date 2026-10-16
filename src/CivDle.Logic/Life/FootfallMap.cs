namespace CivDle.Logic.Life;

/// <summary>
/// Kudy se chodí (převod MonoGame <c>FootfallMap</c>): chodci hlásí došlapy
/// mimo cesty, opotřebení pomalu vyprchá. Z toho se kreslí vyšlapané stezky —
/// cesta vzniká tím, kudy lidé chodí navzdory tomu, že tudy cesta nevede.
///
/// <para>Řídká mapa (slovník po dlaždicích) se stropem: nejslabší stopy se
/// zapomenou. Vyprchává jednou za pár sekund, i když se hráč dívá jinam —
/// jinak by se po hodině objevily stezky přesně, jak je opustil.</para>
/// </summary>
public sealed class FootfallMap
{
    /// <summary>Kolik opotřebení přidá jeden došlap.</summary>
    public const float StepGain = 0.035f;

    /// <summary>Strop dlaždic ve slovníku.</summary>
    public const int MaxCells = 4096;

    private const float DecayIntervalSeconds = 2f;
    private const float DecayKeep = 0.94f;
    private const float Forget = 0.02f;

    // Kapacita na strop hned (s rezervou na stopy mezi dvěma prořezáními):
    // slovník i pomocné seznamy by jinak rostly za běhu, jak se šíří stezky.
    // Je to pár set kilobajtů za celé město.
    private const int Capacity = MaxCells + MaxCells / 4;

    private readonly Dictionary<long, float> _wear = new(Capacity);
    private readonly List<long> _expired = new(Capacity);
    private readonly List<(long Key, float Value)> _pending = new(Capacity);
    private float _sinceDecay;

    /// <summary>Kolik dlaždic má nějakou stopu.</summary>
    public int Count => _wear.Count;

    /// <summary>Někdo šlápl na dlaždici.</summary>
    public void Step(int tileX, int tileY)
    {
        long key = Key(tileX, tileY);
        _wear.TryGetValue(key, out float wear);
        _wear[key] = MathF.Min(1f, wear + StepGain);
    }

    /// <summary>Opotřebení dlaždice (0–1).</summary>
    public float WearAt(int tileX, int tileY) =>
        _wear.TryGetValue(Key(tileX, tileY), out float wear) ? wear : 0f;

    /// <summary>Procházení stop bez alokace (strukturový enumerátor slovníku).</summary>
    public Dictionary<long, float>.Enumerator GetEnumerator() => _wear.GetEnumerator();

    /// <summary>Dlaždice z klíče procházení.</summary>
    public static void TileOf(long key, out int tileX, out int tileY)
    {
        tileX = (int)(uint)(key >> 32);
        tileY = (int)(uint)key;
    }

    /// <summary>Vyprchávání (jednou za pár sekund) a strop.</summary>
    public void Update(float dt)
    {
        _sinceDecay += dt;
        if (_sinceDecay < DecayIntervalSeconds)
        {
            return;
        }

        _sinceDecay = 0f;
        Fade();
        if (_wear.Count > MaxCells)
        {
            DropFaintest();
        }
    }

    /// <summary>Zapomene všechny stopy (nový svět, Vzestup).</summary>
    public void Clear()
    {
        _wear.Clear();
        _sinceDecay = 0f;
    }

    private void Fade()
    {
        _expired.Clear();
        foreach (var pair in _wear)
        {
            float faded = pair.Value * DecayKeep;
            if (faded < Forget)
            {
                _expired.Add(pair.Key);
            }
            else
            {
                _pending.Add((pair.Key, faded));
            }
        }

        foreach (var (key, value) in _pending)
        {
            _wear[key] = value;
        }

        foreach (long key in _expired)
        {
            _wear.Remove(key);
        }

        _pending.Clear();
    }

    private void DropFaintest()
    {
        float threshold = 0f;
        for (int pass = 0; pass < 8 && _wear.Count > MaxCells; pass++)
        {
            threshold += 0.1f;
            _expired.Clear();
            foreach (var pair in _wear)
            {
                if (pair.Value <= threshold)
                {
                    _expired.Add(pair.Key);
                }
            }

            foreach (long key in _expired)
            {
                _wear.Remove(key);
            }
        }
    }

    private static long Key(int tileX, int tileY) => ((long)(uint)tileX << 32) | (uint)tileY;
}
