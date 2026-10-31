using CivDle.Core.Platform;
using CivDle.Core.Tests.Support;
using Xunit;

namespace CivDle.Core.Tests.Platform;

/// <summary>
/// Podklady pro Steamworks v <c>docs/steam/generated/</c> odpovídají datům hry.
///
/// <para>Achievement, který je v datech, ale ne ve Steamworks (nebo s jiným API
/// jménem), se tiše nikdy neodemkne. Proto se podklady negenerují ručně: po
/// změně achievementů, statistik nebo žebříčků se obnoví příkazem
/// <c>STEAM_EXPORT=1 dotnet test --filter SteamworksExport</c> a tenhle test
/// pak hlídá, že nikdo nezapomněl.</para>
/// </summary>
public class SteamworksExportTests
{
    [Fact]
    public void TheSteamworksFilesMatchTheGame()
    {
        var content = TestData.LoadRealContent();
        var files = new Dictionary<string, string>
        {
            ["achievements-definitions.csv"] = SteamworksExport.AchievementDefinitions(content),
            ["achievements-localization.csv"] = SteamworksExport.AchievementLocalization(content),
            ["stats.csv"] = SteamworksExport.Stats(),
            ["leaderboards.csv"] = SteamworksExport.Leaderboards(content),
        };

        string folder = Path.Combine(RepositoryRoot(), "docs", "steam", "generated");
        bool write = Environment.GetEnvironmentVariable("STEAM_EXPORT") == "1";
        foreach (var (name, text) in files)
        {
            string path = Path.Combine(folder, name);
            if (write)
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(path, text);
                continue;
            }

            Assert.True(File.Exists(path), $"chybí {path} — spusť STEAM_EXPORT=1 dotnet test --filter SteamworksExport");
            string committed = File.ReadAllText(path).Replace("\r\n", "\n");
            Assert.True(committed == text, $"{name} neodpovídá datům — spusť STEAM_EXPORT=1 dotnet test --filter SteamworksExport");
        }
    }

    [Fact]
    public void EveryAchievementHasANameAndDescriptionInEveryLanguage()
    {
        // Lokalizace vyhodí výjimku, když text chybí — Steam by jinak ukázal
        // prázdné jméno, nebo API jméno místo jména.
        var csv = SteamworksExport.AchievementLocalization(TestData.LoadRealContent());

        string[] lines = csv.TrimEnd('\n').Split('\n');
        Assert.Equal("api_name,field,english,czech,german,polish,spanish", lines[0]);
        Assert.Equal(TestData.LoadRealContent().Achievements.Count * 2, lines.Length - 1);
    }

    [Fact]
    public void HiddenAchievementsAreSpoilers()
    {
        var content = TestData.LoadRealContent();
        string definitions = SteamworksExport.AchievementDefinitions(content);

        foreach (var achievement in content.Achievements.All)
        {
            string row = $"{PlatformCatalog.AchievementApiName(achievement.Id)},,Client,{(achievement.Hidden ? "true" : "false")},false,,,";
            Assert.Contains(row, definitions);
        }
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "CivDle.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Kořen repozitáře (CivDle.sln) nenalezen.");
    }
}
