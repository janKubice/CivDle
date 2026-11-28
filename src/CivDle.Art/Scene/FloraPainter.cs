using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Flóra Xena (převod MonoGame <c>FloraRenderer</c>): porost jemně „dýchá"
/// (pomalá vlna jasu přes mapu), v noci svítí tím víc, čím níž je slunce,
/// hnízda pulzují a na okraji porostu se plazí úponky — je vidět, kam flóra
/// poroste. Kde flóra je, drží simulace (biomy porostu a hnízd); z dálky se
/// dlaždice slučují (rozpočet) a úponky se nekreslí.
/// </summary>
public sealed class FloraPainter
{
    /// <summary>Kolik dlaždic se nejvýš vyhodnotí; nad tím se slučují.</summary>
    public const int TileBudget = 8_000;

    private const int TileSize = BuildingGeometry.TileSize;

    private static readonly Rgba Breath = new(210, 120, 255);
    private static readonly Rgba NightGlow = new(90, 240, 220);
    private static readonly Rgba Tendril = new(150, 80, 200);
    private static readonly Rgba NestCore = new(255, 140, 230);

    private readonly int _bloom = -1;
    private readonly int _nest = -1;

    public FloraPainter(GameContent content)
    {
        int flora = content.Hazards.FloraIndex;
        if (flora >= 0 && content.Hazards.Hazards[flora].Flora is { } rule)
        {
            _bloom = rule.BloomBiomeIndex;
            _nest = rule.NestBiomeIndex;
        }
    }

    /// <summary>Má svět šířící se flóru?</summary>
    public bool HasAny => _bloom >= 0;

    /// <summary>Průměr skvrny dechu (× dlaždice) — sousední se slijí.</summary>
    private const float SoftSpread = 2.1f;

    /// <summary>Krytí středu skvrny proti plnému čtverci.</summary>
    private const float SoftBoost = 1.3f;

    private static void Soft(RectI rect, Rgba color, IQuadSink sink)
    {
        float size = rect.Width * SoftSpread;
        sink.Sprite(FxImages.LightId, rect.X + rect.Width * 0.5f - size * 0.5f, rect.Y + rect.Height * 0.5f - size * 0.5f, size, size, color);
    }

    /// <summary>Dech porostu na dlaždici v čase (0–1) — pomalá vlna přes mapu.</summary>
    public static float BreathAt(int x, int y, float time) => 0.5f + 0.5f * MathF.Sin(time * 0.6f + x * 0.21f + y * 0.17f);

    /// <summary>Porost, noční svit, hnízda a úponky ve výřezu.</summary>
    public void Paint(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        if (!HasAny)
        {
            return;
        }

        int fromX = FloorDiv(view.Left, TileSize) - 1;
        int fromY = FloorDiv(view.Top, TileSize) - 1;
        int toX = -FloorDiv(-view.Right, TileSize) + 1;
        int toY = -FloorDiv(-view.Bottom, TileSize) + 1;
        long tiles = (long)(toX - fromX + 1) * (toY - fromY + 1);
        int step = tiles <= TileBudget ? 1 : (int)Math.Ceiling(Math.Sqrt(tiles / (double)TileBudget));

        // Noc: čím níž slunce, tím víc flóra svítí.
        float night = 1f - (float)SupplyCurve.Sun(simulation.TimeOfDay01);
        for (int y = fromY - Mod(fromY, step); y <= toY; y += step)
        {
            for (int x = fromX - Mod(fromX, step); x <= toX; x += step)
            {
                byte biome = simulation.BiomeAt(x, y);
                bool nest = biome == _nest;
                if (biome != _bloom && !nest)
                {
                    continue;
                }

                float breath = BreathAt(x, y, time);
                var rect = new RectI(x * TileSize, y * TileSize, TileSize * step, TileSize * step);

                // Měkké skvrny přes okraj dlaždice: porost dýchá jako celek,
                // ne po čtvercích (dřív byla vidět mřížka dlaždic).
                Soft(rect, Breath * ((0.06f + 0.08f * breath) * SoftBoost), sink);
                if (night > 0.2f)
                {
                    Soft(rect, NightGlow * (night * (0.08f + 0.1f * breath) * SoftBoost), sink);
                }

                if (step > 1)
                {
                    continue;
                }

                if (nest)
                {
                    float pulse = 0.5f + 0.5f * MathF.Sin(time * 2f + x);
                    const float core = TileSize * 0.9f;
                    sink.Sprite(FxImages.MistId, x * TileSize + (TileSize - core) * 0.5f, y * TileSize + (TileSize - core) * 0.5f,
                        core, core, NestCore * (0.55f + 0.45f * pulse));
                }

                Tendrils(simulation, x, y, time, sink);
            }
        }
    }

    /// <summary>Úponky na okraji porostu — tam, kam flóra poroste.</summary>
    private void Tendrils(Simulation simulation, int x, int y, float time, IQuadSink sink)
    {
        int px = x * TileSize;
        int py = y * TileSize;
        float sway = MathF.Sin(time * 0.9f + x * 0.7f + y) * 1.5f;
        if (!IsFlora(simulation, x + 1, y))
        {
            int length = 3 + (int)(Hash(x, y, 1) * 5);
            sink.Fill(new RectI(px + TileSize, py + 4 + (int)sway, length, 1), Tendril);
            sink.Fill(new RectI(px + TileSize, py + 10 - (int)sway, length / 2 + 1, 1), Tendril * 0.8f);
        }

        if (!IsFlora(simulation, x - 1, y))
        {
            int length = 3 + (int)(Hash(x, y, 2) * 5);
            sink.Fill(new RectI(px - length, py + 6 + (int)sway, length, 1), Tendril);
        }

        if (!IsFlora(simulation, x, y + 1))
        {
            int length = 3 + (int)(Hash(x, y, 3) * 5);
            sink.Fill(new RectI(px + 5 + (int)sway, py + TileSize, 1, length), Tendril);
        }

        if (!IsFlora(simulation, x, y - 1))
        {
            int length = 3 + (int)(Hash(x, y, 4) * 5);
            sink.Fill(new RectI(px + 9 - (int)sway, py - length, 1, length), Tendril * 0.8f);
        }
    }

    private bool IsFlora(Simulation simulation, int x, int y)
    {
        byte biome = simulation.BiomeAt(x, y);
        return biome == _bloom || biome == _nest;
    }

    private static int Mod(int value, int step) => ((value % step) + step) % step;

    private static float Hash(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
