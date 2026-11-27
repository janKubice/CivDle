using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Stopa sítě na zemi (převod MonoGame <c>NetworkGroundRenderer</c>,
/// svety-design.md 5.3 — „mechanika je vidět"): tam, kam síť opravdu teče
/// k odběratelům, zezelená poušť (voda na Duně) nebo roztaje sníh (teplo na
/// Mrazu). Jak vypadá, je v datech (<c>networks.json</c> → <c>ground</c>:
/// barva, biomy, hustota trsů).
///
/// <para>Vlhkost se počítá po buňkách sítě (8×8 dlaždic) a mezi nimi se
/// bilineárně prolíná, takže hranice není pravítko; buňka, které síť
/// nestačí, zelená méně. Zblízka nádech a trsy (poloha z hashe dlaždice),
/// z dálky jen měkký nádech po buňkách. Pole buněk se drží — za snímek se
/// nealokuje.</para>
/// </summary>
public sealed class NetworkGroundPainter
{
    /// <summary>Od tohohle přiblížení se kreslí trsy, pod ním jen nádech po buňkách.</summary>
    public const float TuftZoom = 0.9f;

    /// <summary>Strop buněk ve výřezu (extrémní oddálení — stopa by nebyla vidět).</summary>
    public const int MaxCells = 40_000;

    private const int TileSize = BuildingGeometry.TileSize;

    /// <summary>Průměr skvrny vlhké země (× dlaždice) — přesah, aby se sousedé slili.</summary>
    private const float WashSpread = 2.4f;

    /// <summary>Krytí středu skvrny vlhké země (průměr přes dlaždici je asi pětina).</summary>
    private const float WashAlpha = 0.22f;

    /// <summary>Průměr skvrny nádechu z dálky (× buňka sítě).</summary>
    private const float HazeSpread = 1.7f;

    /// <summary>Krytí středu skvrny nádechu z dálky.</summary>
    private const float HazeAlpha = 0.75f;
    private const int CellSize = NetworkSystem.CellSize;

    private readonly GameContent _content;
    private float[] _wet = Array.Empty<float>();
    private int _cellsX;
    private int _cellsY;

    public NetworkGroundPainter(GameContent content) => _content = content;

    /// <summary>Má obsah světa vůbec síť se stopou na zemi?</summary>
    public bool HasAny
    {
        get
        {
            for (int n = 0; n < _content.Networks.Count; n++)
            {
                if (_content.Networks[n].Ground is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Stopy všech sítí, které je mají.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <returns>Kreslilo se něco?</returns>
    public bool Paint(Simulation simulation, RectI view, float zoom, IQuadSink sink)
    {
        bool any = false;
        var networks = _content.Networks;
        for (int n = 0; n < networks.Count; n++)
        {
            if (networks[n].Ground is { } ground)
            {
                any |= PaintNetwork(simulation, view, zoom, n, ground, sink);
            }
        }

        return any;
    }

    private bool PaintNetwork(Simulation simulation, RectI view, float zoom, int network, NetworkGround ground, IQuadSink sink)
    {
        int fromTileX = FloorDiv(view.Left, TileSize);
        int fromTileY = FloorDiv(view.Top, TileSize);
        int toTileX = -FloorDiv(-view.Right, TileSize);
        int toTileY = -FloorDiv(-view.Bottom, TileSize);

        // Vlhkost buněk výřezu i s okrajem (kvůli prolínání na hranách).
        int fromCellX = (fromTileX >> NetworkSystem.CellShift) - 1;
        int fromCellY = (fromTileY >> NetworkSystem.CellShift) - 1;
        int cellsX = (toTileX >> NetworkSystem.CellShift) - fromCellX + 2;
        int cellsY = (toTileY >> NetworkSystem.CellShift) - fromCellY + 2;
        if (cellsX <= 0 || cellsY <= 0 || cellsX * cellsY > MaxCells)
        {
            return false;
        }

        if (_wet.Length < cellsX * cellsY)
        {
            _wet = new float[cellsX * cellsY];
        }

        _cellsX = cellsX;
        _cellsY = cellsY;
        bool any = false;
        for (int cy = 0; cy < cellsY; cy++)
        {
            for (int cx = 0; cx < cellsX; cx++)
            {
                int tileX = (fromCellX + cx) * CellSize;
                int tileY = (fromCellY + cy) * CellSize;

                // Zelená tam, kam voda opravdu teče k odběratelům — ne celý dosah
                // studny, to by zelenala celá poušť kolem města.
                float wet = 0f;
                if (simulation.NetworkSupplyAt(network, tileX, tileY) > 0)
                {
                    wet = 0.35f + 0.65f * (float)Math.Clamp(simulation.NetworkCoverageAt(network, tileX, tileY), 0, 1);
                    any = true;
                }

                _wet[cy * cellsX + cx] = wet;
            }
        }

        if (!any)
        {
            return false;
        }

        var color = new Rgba(ground.Color.R, ground.Color.G, ground.Color.B);
        if (zoom < TuftZoom)
        {
            PaintHaze(cellsX, cellsY, fromCellX, fromCellY, color, sink);
            return true;
        }

        var dark = new Rgba((int)(color.R * 0.72f), (int)(color.G * 0.78f), (int)(color.B * 0.72f));
        var light = Rgba.Lerp(color, Rgba.White, 0.25f);
        var mask = ground.BiomeMask;
        for (int tileY = fromTileY; tileY <= toTileY; tileY++)
        {
            for (int tileX = fromTileX; tileX <= toTileX; tileX++)
            {
                float wet = WetAt(tileX, tileY, fromCellX, fromCellY);
                if (wet <= 0.02f)
                {
                    continue;
                }

                byte biome = simulation.BiomeAt(tileX, tileY);
                if (biome >= mask.Count || !mask[biome])
                {
                    continue;
                }

                int px = tileX * TileSize;
                int py = tileY * TileSize;

                // Nádech: vlhká zem pod trsy, slabý — zpevněná zem pod ním zůstane čitelná.
                // Měkká skvrna přes okraj dlaždice, ne čtverec: sousední skvrny se
                // slijí a hranice vlhké země nejde po mřížce.
                const float wash = TileSize * WashSpread;
                sink.Sprite(FxImages.MistId, px + TileSize * 0.5f - wash * 0.5f, py + TileSize * 0.5f - wash * 0.5f, wash, wash, color * (WashAlpha * wet));

                uint h = Hash(tileX, tileY);
                if ((h & 0xFFFF) / 65535f > wet * (float)ground.Density)
                {
                    continue;
                }

                // Trs: tři stébla různé výšky nad tmavší patkou; poloha z hashe.
                int ox = 1 + (int)((h >> 16) % (uint)Math.Max(1, TileSize - 6));
                int oy = 3 + (int)((h >> 22) % (uint)Math.Max(1, TileSize - 8));
                int tall = 2 + (int)((h >> 28) & 3);
                sink.Fill(new RectI(px + ox, py + oy + tall, 5, 1), dark);
                sink.Fill(new RectI(px + ox, py + oy + 1, 1, tall), color);
                sink.Fill(new RectI(px + ox + 2, py + oy, 1, tall + 1), light);
                sink.Fill(new RectI(px + ox + 4, py + oy + 2, 1, tall - 1), color);
            }
        }

        return true;
    }

    private void PaintHaze(int cellsX, int cellsY, int fromCellX, int fromCellY, Rgba color, IQuadSink sink)
    {
        int cellPixels = CellSize * TileSize;
        for (int cy = 0; cy < cellsY; cy++)
        {
            for (int cx = 0; cx < cellsX; cx++)
            {
                float wet = _wet[cy * cellsX + cx];
                if (wet > 0f)
                {
                    float spread = cellPixels * HazeSpread;
                    float left = (fromCellX + cx + 0.5f) * cellPixels - spread * 0.5f;
                    float top = (fromCellY + cy + 0.5f) * cellPixels - spread * 0.5f;
                    sink.Sprite(FxImages.MistId, left, top, spread, spread, color * (HazeAlpha * wet));
                }
            }
        }
    }

    /// <summary>Vlhkost dlaždice bilineárně z buněk — hranice není pravítko.</summary>
    private float WetAt(int tileX, int tileY, int fromCellX, int fromCellY)
    {
        float gx = (tileX + 0.5f) / CellSize - 0.5f - fromCellX;
        float gy = (tileY + 0.5f) / CellSize - 0.5f - fromCellY;
        int x0 = (int)Math.Floor(gx);
        int y0 = (int)Math.Floor(gy);
        float fx = gx - x0;
        float fy = gy - y0;
        float a = Cell(x0, y0);
        float b = Cell(x0 + 1, y0);
        float c = Cell(x0, y0 + 1);
        float d = Cell(x0 + 1, y0 + 1);
        return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy;
    }

    private float Cell(int x, int y) => x < 0 || y < 0 || x >= _cellsX || y >= _cellsY ? 0f : _wet[y * _cellsX + x];

    private static uint Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
