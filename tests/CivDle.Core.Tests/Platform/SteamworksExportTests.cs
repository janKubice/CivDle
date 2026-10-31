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
            ["rich-presence.vdf"] = SteamworksExport.RichPresenceLocalization(content),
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
        Assert.Equal("api_name,field,czech,english,german,polish,spanish", lines[0]);
        Assert.Equal(TestData.LoadRealContent().Achievements.Count * 2, lines.Length - 1);
    }

    [Fact]
    public void HiddenAchievementsAreSpoilers()
    {
        var content = TestData.LoadRealContent();
        string definitions = SteamworksExport.AchievementDefinitions(content);

        foreach (var achievement in content.Achievements.All)
        {
            string row = $"{PlatformCatalog.AchievementApiName(achievement.Id)},,Client,{(achievement.Hidden ? "true" : "false")},false,,0,0";
            Assert.Contains(row, definitions);
        }
    }

    [Fact]
    public void EveryPresenceStateHasATokenInEveryLanguage()
    {
        // Token, který Steam nezná, se u přátel neukáže vůbec — a vnořený token
        // světa nebo výzvy taky ne.
        var content = TestData.LoadRealContent();
        string vdf = SteamworksExport.RichPresenceLocalization(content);

        foreach (var (token, _) in RichPresence.Tokens)
        {
            Assert.Equal(SteamworksExport.Languages.Count, CountOf(vdf, $"\"{token}\""));
        }

        Assert.Equal(SteamworksExport.Languages.Count, CountOf(vdf, "\"#World_dune\""));
        Assert.Equal(SteamworksExport.Languages.Count, CountOf(vdf, "\"#Challenge_first_thousand\""));
        Assert.DoesNotContain("#World_home", vdf); // Domovina má vlastní stav (#City)
    }

    [Fact]
    public void ThePresenceFollowsWhatIsPlayed()
    {
        var content = TestData.LoadRealContent();
        var sim = new CivDle.Core.Sim.Simulation(content, new CivDle.Core.World.UniformTerrain(content.Biomes.IndexOf("grassland")));
        Assert.Equal(RichPresence.FoundingToken, RichPresence.Of(sim).Display); // ještě žádné sídlo

        var challenge = new CivDle.Core.Sim.Simulation(content, new CivDle.Core.World.UniformTerrain(content.Biomes.IndexOf("grassland")));
        challenge.StartScenario(0);
        var state = RichPresence.Of(challenge);
        Assert.Equal(RichPresence.ChallengeToken, state.Display);
        Assert.Equal(content.Scenarios[0].Id, state.Challenge);
        Assert.Contains(("challenge", content.Scenarios[0].Id), state.Keys());
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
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
