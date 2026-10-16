using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui;

/// <summary>
/// Překlad jedné věty kroniky do textu.
///
/// <para>Vlastní třída, protože stejnou větu potřebuje stránka (obrázek)
/// i obrazovka kroniky. Kdyby si ji každá skládala po svém, rozešel by se
/// obrázek s tím, co hráč před chvílí četl. Převod MonoGame
/// <c>CivDle.Capture.ChronicleText</c> pro Unity; MonoGame má do konce
/// převodu vlastní kopii.</para>
///
/// <para>Vrstva UI: jen překládá a formátuje, nic nepočítá.</para>
/// </summary>
public static class ChronicleText
{
    /// <summary>Věta se všemi doplněnými čísly a jménem éry.</summary>
    public static string Of(ChronicleLine line, Localization loc, GameContent content)
    {
        string era = line.EraIndex >= 0 && line.EraIndex < content.Eras.Count
            ? loc[content.Eras[line.EraIndex].NameKey]
            : string.Empty;

        return loc.Format(
            line.TextKey,
            CivDle.Core.Numbers.Format(line.Value),
            DurationFormat.Human(line.Seconds),
            era);
    }
}
