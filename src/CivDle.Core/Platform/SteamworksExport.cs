using System.Text;
using CivDle.Core.Content;

namespace CivDle.Core.Platform;

/// <summary>
/// Podklady pro Steamworks vyrobené z dat hry: achievementy pro hromadný
/// import (definice + lokalizace), statistiky a žebříčky.
///
/// <para><b>Proč z dat a ne ručně:</b> Steamworks API jména jsou řetězce, které
/// překladač nezkontroluje. Ručně psané CSV se od dat dřív nebo později rozejde
/// a výsledek je achievement, který se tiše nikdy neodemkne. Takhle je zdroj
/// jen jeden a test (<c>SteamworksExportTests</c>) hlídá, že commitnuté
/// soubory odpovídají datům.</para>
///
/// <para>Formát CSV je ten, který Steamworks přijme přetažením na stránce
/// achievementů (<c>&lt;appid&gt;-achievements-definitions.csv</c>
/// a <c>-localization.csv</c>): jazykové sloupce se jmenují jako jazyky Steamu.</para>
/// </summary>
public static class SteamworksExport
{
    /// <summary>
    /// Jazyk hry → jméno jazyka ve Steamworks (sloupec lokalizačního CSV).
    /// Abecedně podle Steamu — stejně jako šablona, kterou Steamworks exportuje.
    /// </summary>
    public static IReadOnlyList<(string Game, string Steam)> Languages { get; } = new[]
    {
        ("cs", "czech"), ("en", "english"), ("de", "german"), ("pl", "polish"), ("es", "spanish"),
    };

    /// <summary>
    /// Definice achievementů: API jméno, spoiler (= skrytý ve hře), bez sad
    /// a bez ukazatele postupu (prázdná statistika, meze 0 a 0 jako v šabloně
    /// Steamworks). Oprávnění <c>Client</c> — odemyká je hra sama.
    /// </summary>
    public static string AchievementDefinitions(GameContent content)
    {
        var csv = new StringBuilder();
        csv.Append("api_name,setid,permission,spoiler,archived,progress_stat_name,progress_stat_min,progress_stat_max\n");
        foreach (var achievement in content.Achievements.All)
        {
            csv.Append(PlatformCatalog.AchievementApiName(achievement.Id)).Append(",,Client,")
                .Append(achievement.Hidden ? "true" : "false").Append(",false,,0,0\n");
        }

        return csv.ToString();
    }

    /// <summary>Jména a popisy achievementů ve všech jazycích hry (dva řádky na achievement).</summary>
    public static string AchievementLocalization(GameContent content)
    {
        var csv = new StringBuilder("api_name,field");
        foreach (var (_, steam) in Languages)
        {
            csv.Append(',').Append(steam);
        }

        csv.Append('\n');
        foreach (var achievement in content.Achievements.All)
        {
            string api = PlatformCatalog.AchievementApiName(achievement.Id);
            Row(csv, content, api, "name", achievement.NameKey);
            Row(csv, content, api, "description", achievement.NameKey + ".desc");
        }

        return csv.ToString();
    }

    /// <summary>Statistiky k zadání ve Steamworks (Stats): jméno, typ, výchozí hodnota.</summary>
    public static string Stats()
    {
        var csv = new StringBuilder("api_name,type,default\n");
        foreach (var (api, isFloat) in PlatformCatalog.Stats)
        {
            csv.Append(api).Append(isFloat ? ",FLOAT,1\n" : ",INT,0\n");
        }

        return csv.ToString();
    }

    /// <summary>
    /// Žebříčky — pro přehled: hra je zakládá sama (<c>FindOrCreateLeaderboard</c>
    /// s řazením a zobrazením odtud), ručně se zadávat nemusí.
    /// </summary>
    public static string Leaderboards(GameContent content)
    {
        var csv = new StringBuilder("api_name,sort,display,scale,name_en,name_cs\n");
        var english = Find(content, "en");
        var czech = Find(content, "cs");
        foreach (var board in PlatformCatalog.Leaderboards.Concat(PlatformCatalog.ChallengeBoards(content.Scenarios)))
        {
            csv.Append(board.Id).Append(',')
                .Append(board.Ascending ? "Ascending" : "Descending").Append(',')
                .Append(board.IsTime ? "TimeMilliseconds" : "Numeric").Append(',')
                .Append(board.Scale).Append(',')
                .Append(Field(english.Strings.GetValueOrDefault(board.LabelKey) ?? board.LabelKey)).Append(',')
                .Append(Field(czech.Strings.GetValueOrDefault(board.LabelKey) ?? board.LabelKey)).Append('\n');
        }

        return csv.ToString();
    }

    /// <summary>
    /// Lokalizace Rich Presence (Steamworks → Community → Rich Presence) pro
    /// všechny jazyky v jednom souboru: tokeny stavů z <c>presence.*</c> a vnořené
    /// tokeny jmen světů (<c>#World_&lt;id&gt;</c>) a výzev (<c>#Challenge_&lt;id&gt;</c>).
    /// </summary>
    public static string RichPresenceLocalization(GameContent home)
    {
        var tokens = new List<(string Token, string Key)>(RichPresence.Tokens);
        foreach (var world in home.Galaxy.Worlds)
        {
            if (world.Id != WorldScope.HomeId)
            {
                tokens.Add(("#World_" + world.Id, "world." + world.Id));
            }
        }

        for (int i = 0; i < home.Scenarios.Count; i++)
        {
            tokens.Add(("#Challenge_" + home.Scenarios[i].Id, "scenario." + home.Scenarios[i].Id));
        }

        var vdf = new StringBuilder("\"lang\"\n{\n");
        foreach (var (game, steam) in Languages)
        {
            var language = Find(home, game);
            vdf.Append("\t\"").Append(steam).Append("\"\n\t{\n\t\t\"tokens\"\n\t\t{\n");
            foreach (var (token, key) in tokens)
            {
                if (!language.Strings.TryGetValue(key, out string? text) || text.Length == 0)
                {
                    throw new InvalidOperationException($"Rich Presence: chybí text '{key}' v jazyce {game}.");
                }

                vdf.Append("\t\t\t\"").Append(token).Append("\"\t\"").Append(Vdf(text)).Append("\"\n");
            }

            vdf.Append("\t\t}\n\t}\n");
        }

        vdf.Append("}\n");
        return vdf.ToString();
    }

    /// <summary>Řetězec VDF: zpětné lomítko a uvozovky se escapují.</summary>
    private static string Vdf(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static void Row(StringBuilder csv, GameContent content, string api, string field, string key)
    {
        csv.Append(api).Append(',').Append(field);
        foreach (var (game, _) in Languages)
        {
            var language = Find(content, game);
            string text = language.Strings.TryGetValue(key, out string? value) ? value : string.Empty;
            if (text.Length == 0)
            {
                throw new InvalidOperationException($"Achievement {api}: chybí text '{key}' v jazyce {game}.");
            }

            csv.Append(',').Append(Field(text));
        }

        csv.Append('\n');
    }

    private static LanguageDef Find(GameContent content, string id) =>
        content.Languages.All.FirstOrDefault(l => l.Id == id)
        ?? throw new InvalidOperationException($"Jazyk '{id}' ve hře není.");

    /// <summary>Pole CSV: v uvozovkách, když obsahuje čárku, uvozovku nebo konec řádku.</summary>
    private static string Field(string text) =>
        text.IndexOfAny(new[] { ',', '"', '\n', '\r' }) < 0 ? text : "\"" + text.Replace("\"", "\"\"") + "\"";
}
