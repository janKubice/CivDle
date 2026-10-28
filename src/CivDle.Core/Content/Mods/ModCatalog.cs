using System.Text.Json;

namespace CivDle.Core.Content.Mods;

/// <summary>
/// Jeden mod: složka s <c>mod.json</c> a datovými soubory, které přebíjejí
/// nebo doplňují základní hru.
/// </summary>
/// <param name="Id">Stabilní ID (podle něj se mod pozná v savu i v seznamu).</param>
/// <param name="Name">Jméno pro hráče.</param>
/// <param name="Version">Verze, jak ji uvádí autor.</param>
/// <param name="Directory">Složka s datovými soubory modu.</param>
public sealed record ModPackage(string Id, string Name, string Version, string Directory);

/// <summary>
/// Najde mody ve složce <c>mods/</c> vedle hry a odebrané z Workshopu.
///
/// <para>Proč to ve hře je: obsah je celý v JSON, ale bez tohohle kroku by ho
/// musel modder přepisovat přímo v <c>data/</c> — což znamená, že mu každá
/// aktualizace hry změny přemaže a dva mody se nikdy nedají použít naráz.
/// Vlastní složka obojí řeší.</para>
///
/// <para>Pořadí uplatnění je deterministické a pozdější přebíjí: napřed mody
/// z Workshopu (podle složky), pak ze složky <c>mods/</c> (podle jména) —
/// hráčova vlastní složka má poslední slovo. Mod se stejným ID ve složce
/// <c>mods/</c> nahradí ten z Workshopu (autor, který svůj mod odebírá, hraje
/// se svou pracovní kopií).</para>
/// </summary>
public static class ModCatalog
{
    private const string ManifestName = "mod.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Popis modu tak, jak leží v <c>mod.json</c>.</summary>
    private sealed record ManifestDto(string? Id, string? Name, string? Version, bool? Enabled);

    /// <summary>
    /// Projde složky a vrátí zapnuté mody v pořadí uplatnění. Chybějící
    /// složka není chyba — naprostá většina hráčů žádný mod nemá.
    /// </summary>
    /// <param name="modsDirectory">Složka <c>mods/</c>; každá její podsložka s <c>mod.json</c> je mod.</param>
    /// <param name="workshopMods">
    /// Složky odebraných položek Workshopu — každá je <b>sama</b> modem (Steam do
    /// ní stáhne nahranou složku modu). Položka, která se ještě stahuje (bez
    /// <c>mod.json</c>), se přeskočí.
    /// </param>
    public static IReadOnlyList<ModPackage> Discover(string modsDirectory, IReadOnlyList<string>? workshopMods = null)
    {
        var local = new List<ModPackage>();
        if (Directory.Exists(modsDirectory))
        {
            foreach (string directory in Directory.GetDirectories(modsDirectory).OrderBy(d => d, StringComparer.Ordinal))
            {
                if (Read(directory) is { } mod)
                {
                    if (local.Any(m => m.Id == mod.Id))
                    {
                        throw new ContentLoadException(Path.Combine(directory, ManifestName), $"Mod s ID '{mod.Id}' už je načtený z jiné složky.");
                    }

                    local.Add(mod);
                }
            }
        }

        if (workshopMods is null || workshopMods.Count == 0)
        {
            return local;
        }

        var mods = new List<ModPackage>();
        foreach (string directory in workshopMods.OrderBy(d => d, StringComparer.Ordinal))
        {
            if (Directory.Exists(directory) && Read(directory) is { } mod
                && !local.Any(m => m.Id == mod.Id) && !mods.Any(m => m.Id == mod.Id))
            {
                mods.Add(mod);
            }
        }

        mods.AddRange(local);
        return mods;
    }

    /// <summary>Mod ve složce, nebo <c>null</c>, když tam není nebo je vypnutý.</summary>
    private static ModPackage? Read(string directory)
    {
        string manifestPath = Path.Combine(directory, ManifestName);
        if (!File.Exists(manifestPath))
        {
            return null; // složka bez manifestu není mod (třeba zapomenutý zip)
        }

        ManifestDto? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ManifestDto>(File.ReadAllText(manifestPath), Options);
        }
        catch (JsonException ex)
        {
            throw new ContentLoadException(manifestPath, $"Neplatný JSON v popisu modu: {ex.Message}");
        }

        if (manifest is null || string.IsNullOrWhiteSpace(manifest.Id))
        {
            throw new ContentLoadException(manifestPath, "Mod nemá vyplněné 'id'.");
        }

        if (manifest.Enabled == false)
        {
            return null; // hráč si ho vypnul, ale nechal ve složce
        }

        string id = manifest.Id.Trim();
        return new ModPackage(
            id,
            string.IsNullOrWhiteSpace(manifest.Name) ? id : manifest.Name.Trim(),
            string.IsNullOrWhiteSpace(manifest.Version) ? "1.0" : manifest.Version.Trim(),
            directory);
    }
}
