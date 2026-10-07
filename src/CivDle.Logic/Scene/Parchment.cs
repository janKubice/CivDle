using CivDle.Logic.Primitives;

namespace CivDle.Logic.Scene;

/// <summary>
/// Z dálky vypadá svět jako nakreslená mapa, ne jako vyblitá satelitní fotka
/// (převod pravidel MonoGame <c>ParchmentOverlay</c>).
///
/// <para><b>Proč zrovna při oddálení:</b> zblízka nese obraz detail. Jak se
/// hráč oddálí, detail zmizí a zbydou barevné plochy — a ty bez detailu
/// vypadají jako tabulka. Papír tu díru zaplní: zrno, vlákna a teplý tón
/// dají velké ploše texturu a velkému oddálení vlastní záměr.</para>
///
/// <para>Kreslí se <b>násobením</b> přes terén: papír je povrch, na kterém
/// mapa leží, takže tmavá vlákna mají ztmavit i mapu. Zrno sedí na
/// <b>obrazovce</b>, ne ve světě — papír se s posunem mapy nehýbe.</para>
/// </summary>
public static class Parchment
{
    /// <summary>Hrana textury zrna. Dlaždicově se opakuje, takže stačí malá.</summary>
    public const int TextureSize = 128;

    /// <summary>Od tohohle přiblížení papír začíná prosvítat (práh pohledu z výšky).</summary>
    public const float FadeInZoom = WorldLod.AggregateZoom;

    /// <summary>Pod tímhle přiblížením je papír naplno.</summary>
    public const float FullZoom = FadeInZoom * 0.45f;

    /// <summary>Nejsilnější, co papír udělá. Přes třetinu už je z mapy hnědý hadr.</summary>
    public const float MaxStrength = 0.34f;

    /// <summary>Kolik pixelů obrazovky zabere jedno opakování zrna (MonoGame vzorkoval půlku výřezu).</summary>
    public const int ScreenPixelsPerTexel = 2;

    /// <summary>Teplý tón papíru. Násobí se, takže tmavší než bílá znamená „ušpinit".</summary>
    public static readonly Rgba Paper = new(238, 226, 202);

    /// <summary>Jak silný je papírový vzhled při daném přiblížení (0 = vypnuto), s hladkým nástupem.</summary>
    public static float StrengthAt(float zoom)
    {
        if (zoom >= FadeInZoom)
        {
            return 0f;
        }

        if (zoom <= FullZoom)
        {
            return 1f;
        }

        float t = (FadeInZoom - zoom) / (FadeInZoom - FullZoom);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Barva, kterou se zrno násobí: mezi bílou (nic) a <see cref="Paper"/>.</summary>
    public static Rgba Tint(float strength)
    {
        float amount = MaxStrength * Math.Clamp(strength, 0f, 1f);
        return new Rgba(
            (byte)MathF.Round(255 + (Paper.R - 255) * amount),
            (byte)MathF.Round(255 + (Paper.G - 255) * amount),
            (byte)MathF.Round(255 + (Paper.B - 255) * amount));
    }

    /// <summary>
    /// Zrno papíru po řádcích shora: jemný šum a přes něj delší vodorovná
    /// vlákna (ruční papír má směr). Bílá znamená „nech být".
    /// </summary>
    public static Rgba[] Grain()
    {
        var pixels = new Rgba[TextureSize * TextureSize];
        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float speck = Hash(x, y, 1) * 0.10f;
                float fibre = Hash(x / 7, y, 2) * 0.14f;
                float darken = speck + fibre;
                pixels[y * TextureSize + x] = new Rgba(
                    ToByte(1f - darken), ToByte(1f - darken * 0.94f), ToByte(1f - darken * 0.82f));
            }
        }

        return pixels;
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);

    /// <summary>Deterministický hash 0–1 — papír musí vypadat vždy stejně.</summary>
    private static float Hash(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }
    }
}
