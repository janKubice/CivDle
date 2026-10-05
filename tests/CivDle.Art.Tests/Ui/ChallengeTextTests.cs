using CivDle.Core.Content;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// (Test popisů pravidel výzev zůstal v CivDle.Ui.Tests — patří k obrazovce Výzev.)
///
/// Texty výzev: pravidla a odměny musí být vidět před startem, ve všech
/// jazycích. Pravidlo bez popisu hráč pozná až tím, že mu půl hodiny nic
/// nejde; odměna bez jména není důvod výzvu hrát.
/// </summary>
public sealed class ChallengeTextTests
{
    [Fact]
    public void EveryChallenge_NamesItsRewardAndTheMasterRewardExists()
    {
        var content = LoadContent();
        var loc = new Localization(content.Languages, content.Languages[0].Id);

        foreach (var scenario in content.Scenarios.Scenarios)
        {
            string reward = ChallengeRewardNames.ForKey(content, loc, ChallengeRewards.KeyOf(scenario.Id));
            Assert.False(string.IsNullOrWhiteSpace(reward), $"výzva '{scenario.Id}' nemá odměnu");
            Assert.DoesNotContain("~", reward);
        }

        var all = content.Scenarios.Scenarios.Select(s => s.Id).ToList();
        string last = ChallengeRewardNames.Of(content, loc, all[^1], all);
        string master = ChallengeRewardNames.ForKey(
            content, loc, ChallengeRewards.KeyOf(ChallengeRewards.AllChallengesId));
        Assert.Contains(master, last); // poslední výzva odemkne i Síň výzev
    }

    private static GameContent LoadContent() =>
        new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
}
