using System.Globalization;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Přenesená kresba maluje <b>bit po bitu</b> totéž co MonoGame verze
/// (docs/unity/04-roadmapa.md, F1 — „výstup malířů je stejný").
///
/// <para>Reference <c>Fixtures/monogame-sprites.tsv</c> vznikla z MonoGame hry
/// přepínačem <c>--dump-sprites</c>: id, rozměr, otisk pixelů, „leží na zemi",
/// počet oken. Tenhle test postaví <see cref="SpriteCatalog"/> nad stejnými daty
/// (Domovina + obsah všech kolonií + ikony planet) a porovná.</para>
///
/// <para>Až se ve fázi F4b kresba záměrně zlepší, reference se nahradí novou
/// schválenou sadou — do té doby je každý rozdíl chyba převodu.</para>
/// </summary>
public sealed class SpriteParityTests
{
    private static readonly string DataDirectory = Path.Combine(AppContext.BaseDirectory, "data");

    [Fact]
    public void EverySpriteMatchesTheMonoGameReference()
    {
        var reference = LoadReference();
        var catalog = BuildCatalog();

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
            $"{mismatches.Count} spritů se liší od MonoGame verze:\n" + string.Join("\n", mismatches.Take(40)));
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

    private static Dictionary<string, string> LoadReference()
    {
        var reference = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "monogame-sprites.tsv")))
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
