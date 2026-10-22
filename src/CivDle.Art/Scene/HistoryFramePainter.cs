using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Jeden snímek časosběru do pixelů (převod kreslení buněk z MonoGame
/// <c>HistoryPlayback</c>): zástavba, jak vypadala v dané chvíli, nad
/// terénem, který engine kreslí zvlášť.
///
/// <para>Buňka kroniky se kreslí jako <b>domek</b>, ne jako čtvereček:
/// stín, tělo, tmavší střecha, světlý hřeben. Silnice zůstává plochá
/// (pozná se jen podle barvy — kronika má na buňku jediný bajt), hrana
/// zástavby je tmavá linka a novostavba na snímek zazáří.</para>
///
/// <para>Maluje jen výřez mřížky (<see cref="Window"/>) — celé město, ne
/// celá mapa 256×256 buněk. Engine pole nahraje do textury; malování
/// nealokuje.</para>
/// </summary>
public sealed class HistoryFramePainter
{
    private readonly Rgba _road;

    /// <param name="window">Výřez mřížky v buňkách.</param>
    /// <param name="pixelsPerCell">Kolik pixelů má buňka (strana čtverce).</param>
    /// <param name="roadColor">Barva silnice z dat — podle ní se pozná, co je cesta.</param>
    public HistoryFramePainter(RectI window, int pixelsPerCell, Rgba roadColor)
    {
        Window = window;
        PixelsPerCell = Math.Max(4, pixelsPerCell);
        _road = roadColor;
    }

    /// <summary>Výřez mřížky v buňkách.</summary>
    public RectI Window { get; }

    /// <summary>Pixelů na buňku.</summary>
    public int PixelsPerCell { get; }

    /// <summary>Šířka obrazu v pixelech.</summary>
    public int Width => Window.Width * PixelsPerCell;

    /// <summary>Výška obrazu v pixelech.</summary>
    public int Height => Window.Height * PixelsPerCell;

    /// <summary>
    /// Výřez, ve kterém je celé město v posledním snímku, s okrajem;
    /// <c>null</c> u prázdné kroniky. Bez něj by přehrávka začínala
    /// pohledem někam do prázdna.
    /// </summary>
    public static RectI? CityWindow(CityHistory history, int marginCells)
    {
        if (history.Count == 0)
        {
            return null;
        }

        int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
        int last = history.Count - 1;
        for (int cy = 0; cy < CityHistory.GridSize; cy++)
        {
            for (int cx = 0; cx < CityHistory.GridSize; cx++)
            {
                if (!history.IsOccupied(last, cx, cy))
                {
                    continue;
                }

                minX = Math.Min(minX, cx);
                minY = Math.Min(minY, cy);
                maxX = Math.Max(maxX, cx);
                maxY = Math.Max(maxY, cy);
            }
        }

        if (minX > maxX)
        {
            return null;
        }

        minX = Math.Max(0, minX - marginCells);
        minY = Math.Max(0, minY - marginCells);
        maxX = Math.Min(CityHistory.GridSize - 1, maxX + marginCells);
        maxY = Math.Min(CityHistory.GridSize - 1, maxY + marginCells);
        return new RectI(minX, minY, maxX - minX + 1, maxY - minY + 1);
    }

    /// <summary>Dlaždice světa v levém horním rohu buňky mřížky (mřížka je kolem počátku).</summary>
    public static (int X, int Y) TileOf(int cellX, int cellY) =>
        ((cellX - CityHistory.GridSize / 2) * CityHistory.TilesPerCell, (cellY - CityHistory.GridSize / 2) * CityHistory.TilesPerCell);

    /// <summary>
    /// Namaluje snímek <paramref name="frame"/> do <paramref name="pixels"/>
    /// (<see cref="Width"/> × <see cref="Height"/>, řádky shora). Prázdné
    /// buňky jsou průhledné — pod nimi je terén.
    /// </summary>
    public void Paint(CityHistory history, int frame, Rgba[] pixels)
    {
        Array.Clear(pixels, 0, Width * Height);
        if (history.Count == 0)
        {
            return;
        }

        int index = Math.Max(0, Math.Min(frame, history.Count - 1));
        int previous = Math.Max(0, index - 1);
        var palette = history.Palette;
        int size = PixelsPerCell;
        for (int wy = 0; wy < Window.Height; wy++)
        {
            for (int wx = 0; wx < Window.Width; wx++)
            {
                int cx = Window.X + wx;
                int cy = Window.Y + wy;
                byte cell = history.CellAt(index, cx, cy);
                if (cell == 0)
                {
                    continue;
                }

                var source = palette[cell - 1];
                var tint = new Rgba(source.R, source.G, source.B);
                int x = wx * size;
                int y = wy * size;
                if (tint == _road)
                {
                    Fill(pixels, x, y, size, size, new Rgba(tint, 0.95f)); // silnice je povrch, ne stavba
                }
                else
                {
                    House(pixels, x, y, size, tint);
                }

                Edges(pixels, history, index, cx, cy, x, y, size);
                if (!history.IsOccupied(previous, cx, cy))
                {
                    Blend(pixels, x, y, size, size, new Rgba(255, 255, 255), 0.35f); // novostavba zazáří
                }
            }
        }
    }

    private void House(Rgba[] pixels, int x, int y, int size, Rgba tint)
    {
        int inset = Math.Max(1, size / 8);
        int roof = Math.Max(1, size / 3);
        Fill(pixels, x, y + roof, size, size - roof, tint);

        // Stín pod stavbou — bez něj domky splývají s terénem.
        Blend(pixels, x + inset, y + size - inset, size - inset, inset, Rgba.Black, 0.3f);

        // Střecha: tmavší odstín téže barvy, ať je poznat, čí ten dům je.
        Fill(pixels, x, y, size, roof, Rgba.Lerp(tint, Rgba.Black, 0.35f));

        // Hřeben — jedna světlá linka, ze které vznikne dojem sklonu.
        Fill(pixels, x, y, size, Math.Max(1, roof / 3), Rgba.Lerp(tint, Rgba.White, 0.25f));
    }

    private void Edges(Rgba[] pixels, CityHistory history, int frame, int cx, int cy, int x, int y, int size)
    {
        int thickness = Math.Max(1, size / 8);
        if (!history.IsOccupied(frame, cx, cy - 1))
        {
            Blend(pixels, x, y, size, thickness, Rgba.Black, 0.45f);
        }

        if (!history.IsOccupied(frame, cx, cy + 1))
        {
            Blend(pixels, x, y + size - thickness, size, thickness, Rgba.Black, 0.45f);
        }

        if (!history.IsOccupied(frame, cx - 1, cy))
        {
            Blend(pixels, x, y, thickness, size, Rgba.Black, 0.45f);
        }

        if (!history.IsOccupied(frame, cx + 1, cy))
        {
            Blend(pixels, x + size - thickness, y, thickness, size, Rgba.Black, 0.45f);
        }
    }

    private void Fill(Rgba[] pixels, int x, int y, int w, int h, Rgba color)
    {
        for (int py = y; py < y + h; py++)
        {
            int row = py * Width;
            for (int px = x; px < x + w; px++)
            {
                pixels[row + px] = color;
            }
        }
    }

    private void Blend(Rgba[] pixels, int x, int y, int w, int h, Rgba color, float amount)
    {
        for (int py = y; py < y + h; py++)
        {
            int row = py * Width;
            for (int px = x; px < x + w; px++)
            {
                var under = pixels[row + px];
                var mixed = Rgba.Lerp(under, color, amount);
                pixels[row + px] = new Rgba(mixed, under.A == 0 ? (int)(amount * 255) : under.A);
            }
        }
    }
}
