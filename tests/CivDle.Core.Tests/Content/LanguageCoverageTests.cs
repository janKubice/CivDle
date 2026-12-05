using CivDle.Core.Tests.Support;
using Xunit;

namespace CivDle.Core.Tests.Content;

/// <summary>
/// Jazyky ve skutečných datech. Hlídá se to, co by hráč poznal až ve hře:
/// základní jazyk musí být úplný, ostatní smí být rozpracované — a žádný
/// nesmí obsahovat prázdný řetězec, protože ten se v UI projeví jako díra.
/// </summary>
public class LanguageCoverageTests
{
    [Fact]
    public void TheGameOffersMoreThanTwoLanguages()
    {
        Assert.True(TestData.LoadRealContent().Languages.Count >= 4);
    }

    [Fact]
    public void TheBaseLanguageIsComplete()
    {
        // Základní jazyk je záchranná síť všech ostatních — v něm díra být nesmí.
        var content = TestData.LoadRealContent();

        Assert.True(content.Languages[0].IsComplete);
    }

    [Fact]
    public void EveryShippedLanguageIsFullyTranslated()
    {
        // Částečný překlad hra unese (doplní se ze základního jazyka), ale to je
        // pojistka pro rozpracovaný jazyk — ne stav, ve kterém se hra vydává.
        // Půl obrazovky česky a půl anglicky vypadá jako chyba, protože to chyba je.
        var content = TestData.LoadRealContent();

        foreach (var language in content.Languages.All)
        {
            Assert.True(
                language.IsComplete,
                $"Jazyk '{language.Id}' je přeložený jen z {language.Coverage:P0} — dopřelož ho, "
                + "nebo ho z data/lang vyřaď.");
        }
    }

    [Fact]
    public void EveryAnimalOfEveryWorldHasANameInEveryLanguage()
    {
        // Muzeum světů jmenuje viděnou zvěř (fauna.<id>). Jména chyběla skoro
        // všem druhům a hráč viděl „~fauna.rabbit~".
        var home = TestData.LoadRealContent();
        var galaxy = new CivDle.Core.Content.GalaxyContent(
            TestData.RealDataDirectory, System.Array.Empty<CivDle.Core.Content.Mods.ModPackage>(), home);
        var worlds = new[] { home }.Concat(galaxy.Catalog.Colonies.Select(world => galaxy.For(world.Id)));
        foreach (var world in worlds)
        {
            foreach (var species in world.Fauna)
            {
                foreach (var language in home.Languages.All)
                {
                    Assert.True(
                        language.Strings.ContainsKey($"fauna.{species.Id}"),
                        $"Zvíře '{species.Id}' ({world.World.Id}) nemá jméno v jazyce '{language.Id}'.");
                }
            }
        }
    }

    [Fact]
    public void EveryNamedThingOfEveryWorldHasANameInEveryLanguage()
    {
        // Totéž co u zvěře pro všechno, co UI jmenuje: budovy, suroviny, výzkum,
        // úkoly a hvězdy, události, počasí, biomy, vylepšení Vzestupu… na každém
        // světě. Chybějící jméno se ukáže jako „~building.xyz~".
        var home = TestData.LoadRealContent();
        var galaxy = new CivDle.Core.Content.GalaxyContent(
            TestData.RealDataDirectory, System.Array.Empty<CivDle.Core.Content.Mods.ModPackage>(), home);
        var worlds = new[] { home }.Concat(galaxy.Catalog.Colonies.Select(world => galaxy.For(world.Id)));
        var missing = new List<string>();
        foreach (var world in worlds)
        {
            var keys = world.Buildings.All.Select(d => d.NameKey)
                .Concat(world.Resources.All.Select(d => d.NameKey))
                .Concat(world.Techs.All.Select(d => d.NameKey))
                .Concat(world.Quests.All.Select(d => d.NameKey))
                .Concat(world.Events.All.Select(d => d.NameKey))
                .Concat(world.Weather.All.Select(d => d.NameKey))
                .Concat(world.Biomes.All.Select(d => d.NameKey))
                .Concat(world.PrestigeUpgrades.All.Select(d => d.NameKey))
                .Concat(world.Achievements.All.Select(d => d.NameKey))
                .Concat(world.Terraform.All.Select(d => d.NameKey))
                .Concat(world.Eras.All.Select(d => d.NameKey))
                .Concat(world.AscensionTiers.All.Select(d => d.NameKey))
                .Distinct();
            foreach (string key in keys)
            {
                foreach (var language in home.Languages.All)
                {
                    if (!language.Strings.ContainsKey(key))
                    {
                        missing.Add($"{world.World.Id}/{language.Id}: {key}");
                    }
                }
            }
        }

        Assert.True(missing.Count == 0, "Chybí jména: " + string.Join(", ", missing.Take(40)));
    }

    [Fact]
    public void EveryLanguageCanAnswerEveryKey()
    {
        // Po doplnění ze základního jazyka musí mít každý jazyk všechny klíče,
        // jinak by hra místo textu ukázala ~klíč~.
        var content = TestData.LoadRealContent();
        var reference = content.Languages[0];

        foreach (var language in content.Languages.All)
        {
            foreach (string key in reference.Strings.Keys)
            {
                Assert.True(
                    language.Strings.ContainsKey(key),
                    $"Jazyk '{language.Id}' neumí odpovědět na '{key}'.");
            }
        }
    }

    [Fact]
    public void NoLanguageHasEmptyText()
    {
        var content = TestData.LoadRealContent();

        foreach (var language in content.Languages.All)
        {
            foreach (var pair in language.Strings)
            {
                Assert.False(
                    string.IsNullOrWhiteSpace(pair.Value),
                    $"Jazyk '{language.Id}': klíč '{pair.Key}' je prázdný.");
            }
        }
    }

    [Fact]
    public void PartialLanguagesReportHowFarTheyGot()
    {
        // Menu z pokrytí píše procento, ať hráč ví, do čeho jde.
        var content = TestData.LoadRealContent();

        foreach (var language in content.Languages.All)
        {
            Assert.InRange(language.Coverage, 0.0, 1.0);
        }
    }

    [Fact]
    public void EveryLanguageNamesItselfInItsOwnTongue()
    {
        // „German" v seznamu je k ničemu tomu, kdo hledá „Deutsch".
        var content = TestData.LoadRealContent();

        Assert.All(content.Languages.All, l => Assert.False(string.IsNullOrWhiteSpace(l.NativeName)));
        Assert.Equal(
            content.Languages.Count,
            content.Languages.All.Select(l => l.NativeName).Distinct().Count());
    }

    [Fact]
    public void TranslationsKeepThePlaceholders()
    {
        // Chybějící {0} v překladu znamená, že hráč místo čísla nedostane nic —
        // a nikdo si toho nevšimne, dokud si daný jazyk nezapne.
        var content = TestData.LoadRealContent();
        var reference = content.Languages[0];

        foreach (var language in content.Languages.All.Skip(1))
        {
            foreach (var pair in reference.Strings)
            {
                for (int slot = 0; slot < 4; slot++)
                {
                    string placeholder = "{" + slot + "}";
                    if (!pair.Value.Contains(placeholder, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    Assert.True(
                        language.Strings[pair.Key].Contains(placeholder, StringComparison.Ordinal),
                        $"Jazyk '{language.Id}': '{pair.Key}' přišel o {placeholder}.");
                }
            }
        }
    }
}
