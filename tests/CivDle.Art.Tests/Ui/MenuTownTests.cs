using CivDle.Core.Content;
using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>Živé město za menu (MonoGame <c>MenuBackground</c>).</summary>
public sealed class MenuTownTests
{
    [Fact]
    public void TheTownStartsWithAHouseAndGrows()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var town = new MenuTown(content, seed: 20260728, new Random(1));
        Assert.Equal(1, town.Simulation.Buildings.Length);

        for (int i = 0; i < 200; i++)
        {
            town.Update(MenuTown.PlaceIntervalSeconds);
        }

        Assert.True(town.Simulation.Buildings.Length > 10, $"město za menu má růst, má {town.Simulation.Buildings.Length} budov");
        Assert.True(town.Simulation.Buildings.Length <= MenuTown.MaxBuildings);
    }

    [Fact]
    public void StorageIsAlwaysFull()
    {
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        var town = new MenuTown(content, seed: 7, new Random(2));
        town.Update(0.1f);

        for (int i = 0; i < content.Resources.Count; i++)
        {
            Assert.Equal(town.Simulation.GetStorageCap(i), town.Simulation.GetResource(i), 3);
        }
    }
}
