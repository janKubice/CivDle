using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Screens;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Geometrie grafů statistik (převod <c>LineChartTests</c> z MonoGame).
/// Testuje se to, co by na obrazovce bylo vidět jako nesmysl: osa Y začíná
/// na nule, konstantní řada nedělí nulou, body zůstávají v rámečku a větší
/// hodnota leží výš. Kreslení se netestuje, jen matematika za ním.
/// </summary>
public sealed class StatsChartsTests
{
    private const float Left = 100, Top = 50, Width = 200, Height = 100;

    [Fact]
    public void TheAxisAlwaysStartsAtZero()
    {
        // Kdyby se osa přizpůsobovala minimu, vypadala by řada 1000→1010 jako raketový růst.
        var (min, max) = StatsCharts.RangeOf(new double[] { 1000, 1005, 1010 });
        Assert.Equal(0, min);
        Assert.Equal(1010, max);
    }

    [Fact]
    public void FlatAndEmptySeriesHaveAUsableRange()
    {
        Assert.True(StatsCharts.RangeOf(new double[] { 0, 0, 0 }).Max > 0);
        Assert.True(StatsCharts.RangeOf(Array.Empty<double>()).Max > 0);
    }

    [Fact]
    public void PointsSpanTheFrameAndBiggerValuesSitHigher()
    {
        var values = new double[] { 0, 5, 10, 3, 7 };
        var (min, max) = StatsCharts.RangeOf(values);
        for (int i = 0; i < values.Length; i++)
        {
            var point = StatsCharts.PointAt(values, i, Left, Top, Width, Height, min, max);
            Assert.InRange(point.X, Left, Left + Width);
            Assert.InRange(point.Y, Top, Top + Height);
        }

        Assert.Equal(Left, StatsCharts.PointAt(values, 0, Left, Top, Width, Height, min, max).X, 3);
        Assert.Equal(Left + Width, StatsCharts.PointAt(values, values.Length - 1, Left, Top, Width, Height, min, max).X, 3);

        // Y roste dolů — větší hodnota musí mít MENŠÍ Y, jinak je graf vzhůru nohama.
        Assert.True(StatsCharts.PointAt(values, 2, Left, Top, Width, Height, min, max).Y
            < StatsCharts.PointAt(values, 1, Left, Top, Width, Height, min, max).Y);
    }

    [Fact]
    public void TheTrendComparesNowWithTheMiddleOfTheRecord()
    {
        Assert.False(StatsCharts.TryTrend(new double[] { 1, 2, 3 }, out _, out _), "z pár bodů se trend číst nedá");

        Assert.True(StatsCharts.TryTrend(new double[] { 10, 10, 100, 100, 200 }, out string up, out var upColor));
        Assert.Equal("^ 100%", up);
        Assert.Equal(UiPalette.Good, upColor);

        Assert.True(StatsCharts.TryTrend(new double[] { 10, 10, 100, 100, 50 }, out string down, out var downColor));
        Assert.Equal("v 50%", down);
        Assert.Equal(UiPalette.Bad, downColor);
    }

    [Fact]
    public void HappinessReadsAsAPercentage()
    {
        Assert.Equal("75 %", StatsCharts.Format("stats.happiness", 0.75));
    }
}
