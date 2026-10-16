using System.Globalization;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Kresba spritů se nemění potichu: každý sprite odpovídá schválené
/// referenci <c>Fixtures/sprites.tsv</c> — id, rozměr, otisk pixelů,
/// „leží na zemi", počet oken.
///
/// <para><b>Historie:</b> do F4b to byla shoda s MonoGame verzí bit po bitu
/// (reference z <c>--dump-sprites</c>). Ve fázi F4b (docs/unity/pixel-art.md)
/// se kresba záměrně zlepšila a reference je teď schválená nová sada.</para>
///
/// <para><b>Záměrná změna kresby:</b> přegenerovat referenci
/// (<c>UPDATE_SPRITE_REFERENCE=1 dotnet test --filter SpriteReferenceTests</c>),
/// prohlédnout náhled (<see cref="SpritePreview"/>) a změnu reference
/// commitnout s kresbou — v diffu je vidět, které sprity se změnily.</para>
/// </summary>
public sealed class SpriteReferenceTests
{
    private static readonly string DataDirectory = Path.Combine(AppContext.BaseDirectory, "data");

    [Fact]
    public void EverySpriteMatchesTheApprovedReference()
    {
        var catalog = BuildCatalog();
        if (Environment.GetEnvironmentVariable("UPDATE_SPRITE_REFERENCE") == "1")
        {
            WriteReference(catalog);
            return;
        }

        var reference = LoadReference();
        var mismatches = new List<string>();
        foreach (var (id, expected) in reference)
        {
            var image = catalog.Get(id);
            if (image is null)
            {
                mismatches.Add($"{id}: chybí");
                continue;
            }

            var actual = Describe(image);
            if (actual != expected)
            {
                mismatches.Add($"{id}: čekáno {expected}, je {actual}");
            }
        }

        foreach (string id in catalog.Ids.Where(id => !reference.ContainsKey(id)))
        {
            mismatches.Add($"{id}: navíc proti referenci");
        }

        Assert.True(mismatches.Count == 0,
            $"{mismatches.Count} spritů se liší od schválené reference (záměrná změna? UPDATE_SPRITE_REFERENCE=1):\n"
            + string.Join("\n", mismatches.Take(40)));
    }

    [Fact]
    public void TheReferenceCoversTheWholeLibrary()
    {
        // Pojistka proti tomu, aby test procházel naprázdno (rozbitá cesta, prázdný soubor).
        Assert.True(LoadReference().Count > 400);
    }

    private static SpriteCatalog BuildCatalog()
    {
        var home = new ContentLoader().LoadFrom(DataDirectory);
        var galaxy = new GalaxyContent(DataDirectory, Array.Empty<ModPackage>(), home);
        var catalog = new SpriteCatalog(home.Fauna, home.Buildings.All);
        foreach (var world in home.Galaxy.Colonies)
        {
            catalog.EnsureContent(galaxy.For(world.Id));
        }

        catalog.EnsurePlanets(galaxy.Catalog);
        return catalog;
    }

    private static string Describe(SpriteImage image) => string.Create(
        CultureInfo.InvariantCulture,
        $"{image.Width}x{image.Height}\t{image.Fingerprint():x16}\t{(image.IsFlat ? 1 : 0)}\t{image.Windows.Count}");

    /// <summary>Zapíše referenci do zdrojové složky testů (ne do výstupu buildu).</summary>
    private static void WriteReference(SpriteCatalog catalog)
    {
        string source = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Fixtures", "sprites.tsv"));
        var lines = catalog.Ids.OrderBy(id => id, StringComparer.Ordinal)
            .Select(id => $"{id}\t{Describe(catalog.Get(id)!)}");
        File.WriteAllLines(source, lines);
    }

    private static Dictionary<string, string> LoadReference()
    {
        var reference = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sprites.tsv")))
        {
            if (line.Length == 0)
            {
                continue;
            }

            int tab = line.IndexOf('\t');
            reference[line[..tab]] = line[(tab + 1)..];
        }

        return reference;
    }
}
