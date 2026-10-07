namespace CivDle.Logic.Scene;

/// <summary>
/// Hustota mraků: pár vrstev hodnotového šumu přes sebe a na to práh, aby
/// vznikly ostrůvky zataženo a mezi nimi jasno (převod MonoGame
/// <c>CloudNoise</c>, bez grafického zařízení).
///
/// <para><b>Proč to má vlastní třídu:</b> mraky jsou ve hře dvakrát — jednou
/// jako stíny plující po zemi, podruhé jako vrstva nad městem — a šum
/// z téhož zdroje skvrní i mlhu v údolích. Kdyby si každá vrstva generovala
/// svůj, rozešly by se po první změně.</para>
///
/// <para>Textura se dlaždicově opakuje: vzorkuje se po celých násobcích
/// velikosti, takže levý okraj navazuje na pravý a horní na dolní. V pohybu
/// si oko opakování nevšimne, takže nemusí být velká.</para>
/// </summary>
public static class CloudNoise
{
    /// <summary>
    /// Hustota mraku na daném místě (0 = jasno, 1 = zataženo).
    /// </summary>
    /// <param name="size">Hrana textury v pixelech. Musí být dělitelná 16.</param>
    /// <param name="threshold">
    /// Od jaké hustoty šumu začíná mrak (0–1). Vyšší práh = řidší, oddělenější
    /// ostrůvky; bez prahu je to rovnoměrná šeď, ne mraky.
    /// </param>
    /// <param name="softness">Jak široký je přechod z jasna do zataženo.</param>
    /// <param name="seed">Rozhoduje o tvaru. Dvě vrstvy se stejným seedem by ležely v zákrytu.</param>
    public static float DensityAt(int x, int y, int size, float threshold, float softness, int seed)
    {
        // Tři oktávy: hrubý tvar, členitost, okraje.
        float value =
            Octave(x, y, 4, size, seed) * 0.55f +
            Octave(x, y, 8, size, seed) * 0.30f +
            Octave(x, y, 16, size, seed) * 0.15f;

        return Smooth(Math.Clamp((value - threshold) / softness, 0f, 1f));
    }

    /// <summary>
    /// Celá textura hustot po řádcích shora (pro nahrání do textury; volá se
    /// jednou při startu, ne za snímek).
    /// </summary>
    public static float[] Densities(int size, float threshold, float softness, int seed)
    {
        var densities = new float[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                densities[y * size + x] = DensityAt(x, y, size, threshold, softness, seed);
            }
        }

        return densities;
    }

    /// <summary>Jedna vrstva hodnotového šumu, která se po hraně textury opakuje.</summary>
    private static float Octave(int x, int y, int cells, int size, int seed)
    {
        int cell = size / cells;
        int cx = x / cell;
        int cy = y / cell;
        float fx = Smooth((x % cell) / (float)cell);
        float fy = Smooth((y % cell) / (float)cell);

        float a = Corner(cx, cy, cells, seed);
        float b = Corner(cx + 1, cy, cells, seed);
        float c = Corner(cx, cy + 1, cells, seed);
        float d = Corner(cx + 1, cy + 1, cells, seed);

        return Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
    }

    /// <summary>
    /// Hodnota v rohu buňky. Souřadnice se zbytkem po dělení zabalí dokola,
    /// takže levý okraj textury sedí na pravý a nahoře je totéž co dole.
    /// </summary>
    private static float Corner(int cx, int cy, int cells, int seed)
    {
        int wrappedX = ((cx % cells) + cells) % cells;
        int wrappedY = ((cy % cells) + cells) % cells;

        unchecked
        {
            uint h = (uint)(wrappedX * 374761393 + wrappedY * 668265263 + cells * 1442695041 + seed * 2654435761);
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    private static float Smooth(float t) => t * t * (3f - 2f * t);
}
