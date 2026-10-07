namespace CivDle.Logic.Scene;

/// <summary>
/// Mlha ležící v údolích a u vody (převod pravidel MonoGame
/// <c>ValleyMistRenderer</c>).
///
/// <para><b>Proč to scéna potřebuje:</b> reliéf terénu ukáže, kde je svah,
/// ale nížina a náhorní plošina vypadají pořád stejně. Mlha leží tam, kde je
/// <b>nízko</b> — a tím dá krajině třetí rozměr, který jinak z pohledu shora
/// nejde ukázat. Navíc je nejhustší za rozbřesku, takže s denní dobou dýchá.</para>
///
/// <para><b>Jak se pozná údolí:</b> výška se vzorkuje na hrubé mřížce po
/// <see cref="CellTiles"/> dlaždicích a mlha je tam, kde je pod prahem.
/// Čísla jsou změřená: souš má výšku v pátém percentilu 0,47 a v mediánu
/// 0,54, takže práh 0,52 vezme zhruba spodní třetinu souše.</para>
/// </summary>
public static class ValleyMist
{
    /// <summary>Rozteč vzorků výšky v dlaždicích. Jemnější mřížka je jen dražší, ne hezčí.</summary>
    public const int CellTiles = 4;

    /// <summary>Nad touhle výškou už mlha není. Změřeno: medián souše je 0,54.</summary>
    public const float HighWater = 0.52f;

    /// <summary>Pod touhle výškou je mlha nejhustší.</summary>
    public const float LowWater = 0.44f;

    /// <summary>
    /// Nejvyšší krytí jedné skvrny. Přes patnáct procent přestane být vidět,
    /// co pod tím leží (s 0,34 v MonoGame bylo svítání světlejší než poledne).
    /// </summary>
    public const float MaxOpacity = 0.15f;

    /// <summary>Nad tímhle přiblížením je mlha v plné síle.</summary>
    public const float FullZoom = 2.0f;

    /// <summary>Pod tímhle přiblížením mlha zmizí úplně — z výšky by to byl závoj přes kontinent.</summary>
    public const float GoneZoom = 1.1f;

    /// <summary>Jak rychle se mlha převaluje (světové pixely za sekundu).</summary>
    public const float DriftSpeed = 6f;

    /// <summary>Kolik ok mřížky se ještě kreslí; nad tím se mlha vypne.</summary>
    public const int MaxCells = 1200;

    /// <summary>
    /// Jak hustá je mlha v danou denní dobu: vrcholí těsně před rozbřeskem,
    /// večer se vrací slaběji — rytmus skutečné radiační mlhy.
    /// </summary>
    public static float Density(double timeOfDay01)
    {
        float t = (float)(timeOfDay01 - Math.Floor(timeOfDay01));
        float dawn = Bump(t, center: 0.22f, width: 0.10f) * 0.8f;
        float evening = Bump(t, center: 0.84f, width: 0.07f) * 0.55f;
        return Math.Clamp(MathF.Max(dawn, evening), 0f, 1f);
    }

    /// <summary>
    /// Kolik z mlhy zbude při daném přiblížení (1 = plná, 0 = žádná) — plynule,
    /// aby mlha při odjezdu kamerou nezmizela skokem.
    /// </summary>
    public static float ZoomFade(float zoom)
    {
        if (zoom >= FullZoom)
        {
            return 1f;
        }

        if (zoom <= GoneZoom)
        {
            return 0f;
        }

        float t = (zoom - GoneZoom) / (FullZoom - GoneZoom);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Jak silná je mlha v místě o dané výšce (0 = nic, 1 = plná).</summary>
    public static float StrengthAt(float elevation)
    {
        if (elevation >= HighWater)
        {
            return 0f;
        }

        return Math.Clamp((HighWater - elevation) / (HighWater - LowWater), 0f, 1f);
    }

    /// <summary>Hladký hrbol se středem <paramref name="center"/> (přes půlnoc dokola).</summary>
    private static float Bump(float t, float center, float width)
    {
        float distance = MathF.Abs(t - center);
        distance = MathF.Min(distance, 1f - distance);
        if (distance >= width)
        {
            return 0f;
        }

        float x = 1f - distance / width;
        return x * x * (3f - 2f * x);
    }
}
