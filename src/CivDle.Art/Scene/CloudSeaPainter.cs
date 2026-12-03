using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Oblačný oceán Nebes (převod MonoGame <c>CloudSeaRenderer</c>): pod
/// palubou nejsou dlaždice terénu, ale pásy mraků plynného obra ve dvou
/// vrstvách s paralaxou (hlubší se s kamerou posouvá méně a pluje pomaleji),
/// s chuchvalci ze šumu. Paluba má pláty s nýty, zábradlí a lana visící do
/// mraků a vrhá stín na mraky pod sebou — výška je čitelná ze stínu.
///
/// <para>Kreslí se po dlaždicích výřezu s rozpočtem (z dálky se slučují);
/// paluba jen bez slučování, detaily jen zblízka.</para>
/// </summary>
public sealed class CloudSeaPainter
{
    /// <summary>Kolik dlaždic se nejvýš vyhodnotí; nad tím se slučují.</summary>
    public const int CellBudget = 6_000;

    /// <summary>Od tohohle přiblížení se kreslí spáry, nýty, zábradlí a lana.</summary>
    public const float DetailZoom = 0.6f;

    private const int TileSize = BuildingGeometry.TileSize;
    private const int PuffSize = 128;

    /// <summary>Průměr skvrny mraku (× dlaždice) — sousední se slijí do pásů.</summary>
    private const float CloudSpread = 2.4f;

    /// <summary>Krytí skvrny nad krycím podkladem spodní vrstvy — rozmaže schody mezi dlaždicemi.</summary>
    private const float BaseSoftening = 0.8f;

    /// <summary>
    /// Pásy obra. Krémová, rez a jeden chladný šedomodrý: v teplém světle
    /// (zlatá hodina) se teplé odstíny slijí do jedné oranžové, chladný pás
    /// a tmavá rez drží kontrast.
    /// </summary>
    private static readonly Rgba[] Bands =
    {
        new(246, 236, 214), new(222, 178, 128), new(158, 96, 70), new(244, 222, 190), new(150, 160, 178), new(200, 138, 92),
    };

    /// <summary>Výška pásu v dlaždicích (spodní, horní vrstva). Užší než výřez — v záběru má být pásů víc.</summary>
    private const float LowerBand = 4.5f;

    private const float UpperBand = 7f;

    private static readonly Rgba Plate = new(150, 158, 170);
    private static readonly Rgba Seam = new(96, 102, 116);
    private static readonly Rgba Rivet = new(206, 212, 222);
    private static readonly Rgba Rail = new(222, 196, 150);
    private static readonly Rgba Rope = new(150, 122, 86);
    private static readonly Rgba Shadow = new(70, 50, 60);

    private readonly bool[] _void;
    private readonly int _deck;

    public CloudSeaPainter(GameContent content)
    {
        _void = new bool[content.Biomes.Count];
        for (int b = 0; b < _void.Length; b++)
        {
            _void[b] = content.Biomes[b].HasNoGround;
            HasAny |= _void[b];
        }

        _deck = content.World.Platform?.BiomeIndex ?? -1;
    }

    /// <summary>Má svět oblačný oceán?</summary>
    public bool HasAny { get; }

    /// <summary>Barva pásu mraků v bodě (vlnité pásy jako na Jupiteru).</summary>
    public static Rgba BandColor(float worldX, float worldY, int layer)
    {
        // Vlnění pásů: dlouhá vlna, kratší vír a jemné žíhání uvnitř pásu.
        float wave = MathF.Sin(worldX * 0.045f + layer * 1.7f) * 1.6f + MathF.Sin(worldX * 0.013f - layer) * 3f
            + MathF.Sin(worldX * 0.16f + worldY * 0.3f) * 0.5f;
        float band = (worldY + wave) / (layer == 0 ? LowerBand : UpperBand) + layer * 0.37f;
        int index = (int)MathF.Floor(band);
        float blend = band - index;
        int count = Bands.Length;
        var a = Bands[((index % count) + count) % count];
        var b = Bands[(((index + 1) % count) + count) % count];
        float smooth = blend * blend * (3f - 2f * blend);
        var color = Rgba.Lerp(a, b, smooth);

        // Žíhání: tenké světlejší a tmavší proužky po délce pásu.
        float streak = MathF.Sin((worldY + wave * 1.4f) * 2.1f) * 0.06f;
        return streak >= 0f ? Rgba.Lerp(color, Rgba.White, streak) : Rgba.Lerp(color, Shadow, -streak);
    }

    /// <summary>Mraky a paluba ve výřezu.</summary>
    /// <param name="cameraX">Střed kamery ve světových pixelech (paralaxa).</param>
    /// <param name="cameraY">Střed kamery ve světových pixelech.</param>
    /// <param name="time">Čas plutí (herní).</param>
    public void Paint(Simulation simulation, RectI view, float zoom, float cameraX, float cameraY, float time, IQuadSink sink)
    {
        if (!HasAny)
        {
            return;
        }

        int fromX = FloorDiv(view.Left, TileSize) - 1;
        int fromY = FloorDiv(view.Top, TileSize) - 1;
        int toX = -FloorDiv(-view.Right, TileSize) + 1;
        int toY = -FloorDiv(-view.Bottom, TileSize) + 1;
        long cells = (long)(toX - fromX + 1) * (toY - fromY + 1);
        int step = cells <= CellBudget ? 1 : (int)Math.Ceiling(Math.Sqrt(cells / (double)CellBudget));
        float centerX = cameraX / TileSize;
        float centerY = cameraY / TileSize;

        for (int layer = 0; layer < 2; layer++)
        {
            // Paralaxa: hlubší vrstva se s kamerou posouvá méně a pluje pomaleji.
            float lag = layer == 0 ? 0.35f : 0.15f;
            float driftX = time * (layer == 0 ? 1.1f : 2.3f) + centerX * lag;
            float driftY = centerY * lag;
            float alpha = layer == 0 ? 0.9f : 0.35f;
            for (int y = fromY - Mod(fromY, step); y <= toY; y += step)
            {
                for (int x = fromX - Mod(fromX, step); x <= toX; x += step)
                {
                    if (!IsVoid(simulation, x, y))
                    {
                        continue;
                    }

                    // Chuchvalce: horní vrstva světlé kupy, spodní tmavší údolí mezi pásy.
                    var color = BandColor(x + driftX, y + driftY, layer);
                    float puff = CloudNoise.DensityAt(
                        Mod((int)(x + driftX * 1.5f), PuffSize), Mod(y * 2 + (int)driftY, PuffSize), PuffSize, 0.35f, 0.45f, 7 + layer);
                    color = layer == 1 ? Rgba.Lerp(color, Rgba.White, puff * 0.5f) : Rgba.Lerp(color, Shadow, (1f - puff) * 0.26f);

                    // Měkká skvrna přes okraj dlaždice: pásy a chuchvalce plynou,
                    // ne po čtvercích (zblízka byly mraky schodovité kostky).
                    // Spodní vrstva má pod skvrnou krycí podklad — jinak mezi
                    // skvrnami prosvítal terén a moře mělo mřížku kroužků.
                    float cell = TileSize * step;
                    float size = cell * CloudSpread;
                    float left = x * TileSize + cell * 0.5f - size * 0.5f;
                    float top = y * TileSize + cell * 0.5f - size * 0.5f;
                    if (layer == 0)
                    {
                        sink.Fill(new RectI(x * TileSize, y * TileSize, TileSize * step, TileSize * step), color);
                        sink.Sprite(FxImages.LightId, left, top, size, size, color * BaseSoftening);
                    }
                    else
                    {
                        sink.Sprite(FxImages.LightId, left, top, size, size, color * (alpha * (0.3f + puff)));
                    }
                }
            }
        }

        // Z velké dálky stačí barva paluby z upečeného terénu.
        if (_deck >= 0 && step == 1)
        {
            PaintDeck(simulation, fromX, fromY, toX, toY, zoom >= DetailZoom, time, sink);
        }
    }

    private void PaintDeck(Simulation simulation, int fromX, int fromY, int toX, int toY, bool detail, float time, IQuadSink sink)
    {
        for (int y = fromY; y <= toY; y++)
        {
            for (int x = fromX; x <= toX; x++)
            {
                byte biome = simulation.BiomeAt(x, y);
                int px = x * TileSize;
                int py = y * TileSize;
                if (biome < _void.Length && _void[biome])
                {
                    // Stín paluby nad (y−1) nebo vlevo (x−1) na mraky pod ní.
                    if (simulation.BiomeAt(x, y - 1) == _deck)
                    {
                        sink.Fill(new RectI(px, py, TileSize, TileSize / 2), Shadow * 0.35f);
                    }

                    if (simulation.BiomeAt(x - 1, y) == _deck)
                    {
                        sink.Fill(new RectI(px, py, TileSize / 4, TileSize), Shadow * 0.25f);
                    }

                    continue;
                }

                if (biome != _deck)
                {
                    continue;
                }

                // Plát kryje celou dlaždici: pod ním je terén, a ten na okraji
                // paluby zvlněním prosvítal béžovými skvrnami mraků.
                sink.Fill(new RectI(px, py, TileSize, TileSize), Plate);
                if (!detail)
                {
                    continue;
                }

                // Spáry plátů a nýty v rozích.
                sink.Fill(new RectI(px, py, TileSize, 1), Seam * 0.8f);
                sink.Fill(new RectI(px, py, 1, TileSize), Seam * 0.8f);
                sink.Fill(new RectI(px + 2, py + 2, 1, 1), Rivet);
                sink.Fill(new RectI(px + TileSize - 3, py + TileSize - 3, 1, 1), Rivet);

                // Okraj nad oblaky: zábradlí a lana visící dolů do mraků.
                if (IsVoid(simulation, x, y + 1))
                {
                    sink.Fill(new RectI(px, py + TileSize - 2, TileSize, 2), Rail);
                    if (unchecked((x * 73856093) ^ (y * 19349663)) % 3 == 0)
                    {
                        int sway = (int)MathF.Round(MathF.Sin(time * 0.8f + x) * 1.5f);
                        sink.Fill(new RectI(px + TileSize / 2 + sway, py + TileSize, 1, TileSize), Rope * 0.8f);
                    }
                }

                if (IsVoid(simulation, x, y - 1))
                {
                    sink.Fill(new RectI(px, py, TileSize, 1), Rail);
                }

                if (IsVoid(simulation, x - 1, y))
                {
                    sink.Fill(new RectI(px, py, 1, TileSize), Rail);
                }

                if (IsVoid(simulation, x + 1, y))
                {
                    sink.Fill(new RectI(px + TileSize - 1, py, 1, TileSize), Rail);
                }
            }
        }
    }

    private bool IsVoid(Simulation simulation, int x, int y)
    {
        byte biome = simulation.BiomeAt(x, y);
        return biome < _void.Length && _void[biome];
    }

    private static int Mod(int value, int step) => ((value % step) + step) % step;

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
