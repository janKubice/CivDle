using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Cheaty na natáčení: sklady se samy dosypávají, guvernér jede naplno —
/// a v pauze (dt = 0) se nic nedosypává. Simulace se tím nemění ve stavu,
/// jen se dokola volají ladicí háky.
/// </summary>
public sealed class CheatModeTests
{
    [Fact]
    public void FullStoragesAndAFastGovernorStayOnWhileEnabled()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
        sim.SkipTutorial();
        sim.DebugEmptyStorages();
        var cheats = new CheatMode();
        Assert.False(cheats.Enabled);

        cheats.ToggleAll();
        Assert.True(cheats.Resources && cheats.Governor);
        cheats.Apply(sim, 0.016);

        int wood = content.Resources.IndexOf("wood");
        Assert.True(sim.GetResource(wood) > 0, "sklady se dosypaly hned v prvním snímku");
        Assert.True(sim.DebugBuildBoostActive, "guvernér jede zrychleně");

        cheats.Disable();
        Assert.False(cheats.Enabled);
    }
}
