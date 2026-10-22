using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Stránka kroniky jako obrázek (F7): půdorys se ořízne na zástavbu
/// s okrajem a zvětší celočíselně, aby rovné ulice zůstaly rovné.
/// </summary>
public sealed class ChroniclePageLayoutTests
{
    [Fact]
    public void ThePlanIsCroppedToTheCityWithAMargin()
    {
        var cells = new byte[CityHistory.CellBytes];
        cells[(100 * CityHistory.GridSize) + 120] = 1;
        cells[(110 * CityHistory.GridSize) + 140] = 2;

        Assert.True(ChroniclePageLayout.TryBounds(cells, out int x, out int y, out int width, out int height));
        Assert.Equal(120 - ChroniclePageLayout.PlanMargin, x);
        Assert.Equal(100 - ChroniclePageLayout.PlanMargin, y);
        Assert.Equal(20 + 1 + 2 * ChroniclePageLayout.PlanMargin, width);
        Assert.Equal(10 + 1 + 2 * ChroniclePageLayout.PlanMargin, height);
    }

    [Fact]
    public void AnEmptyHistoryHasNoPlanAndCornersDoNotOverflow()
    {
        Assert.False(ChroniclePageLayout.TryBounds(new byte[CityHistory.CellBytes], out _, out _, out _, out _));

        var corner = new byte[CityHistory.CellBytes];
        corner[0] = 1;
        Assert.True(ChroniclePageLayout.TryBounds(corner, out int x, out int y, out int width, out _));
        Assert.Equal((0, 0), (x, y));
        Assert.Equal(1 + ChroniclePageLayout.PlanMargin, width);
    }

    [Fact]
    public void TheScaleIsAWholeNumberThatFits()
    {
        int scale = ChroniclePageLayout.PlanScale(25, 14);

        Assert.True(scale >= 1);
        Assert.True(25 * scale <= ChroniclePageLayout.Width - 2 * ChroniclePageLayout.Padding);
        Assert.True(14 * scale <= ChroniclePageLayout.PlanHeight);
        Assert.Equal(1, ChroniclePageLayout.PlanScale(5000, 5000));
        Assert.True(ChroniclePageLayout.MaxLines >= 5);
    }
}
