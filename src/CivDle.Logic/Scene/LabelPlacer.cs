namespace CivDle.Logic.Scene;

/// <summary>
/// Rozmístění popisků bez překryvu: popisek, který by zakryl už položený,
/// se nekreslí. Volající klade od nejdůležitějšího (velká sídla napřed),
/// takže z výšky zůstanou čitelná jména metropolí a vesnice ustoupí.
///
/// <para>Rozměry se odhadují z délky textu (<see cref="EstimateWidth"/>) —
/// skutečný layout UI zná šířku až o snímek později a na rozhodnutí
/// „vejde se, nebo ne" odhad stačí. Seznam položených obdélníků se drží mezi
/// snímky, takže kladení nealokuje.</para>
/// </summary>
public sealed class LabelPlacer
{
    /// <summary>Průměrná šířka znaku Noto Sans vůči velikosti písma.</summary>
    public const float CharWidthEm = 0.56f;

    /// <summary>Výška řádku vůči velikosti písma.</summary>
    public const float LineHeightEm = 1.3f;

    private readonly List<Box> _placed = new();
    private readonly float _gap;

    /// <param name="gap">Mezera, kterou si popisky drží mezi sebou (pixely).</param>
    public LabelPlacer(float gap = 4f)
    {
        _gap = gap;
    }

    /// <summary>Kolik popisků je položeno.</summary>
    public int Count => _placed.Count;

    /// <summary>Odhad šířky textu v pixelech.</summary>
    public static float EstimateWidth(string text, float fontSize) => text.Length * fontSize * CharWidthEm;

    /// <summary>Odhad výšky řádku v pixelech.</summary>
    public static float EstimateHeight(float fontSize) => fontSize * LineHeightEm;

    /// <summary>Nový snímek: nic není položeno.</summary>
    public void Clear() => _placed.Clear();

    /// <summary>
    /// Položí obdélník, když nezakryje žádný dřív položený (i s mezerou).
    /// Vrací, jestli se popisek má kreslit.
    /// </summary>
    public bool TryPlace(float left, float top, float width, float height)
    {
        float right = left + width;
        float bottom = top + height;
        for (int i = 0; i < _placed.Count; i++)
        {
            var other = _placed[i];
            if (left < other.Right + _gap && right + _gap > other.Left
                && top < other.Bottom + _gap && bottom + _gap > other.Top)
            {
                return false;
            }
        }

        _placed.Add(new Box(left, top, right, bottom));
        return true;
    }

    private readonly struct Box
    {
        public Box(float left, float top, float right, float bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public float Left { get; }

        public float Top { get; }

        public float Right { get; }

        public float Bottom { get; }
    }
}
