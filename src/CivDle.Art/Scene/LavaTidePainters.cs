using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Láva Výhně (převod MonoGame <c>LavaRenderer</c>): průduchy pulzují, tekoucí
/// láva žhne s nejteplejším čelem, ztuhlá dráha dohasíná s jiskrami a — staví-li
/// město seismickou stanici — předpověď příští dráhy čárkovaně. Kudy láva
/// teče, drží simulace (<c>ActiveLava</c>, <c>CoolingLava</c>,
/// <c>PredictedLavaPath</c>); tady je jen kresba.
/// </summary>
public sealed class LavaPainter
{
    /// <summary>Jak dlouho ztuhlá dráha dohasíná (s).</summary>
    public const double CoolSeconds = 90;

    /// <summary>Nad kolik dlaždic ve výřezu se průduchy nehledají.</summary>
    public const int VentScanBudget = 40_000;

    private const int TileSize = BuildingGeometry.TileSize;

    private static readonly Rgba Lava = new(255, 104, 26);
    private static readonly Rgba LavaHot = new(255, 214, 96);
    private static readonly Rgba Ember = new(255, 150, 60);
    private static readonly Rgba Forecast = new(255, 150, 60);

    private readonly int _vent;

    public LavaPainter(GameContent content)
    {
        int eruption = content.Hazards.EruptionIndex;
        _vent = eruption >= 0 ? content.Hazards.Hazards[eruption].Eruption!.VentBiomeIndex : -1;
    }

    /// <summary>Má svět erupce?</summary>
    public bool HasAny => _vent >= 0;

    /// <summary>Průduchy, láva, chladnoucí dráha a předpověď.</summary>
    public void Paint(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        if (_vent < 0)
        {
            return;
        }

        PaintVents(simulation, view, time, sink);
        PaintCooling(simulation, time, sink);
        var (path, front) = simulation.ActiveLava;
        if (front >= 0)
        {
            for (int i = 1; i <= front && i < path.Count; i++)
            {
                int x = TileKey.X(path[i]);
                Blob(x, TileKey.Y(path[i]), LavaCrust, CrustSpread, sink);
            }

            for (int i = 1; i <= front && i < path.Count; i++)
            {
                int x = TileKey.X(path[i]);
                int y = TileKey.Y(path[i]);
                float flow = 0.85f + 0.15f * MathF.Sin(time * 3f - i * 0.7f);
                Blob(x, y, (i >= front - 1 ? LavaHot : Lava) * flow, CoreSpread, sink);
                Sparks(x, y, 1f, time, sink);
            }
        }
        else if (simulation.ForecastsHazards)
        {
            // Pochodující čárky: dráha je předpověď, ne láva.
            var predicted = simulation.PredictedLavaPath;
            int march = (int)(time * 3f);
            int size = TileSize / 3;
            for (int i = 1; i < predicted.Count; i++)
            {
                if ((i + march) % 3 == 0)
                {
                    continue;
                }

                int x = TileKey.X(predicted[i]);
                int y = TileKey.Y(predicted[i]);
                sink.Fill(new RectI(x * TileSize + (TileSize - size) / 2, y * TileSize + (TileSize - size) / 2, size, size), Forecast * 0.75f);
            }
        }
    }

    private void PaintVents(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        int fromX = FloorDiv(view.Left, TileSize);
        int fromY = FloorDiv(view.Top, TileSize);
        int toX = -FloorDiv(-view.Right, TileSize);
        int toY = -FloorDiv(-view.Bottom, TileSize);
        if ((long)(toX - fromX + 1) * (toY - fromY + 1) > VentScanBudget)
        {
            return;
        }

        for (int y = fromY; y <= toY; y++)
        {
            for (int x = fromX; x <= toX; x++)
            {
                if (simulation.BiomeAt(x, y) != _vent)
                {
                    continue;
                }

                // Průduch: kulatá žhnoucí tůňka (dřív čtvereček a v něm menší čtvereček).
                float pulse = 0.6f + 0.4f * MathF.Sin(time * 2.1f + (x * 7 + y * 13) * 0.3f);
                Blob(x, y, LavaCrust * pulse, VentSpread, sink);
                Blob(x, y, Lava * pulse, VentSpread * 0.6f, sink);
            }
        }
    }

    private static void PaintCooling(Simulation simulation, float time, IQuadSink sink)
    {
        var (path, cooledAt) = simulation.CoolingLava;
        double age = simulation.TickCount / Simulation.TicksPerSecond - cooledAt;
        if (path.Count == 0 || age < 0 || age > CoolSeconds)
        {
            return;
        }

        float heat = 1f - (float)(age / CoolSeconds);
        for (int i = 1; i < path.Count; i++)
        {
            int x = TileKey.X(path[i]);
            int y = TileKey.Y(path[i]);
            Blob(x, y, Lava * (0.55f * heat), CoreSpread, sink);
            Sparks(x, y, heat, time, sink);
        }
    }

    /// <summary>
    /// Svit lávy pro aditivní vrstvu (nad nocí): kruh teplého světla nad každou
    /// dlaždicí řeky, průduchu a chladnoucí dráhy. Láva je zdroj světla — ve
    /// vrstvě osvětlené dnem by ji noc ztmavila do rudých čtverečků.
    /// </summary>
    public void PaintGlow(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        if (_vent < 0)
        {
            return;
        }

        var (path, front) = simulation.ActiveLava;
        for (int i = 1; i <= front && i < path.Count; i += 1)
        {
            float flicker = 0.85f + 0.15f * MathF.Sin(time * 2.3f + i * 1.3f);
            int x = TileKey.X(path[i]);
            int y = TileKey.Y(path[i]);
            Glow(x, y, GlowStrength * flicker, sink);

            // Žhavé jádro: úzký jasný pruh středem řeky — z něj je vidět, kudy láva teče.
            float size = TileSize * CoreGlowSpread;
            float center = TileSize * 0.5f;
            float hot = CoreGlowStrength * flicker;
            var light = new Rgba((int)(LavaHot.R * hot), (int)(LavaHot.G * hot), (int)(LavaHot.B * hot), 255);
            sink.Sprite(FxImages.LightId, x * TileSize + center - size * 0.5f, y * TileSize + center - size * 0.5f, size, size, light);
        }

        var (cooling, cooledAt) = simulation.CoolingLava;
        double age = simulation.TickCount / Simulation.TicksPerSecond - cooledAt;
        if (cooling.Count > 0 && age >= 0 && age <= CoolSeconds)
        {
            float heat = 1f - (float)(age / CoolSeconds);
            for (int i = 1; i < cooling.Count; i++)
            {
                Glow(TileKey.X(cooling[i]), TileKey.Y(cooling[i]), GlowStrength * 0.5f * heat, sink);
            }
        }

        int fromX = FloorDiv(view.Left, TileSize);
        int fromY = FloorDiv(view.Top, TileSize);
        int toX = -FloorDiv(-view.Right, TileSize);
        int toY = -FloorDiv(-view.Bottom, TileSize);
        if ((long)(toX - fromX + 1) * (toY - fromY + 1) > VentScanBudget)
        {
            return;
        }

        for (int y = fromY; y <= toY; y++)
        {
            for (int x = fromX; x <= toX; x++)
            {
                if (simulation.BiomeAt(x, y) == _vent)
                {
                    float pulse = 0.6f + 0.4f * MathF.Sin(time * 2.1f + (x * 7 + y * 13) * 0.3f);
                    Glow(x, y, GlowStrength * 0.6f * pulse, sink);
                }
            }
        }
    }

    /// <summary>Kůra lávové řeky: tmavší rudá skvrna širší než žhavé jádro.</summary>
    private static readonly Rgba LavaCrust = new(150, 38, 18);

    /// <summary>Průměr skvrny kůry (× dlaždice) — sousední se slijí v řeku bez schodů.</summary>
    private const float CrustSpread = 2.1f;

    /// <summary>Průměr žhavého jádra (× dlaždice).</summary>
    private const float CoreSpread = 1.5f;

    /// <summary>Průměr tůňky průduchu (× dlaždice).</summary>
    private const float VentSpread = 1.4f;

    /// <summary>Průměr kruhu svitu nad dlaždicí lávy (× dlaždice).</summary>
    private const float GlowSpread = 3.2f;

    /// <summary>Jas svitu lávy (podíl barvy, gama).</summary>
    private const float GlowStrength = 0.36f;

    /// <summary>Průměr žhavého jádra svitu (× dlaždice).</summary>
    private const float CoreGlowSpread = 1.4f;

    /// <summary>Jas žhavého jádra (podíl barvy žhavé lávy).</summary>
    private const float CoreGlowStrength = 0.5f;

    /// <summary>Měkká skvrna se středem v dlaždici.</summary>
    private static void Blob(int x, int y, Rgba color, float spread, IQuadSink sink)
    {
        float size = TileSize * spread;
        float center = TileSize * 0.5f;
        sink.Sprite(FxImages.MistId, x * TileSize + center - size * 0.5f, y * TileSize + center - size * 0.5f, size, size, color);
    }

    /// <summary>Kruh světla nad dlaždicí (aditivní: plné krytí, jas ve složkách).</summary>
    private static void Glow(int x, int y, float strength, IQuadSink sink)
    {
        float size = TileSize * GlowSpread;
        float center = TileSize * 0.5f;
        var light = new Rgba((int)(Lava.R * strength), (int)(Lava.G * strength), (int)(Lava.B * strength), 255);
        sink.Sprite(FxImages.LightId, x * TileSize + center - size * 0.5f, y * TileSize + center - size * 0.5f, size, size, light);
    }

    private static void Sparks(int x, int y, float strength, float time, IQuadSink sink)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            for (int k = 0; k < 2; k++)
            {
                float blink = 0.5f + 0.5f * MathF.Sin(time * 4f + ((h >> (k * 8)) & 0xFF) * 0.1f);
                int sx = x * TileSize + 1 + (int)((h >> (k * 5)) % (uint)Math.Max(1, TileSize - 2));
                int sy = y * TileSize + 1 + (int)((h >> (k * 7 + 3)) % (uint)Math.Max(1, TileSize - 2));
                sink.Fill(new RectI(sx, sy, 1, 1), Ember * (blink * strength));
            }
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}

/// <summary>
/// Příliv Souostroví (převod MonoGame <c>TideRenderer</c>): zaplavené
/// mělčiny sytou vodou (čím hlouběji, tím sytější), pěna na čáře přílivu,
/// mokrý písek, který odliv právě odkryl, a vybělený vytěžený útes. Hladinu
/// a výšky drží simulace; z dálky se dlaždice slučují do větších čtverců
/// (rozpočet dlaždic).
/// </summary>
public sealed class TidePainter
{
    /// <summary>Kolik dlaždic se nejvýš vyhodnotí; nad tím se slučují.</summary>
    public const int TileBudget = 20_000;

    private const int TileSize = BuildingGeometry.TileSize;
    private const double FoamBand = 0.05;
    private const double WetBand = 0.14;

    private static readonly Rgba Foam = new(238, 248, 250);
    private static readonly Rgba Bleach = new(240, 236, 226);
    private static readonly Rgba WetSand = new(70, 60, 44);

    private readonly Rgba _water;
    private readonly bool _enabled;
    private readonly bool[] _reef;

    public TidePainter(GameContent content)
    {
        _enabled = content.Hazards.TideIndex >= 0;

        // Voda přílivu má barvu mělčiny světa — stejná voda jako kolem ostrova.
        int shallow = content.Biomes.IndexOf("shallow_water");
        var color = shallow >= 0 ? content.Biomes[shallow].MapColor : new RgbColor(62, 133, 184);
        _water = new Rgba(color.R, color.G, color.B);
        _reef = new bool[content.Biomes.Count];
        for (int b = 0; b < _reef.Length; b++)
        {
            _reef[b] = content.Biomes[b].IsWater && content.Biomes[b].ClickYield is not null;
        }
    }

    /// <summary>Má svět příliv?</summary>
    public bool HasAny => _enabled;

    /// <summary>Voda, pěna, mokrý písek a vybělené útesy ve výřezu.</summary>
    public void Paint(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        if (!_enabled || !simulation.HasTides)
        {
            return;
        }

        int fromX = FloorDiv(view.Left, TileSize);
        int fromY = FloorDiv(view.Top, TileSize);
        int toX = -FloorDiv(-view.Right, TileSize);
        int toY = -FloorDiv(-view.Bottom, TileSize);
        long tiles = (long)(toX - fromX + 1) * (toY - fromY + 1);
        int step = tiles <= TileBudget ? 1 : (int)Math.Ceiling(Math.Sqrt(tiles / (double)TileBudget));
        double level = simulation.TideLevel;
        bool ebbing = !simulation.TideRising;
        for (int y = fromY - fromY % step; y <= toY; y += step)
        {
            for (int x = fromX - fromX % step; x <= toX; x += step)
            {
                var rect = new RectI(x * TileSize, y * TileSize, TileSize * step, TileSize * step);
                double height = simulation.TideHeightAt(x, y);
                if (height >= 1.0)
                {
                    // Není mělčina — ale může to být vytěžený útes.
                    byte biome = simulation.BiomeAt(x, y);
                    if (biome < _reef.Length && _reef[biome])
                    {
                        Bleached(simulation, x, y, rect, sink);
                    }

                    continue;
                }

                if (simulation.IsFloodedAt(x, y))
                {
                    float depth = (float)Math.Clamp((level - height) / 0.3, 0, 1);
                    Soft(rect, _water * Math.Min(1f, (0.55f + 0.35f * depth) * SoftBoost), sink);
                    if (level - height < FoamBand && step == 1)
                    {
                        FoamLine(x, y, time, sink);
                    }
                }
                else if (ebbing && height - level < WetBand)
                {
                    // Mokrý písek: odliv ho právě odkryl, schne od kraje.
                    float wet = 1f - (float)((height - level) / WetBand);
                    Soft(rect, WetSand * (0.22f * wet * SoftBoost), sink);
                }
            }
        }
    }

    /// <summary>Průměr skvrny (× dlaždice) — přesah, aby se sousední dlaždice slily.</summary>
    private const float SoftSpread = 2.1f;

    /// <summary>Krytí středu skvrny proti plnému čtverci (skvrna k okraji ubývá).</summary>
    private const float SoftBoost = 1.3f;

    /// <summary>
    /// Měkká skvrna přes dlaždici (<see cref="FxImages.LightId"/>). Dřív plné
    /// čtverce: zaplavené mělčiny a mokrý písek tvořily na snímku šachovnici
    /// světlých a tmavých dlaždic.
    /// </summary>
    private static void Soft(RectI rect, Rgba color, IQuadSink sink)
    {
        float size = rect.Width * SoftSpread;
        float left = rect.X + rect.Width * 0.5f - size * 0.5f;
        float top = rect.Y + rect.Height * 0.5f - size * 0.5f;
        sink.Sprite(FxImages.LightId, left, top, size, size, color);
    }

    private static void Bleached(Simulation simulation, int x, int y, RectI rect, IQuadSink sink)
    {
        int max = simulation.NodeMaxCharges(x, y);
        if (max <= 0)
        {
            return;
        }

        int left = simulation.NodeChargesLeft(x, y);
        if (left < max)
        {
            Soft(rect, Bleach * Math.Min(1f, 0.55f * (1f - left / (float)max) * SoftBoost), sink);
        }
    }

    private static void FoamLine(int x, int y, float time, IQuadSink sink)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            int px = x * TileSize;
            int py = y * TileSize;
            for (int k = 0; k < 3; k++)
            {
                float wave = MathF.Sin(time * 1.6f + k * 2.1f + (h & 0xFF) * 0.05f);
                int fx = px + (int)((h >> (k * 5)) % (uint)Math.Max(1, TileSize - 4));
                int fy = py + 2 + k * (TileSize / 3) + (int)(wave * 1.5f);
                sink.Fill(new RectI(fx, fy, 4, 1), Foam * (0.55f + 0.3f * wave));
            }
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
