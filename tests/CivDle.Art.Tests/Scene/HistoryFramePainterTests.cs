using CivDle.Art.Scene;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Snímek časosběru: výřez drží celé město, buňka je domek ve své barvě
/// (střecha tmavší), silnice zůstane plochá, prázdno je průhledné
/// a novostavba na snímek zazáří.
/// </summary>
public sealed class HistoryFramePainterTests
{
    private static readonly RgbColor House = new(200, 120, 80);
    private static readonly RgbColor Road = new(110, 110, 110);

    [Fact]
    public void TheWindowFramesTheWholeCityWithAMargin()
    {
        var history = History((130, 128, House), (134, 131, House));
        var window = HistoryFramePainter.CityWindow(history, marginCells: 2)!.Value;

        Assert.Equal(new RectI(128, 126, 9, 8), window);
        Assert.Null(HistoryFramePainter.CityWindow(new CityHistory(4), 2));
        Assert.Equal((0, 0), HistoryFramePainter.TileOf(CityHistory.GridSize / 2, CityHistory.GridSize / 2));
    }

    [Fact]
    public void ACellIsAHouseARoadStaysFlatAndEmptyIsClear()
    {
        var history = History((10, 10, House), (11, 10, Road));
        var painter = new HistoryFramePainter(new RectI(10, 10, 3, 1), 8, new Rgba(Road.R, Road.G, Road.B));
        var pixels = new Rgba[painter.Width * painter.Height];
        painter.Paint(history, history.Count - 1, pixels);

        // Domek: dole tělo v barvě budovy, nahoře tmavší střecha.
        var body = pixels[5 * painter.Width + 3];
        var roof = pixels[1 * painter.Width + 3];
        Assert.Equal(House.R, body.R);
        Assert.True(roof.R < body.R, "střecha je tmavší než tělo");

        // Silnice: plochá, všude stejná barva uvnitř.
        Assert.Equal(pixels[3 * painter.Width + 11], pixels[5 * painter.Width + 12]);

        // Prázdná buňka je průhledná — pod ní je terén.
        Assert.Equal(0, pixels[4 * painter.Width + 20].A);
    }

    [Fact]
    public void ANewBuildingGlowsForOneFrame()
    {
        var history = new CityHistory(4);
        var empty = new byte[CityHistory.CellBytes];
        history.Add(new HistoryFrame(0, 0, 0, 0), empty);
        var cells = new byte[CityHistory.CellBytes];
        int color = history.PaletteIndexOf(House);
        cells[10 * CityHistory.GridSize + 10] = (byte)(color + 1);
        history.Add(new HistoryFrame(600, 10, 1, 0), cells);
        history.Add(new HistoryFrame(1200, 10, 1, 0), cells);

        var painter = new HistoryFramePainter(new RectI(10, 10, 1, 1), 8, new Rgba(1, 2, 3));
        var fresh = new Rgba[64];
        var settled = new Rgba[64];
        painter.Paint(history, 1, fresh);
        painter.Paint(history, 2, settled);

        int at = 5 * 8 + 3;
        Assert.True(fresh[at].R > settled[at].R, "novostavba je na svém prvním snímku světlejší");
    }

    private static CityHistory History(params (int X, int Y, RgbColor Color)[] buildings)
    {
        var history = new CityHistory(4);
        var cells = new byte[CityHistory.CellBytes];
        foreach (var (x, y, color) in buildings)
        {
            cells[y * CityHistory.GridSize + x] = (byte)(history.PaletteIndexOf(color) + 1);
        }

        history.Add(new HistoryFrame(0, 1, buildings.Length, 0), cells);
        return history;
    }
}
