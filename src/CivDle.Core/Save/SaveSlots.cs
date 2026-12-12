using System.Text.Json;

namespace CivDle.Core.Save;

/// <summary>
/// Popisek uloženého slotu: co ukázat ve výběru slotu, aniž by se muselo
/// načíst celé město (to u velké hry trvá sekundy).
/// </summary>
/// <param name="CityName">Jméno největšího sídla.</param>
/// <param name="Population">Obyvatelé.</param>
/// <param name="PlaySeconds">Odehraný herní čas v sekundách.</param>
/// <param name="WorldId">Svět, na kterém hráč skončil (Domovina, kolonie).</param>
/// <param name="SavedAtUtc">Kdy se slot naposledy uložil.</param>
public sealed record SaveSlotInfo(string CityName, double Population, double PlaySeconds, string WorldId, DateTime SavedAtUtc);

/// <summary>
/// Tři sloty uložených her. Hráč dřív měl jediný: „Nová hra" bez varování
/// začala od nuly a první autosave rozehrané město přepsal. Teď si hráč
/// vybere slot a obsazený se přepíše až po potvrzení (UI).
///
/// <para>Slot 1 je původní <c>save.civdle</c>, takže stávající hry se po
/// aktualizaci najdou samy; sloty 2 a 3 leží vedle. Ke každému slotu se při
/// uložení zapíše malý popisek (<c>.info.json</c>) pro výběr slotu.</para>
/// </summary>
public sealed class SaveSlots
{
    /// <summary>Kolik slotů hra nabízí.</summary>
    public const int Count = 3;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly SaveStore[] _stores;

    /// <param name="mainSavePath">Cesta k hlavnímu savu (slot 1); další sloty leží ve stejné složce.</param>
    public SaveSlots(string mainSavePath)
    {
        var main = new SaveStore(mainSavePath);
        _stores = new[] { main, main.Sibling("save-2.civdle"), main.Sibling("save-3.civdle") };
    }

    /// <summary>Slot, do kterého se teď ukládá (0–2).</summary>
    public int ActiveIndex { get; private set; }

    /// <summary>Úložiště aktivního slotu.</summary>
    public SaveStore Active => _stores[ActiveIndex];

    /// <summary>Úložiště slotu.</summary>
    public SaveStore this[int index] => _stores[index];

    /// <summary>Je aspoň v jednom slotu uložená hra?</summary>
    public bool AnySave => _stores.Any(store => store.HasSave);

    /// <summary>Kolik slotů je obsazených.</summary>
    public int UsedCount => _stores.Count(store => store.HasSave);

    /// <summary>Přepne aktivní slot (mimo rozsah se ořízne).</summary>
    public void Select(int index) => ActiveIndex = Math.Clamp(index, 0, Count - 1);

    /// <summary>Slot s naposledy uloženou hrou; <c>-1</c> = žádný.</summary>
    public int MostRecent()
    {
        int best = -1;
        DateTime newest = DateTime.MinValue;
        for (int i = 0; i < Count; i++)
        {
            if (!_stores[i].HasSave)
            {
                continue;
            }

            var time = File.GetLastWriteTimeUtc(_stores[i].FilePath);
            if (best < 0 || time > newest)
            {
                best = i;
                newest = time;
            }
        }

        return best;
    }

    /// <summary>
    /// Popisek slotu, nebo <c>null</c> u prázdného. Save bez popisku (starší
    /// verze hry) dostane aspoň čas uložení ze souboru.
    /// </summary>
    public SaveSlotInfo? Info(int index)
    {
        var store = _stores[index];
        if (!store.HasSave)
        {
            return null;
        }

        try
        {
            string path = InfoPath(store);
            if (File.Exists(path) && JsonSerializer.Deserialize<SaveSlotInfo>(File.ReadAllText(path), JsonOptions) is { } info)
            {
                return info;
            }
        }
        catch (JsonException)
        {
            // Poškozený popisek nevadí - save je důležitější a popis se příště přepíše.
        }
        catch (IOException)
        {
        }

        return new SaveSlotInfo(string.Empty, 0, 0, string.Empty, File.GetLastWriteTimeUtc(store.FilePath));
    }

    /// <summary>Zapíše popisek aktivního slotu (po úspěšném uložení).</summary>
    public void WriteInfo(SaveSlotInfo info)
    {
        try
        {
            File.WriteAllText(InfoPath(Active), JsonSerializer.Serialize(info, JsonOptions));
        }
        catch (IOException)
        {
            // Popisek je pohodlí, ne data: když zápis selže, slot ukáže jen čas.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string InfoPath(SaveStore store) => store.FilePath + ".info.json";
}
