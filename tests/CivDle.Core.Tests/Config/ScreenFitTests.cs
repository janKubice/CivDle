using CivDle.Core.Config;
using Xunit;

namespace CivDle.Core.Tests.Config;

/// <summary>
/// Přizpůsobení rozhraní výšce okna.
///
/// <para>HUD je navržený na 1080 řádků. Na notebooku (1366×768) nebo v okně
/// 1280×720 se musí zmenšit, jinak se panely nevejdou vedle sebe a leží přes
/// sebe i přes lištu nástrojů — to hráč nahlásil jako „UI nesedí na
/// obrazovku".</para>
/// </summary>
public class ScreenFitTests
{
    [Fact]
    public void AMonitorIsLeftAlone()
    {
        var settings = new GameSettings { UiScale = 1f };

        Assert.Equal(1f, settings.UiScaleFor(1080), 3);
        Assert.Equal(1f, settings.UiScaleFor(1440), 3);
        Assert.Equal(1f, settings.UiScaleFor(2160), 3);
    }

    [Fact]
    public void AWindowedFullHdMonitorIsLeftAlone()
    {
        // Okno na monitoru 1080 má kvůli rámečku a liště Windows kolem 1017–1050 řádků.
        Assert.Equal(1f, GameSettings.ScreenFit(1017), 3);
    }

    [Theory]
    [InlineData(720)]
    [InlineData(768)]
    [InlineData(800)]
    [InlineData(900)]
    public void ASmallWindowGetsASmallerUiNeverABiggerOne(int height)
    {
        float fit = GameSettings.ScreenFit(height);

        Assert.True(fit < 1f);
        Assert.True(fit >= GameSettings.MinScreenFit);
    }

    [Fact]
    public void TheUiShrinksWithTheWindowUpToTheReadableMinimum()
    {
        Assert.True(GameSettings.ScreenFit(768) < GameSettings.ScreenFit(900));
        Assert.Equal(GameSettings.MinScreenFit, GameSettings.ScreenFit(720), 3);
        Assert.Equal(GameSettings.MinScreenFit, GameSettings.ScreenFit(480), 3);
    }

    [Fact]
    public void ThePlayersOwnSettingStillCounts()
    {
        // Kdo chce větší písmo, zvětší si UI v Nastavení — násobí se, nepřebíjí.
        var small = new GameSettings { UiScale = GameSettings.MinUiScale };
        var large = new GameSettings { UiScale = GameSettings.MaxUiScale };

        Assert.True(small.UiScaleFor(768) < large.UiScaleFor(768));
        Assert.True(large.UiScaleFor(768) > 1f);
    }
}
