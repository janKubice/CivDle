using CivDle.Core.Content;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Každá budova, surovina a typ zóny musí mít svůj sprite. Bez toho se na mapě
/// kreslí jen barevný čtvereček — hráč pak nepozná huť od bytovky.
///
/// <para>Kontroluje skutečně namalovaný <c>SpriteCatalog</c> proti obsahu —
/// chytí to přesně ten případ, který nastával: nová budova v JSON, na kterou
/// se zapomnělo nakreslit model.</para>
/// </summary>
public sealed class SpriteCoverageTests
{
    [Fact]
    public void EveryBuilding_HasItsOwnSprite()
    {
        var registered = RegisteredIds("building");
        var content = LoadContent();

        // Vzhled popsaný daty nakreslí LookPainter — i to je vlastní model.
        registered.UnionWith(content.Buildings.All.Where(b => b.Look is not null).Select(b => b.Id));

        var missing = content.Buildings.All
            .Where(b => !registered.Contains(b.Id))
            .Select(b => b.Id)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Budovy bez modelu (kreslí se jen čtvereček): {string.Join(", ", missing)}");
    }

    [Fact]
    public void EverySatellite_HasASprite()
    {
        // Družice bez spritu by na orbitální obrazovce prostě nebyla vidět —
        // a hráč by za ni přitom zaplatil pozdní ekonomiku.
        var registered = RegisteredIds("orbit");
        var content = LoadContent();

        var missing = content.Orbit.Satellites
            .Where(s => !registered.Contains(s.Id))
            .Select(s => s.Id)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Družice bez spritu (na dráze by nebyly vidět): {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryBuildStage_HasASprite()
    {
        // Fáze odkazuje sprite jménem. Překlep by znamenal div, který se
        // desítky minut kreslí jako prázdný obrys — a to nikdo nespojí s daty.
        var content = LoadContent();
        var registered = AllRegisteredIds();

        // Vzhled z dat registruje „building.<id>" — i na ten smí fáze ukázat.
        registered.UnionWith(content.Buildings.All.Where(b => b.Look is not null).Select(b => $"building.{b.Id}"));

        var missing = content.Buildings.All
            .SelectMany(b => b.Stages.Select(stage => (Building: b.Id, stage.Sprite)))
            .Where(pair => !registered.Contains(pair.Sprite))
            .Select(pair => $"{pair.Building} → {pair.Sprite}")
            .ToList();

        Assert.True(missing.Count == 0,
            $"Fáze stavby odkazují neexistující sprity: {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryAttacker_HasASprite()
    {
        // Neviditelný útočník je nefér: hráč by viděl, jak mu ubývají budovy,
        // a neměl by na co střílet.
        var registered = RegisteredIds("attacker");
        var content = LoadContent();

        var missing = content.Frontier.Attackers
            .Where(a => !registered.Contains(a.Id))
            .Select(a => a.Id)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Útočníci bez spritu (nebylo by je vidět): {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryAnomalyKind_HasItsOwnSprite()
    {
        // Jedna společná značka pro všechny druhy říkala jen „něco tu je".
        // Hráč se přitom rozhoduje, kam poslat výpravu — a to je rozhodnutí
        // mezi zasypanou ruinou a spadlým meteoritem. Nový druh v datech bez
        // vlastní kresby spadne zpátky na obecný kosočtverec a ten rozdíl
        // zase zmizí, aniž by se cokoli pokazilo nahlas.
        var registered = RegisteredIds("poi");
        var content = LoadContent();

        var missing = content.PointsOfInterest.Kinds
            .Where(k => !registered.Contains(k.Id))
            .Select(k => k.Id)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Anomálie bez vlastní značky (na mapě splynou): {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryRoadVehicle_HasItsOwnSprite()
    {
        // Doprava se odehrává přímo v hráčově městě, takže na ni kouká pořád —
        // a právě po ní je poznat, v jaké je éře. Vozidlo bez kresby spadne
        // zpátky na vyplněný obdélníček a volský povoz se od vznášedla liší
        // jen odstínem.
        var registered = RegisteredIds("vehicle");
        var content = LoadContent();

        var missing = content.Vehicles
            .Where(v => !registered.Contains(v.Id))
            .Select(v => v.Id)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Vozidla bez kresby (zůstane po nich obdélníček): {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryResource_HasAnIcon()
    {
        var registered = RegisteredIds("icon");
        var content = LoadContent();

        var missing = content.Resources.All
            .Where(r => !registered.Contains(r.Id))
            .Select(r => r.Id)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Suroviny bez ikony (v HUD zůstane barevný čtvereček): {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryDecorationSpriteExists()
    {
        // Dekorace se spritem, který v knihovně není, tiše spadne zpátky na
        // barevný čtvereček. To je ta nejhorší varianta chyby: nic nespadne,
        // jen je v lese místo stromu zelená tečka — a nikdo to nespojí
        // s překlepem v datech.
        var registered = AllRegisteredIds();
        var content = LoadContent();

        var missing = content.Decorations
            .Where(d => d.HasSprite && !registered.Contains(d.Sprite!))
            .Select(d => $"{d.Id} → {d.Sprite}")
            .ToList();

        Assert.True(missing.Count == 0,
            $"Dekorace odkazují neexistující sprity: {string.Join(", ", missing)}");
    }

    [Fact]
    public void EveryDistrictPropSpriteExists()
    {
        // Čtvrť s překlepem ve spritu by po zemi tiše nerozsypala nic a její
        // ulice by vypadala jako každá jiná — tedy přesně ten stav, kvůli
        // kterému drobnosti vznikly.
        var registered = AllRegisteredIds();
        var content = LoadContent();

        var missing = content.Districts.Types.All
            .Where(d => d.HasProps && !registered.Contains(d.Prop!))
            .Select(d => $"{d.Id} → {d.Prop}")
            .ToList();

        Assert.True(missing.Count == 0,
            $"Čtvrti odkazují neexistující sprity: {string.Join(", ", missing)}");
    }

    /// <summary>
    /// Všechna ID skutečně namalovaného katalogu i s předponou — fáze se
    /// odkazují celým jménem.
    ///
    /// <para>V MonoGame verzi se knihovna bez grafického zařízení postavit
    /// nedala a test četl ID ze zdrojáku. <see cref="SpriteCatalog"/> grafiku
    /// nepotřebuje, takže se ptá rovnou hotového katalogu — chytí i sprite,
    /// který je zaregistrovaný, ale jeho malíř spadne.</para>
    /// </summary>
    private static HashSet<string> AllRegisteredIds()
    {
        var content = LoadContent();
        return new SpriteCatalog(content.Fauna, content.Buildings.All).Ids.ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>ID spritů v katalogu pro daný prefix (bez prefixu a tečky).</summary>
    private static HashSet<string> RegisteredIds(string prefix) =>
        AllRegisteredIds()
            .Where(id => id.StartsWith(prefix + ".", StringComparison.Ordinal))
            .Select(id => id[(prefix.Length + 1)..])
            .ToHashSet(StringComparer.Ordinal);

    private static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
}
