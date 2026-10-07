using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Plovoucí popisky („+2", „KRIT!") nad místem akce (převod stavu MonoGame
/// <c>FloatingTextRenderer</c>). Ukotvené ve světě, kreslené konstantní
/// velikostí na obrazovce — čitelné při každém přiblížení. Kreslení je na
/// straně enginu (Unity: popisky UI Toolkitu); tady je jen stav.
///
/// <para>Pevný bazén bez alokací; texty si volající drží v cache, ne skládá
/// při každém kliku.</para>
/// </summary>
public sealed class FloatingTexts
{
    /// <summary>Strop popisků naráz; plný bazén zahodí nejstarší.</summary>
    public const int MaxEntries = 64;

    /// <summary>Jak dlouho popisek žije (s).</summary>
    public const float Life = 1.1f;

    /// <summary>O kolik pixelů obrazovky popisek za život vystoupá.</summary>
    public const float RisePixels = 42f;

    private readonly Entry[] _entries = new Entry[MaxEntries];

    /// <summary>
    /// Mají popisky vůbec vznikat? Vypíná je přístupnostní volba „omezit pohyb";
    /// informace se tím neztratí — čísla jsou i v horním pruhu surovin.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Živých popisků.</summary>
    public int Count { get; private set; }

    /// <summary>Přidá popisek nad bodem světa (světové pixely).</summary>
    public void Add(float worldX, float worldY, string text, Rgba color)
    {
        if (!Enabled)
        {
            return;
        }

        if (Count == MaxEntries)
        {
            _entries[0] = _entries[--Count];
        }

        _entries[Count++] = new Entry(worldX, worldY, text, color, 0f);
    }

    /// <summary>Posune věk a odklidí dožilé.</summary>
    public void Update(float dt)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            _entries[i] = _entries[i] with { Age = _entries[i].Age + dt };
            if (_entries[i].Age >= Life)
            {
                _entries[i] = _entries[--Count];
            }
        }
    }

    /// <summary>Popisek <paramref name="index"/> (0 až <see cref="Count"/> − 1).</summary>
    public ref readonly Entry this[int index] => ref _entries[index];

    /// <summary>
    /// Jeden popisek. <see cref="Alpha"/>: plný první polovinu života, pak
    /// zhasíná; <see cref="Rise"/>: o kolik pixelů obrazovky už vystoupal.
    /// </summary>
    public readonly record struct Entry(float WorldX, float WorldY, string Text, Rgba Color, float Age)
    {
        /// <summary>Průhlednost 0–1.</summary>
        public float Alpha
        {
            get
            {
                float progress = Age / Life;
                return progress < 0.5f ? 1f : Math.Max(0f, 1f - (progress - 0.5f) * 2f);
            }
        }

        /// <summary>Vystoupání v pixelech obrazovky.</summary>
        public float Rise => RisePixels * (Age / Life);
    }
}
