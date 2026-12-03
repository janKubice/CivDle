using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Přírodní jevy světů na mapě (převod MonoGame <c>HazardRenderer</c>,
/// svety-design.md 5.3 — „mechanika je vidět"):
///
/// <list type="bullet">
/// <item><description>budovy vyřazené jevem — kopeček písku nebo sněhu
/// (zasypaná), voda po okna s vlnkami (zaplavená), ztuhlá kůra s žhnoucími
/// prasklinami (zalitá lávou), saze a jiskry (zasažená bleskem), úponky
/// (obalená flórou);</description></item>
/// <item><description>budovy bez sítě podle vzhledu výpadku z dat —
/// jinovatka a rampouchy (teplo na Mrazu), klesání do mraků (vztlak na
/// Nebesích);</description></item>
/// <item><description>pás bouře, který jde přes město: tělo s měkkým
/// okrajem, proužky unášené větrem a v bouřkovém pásu blesky.</description></item>
/// </list>
///
/// <para>Vše je odvozené z času a polohy (hash) — žádný stav. Barva kopečku
/// je z dat jevu (<c>moundColor</c>); bouřkový pás (Nebesa) má barvu mraku.</para>
/// </summary>
public sealed class HazardPainter
{
    /// <summary>Kolik proužků má pás bouře.</summary>
    public const int Streaks = 260;

    /// <summary>Rozteč chuchvalců pásu (× šířka pásu) — hustě, ať se slijí do jednoho mraku.</summary>
    private const float BandPuffSpacing = 0.45f;

    /// <summary>Krytí středu jednoho chuchvalce; překryvem sousedních dá pás asi polovinu.</summary>
    private const float BandPuffOpacity = 0.16f;

    /// <summary>Jak dlouho blesk svítí (podíl jeho cyklu ~1,1 s).</summary>
    private const float BoltWindow = 0.1f;

    /// <summary>Lomených úseků jednoho blesku.</summary>
    private const int BoltSegments = 7;

    private const int TileSize = BuildingGeometry.TileSize;

    private static readonly Rgba Frost = new(196, 226, 255);
    private static readonly Rgba Ice = new(236, 248, 255);
    private static readonly Rgba Sand = new(222, 190, 128);
    private static readonly Rgba FloodWater = new(84, 168, 206);
    private static readonly Rgba Crust = new(44, 38, 36);
    private static readonly Rgba Magma = new(255, 132, 40);
    private static readonly Rgba Foam = new(236, 248, 250);
    private static readonly Rgba StormCloud = new(58, 52, 86);
    private static readonly Rgba Lightning = new(236, 226, 255);
    private static readonly Rgba Soot = new(34, 30, 44);
    private static readonly Rgba CloudWisp = new(246, 236, 220);
    private static readonly Rgba Vine = new(126, 70, 170);
    private static readonly Rgba VineGlow = new(96, 240, 220);

    private readonly GameContent _content;
    private readonly Rgba _mound;
    private readonly Rgba _moundShade;
    private readonly Rgba _moundLight;
    private readonly bool[] _frostNetworks;
    private readonly bool[] _sinkNetworks;
    private readonly bool _anyFrost;
    private readonly bool _anySink;
    private readonly bool _storm;
    private readonly bool _flora;
    private readonly List<int> _visible = new();

    public HazardPainter(GameContent content)
    {
        _content = content;

        // Kopeček má barvu jevu, který zasypává (sníh na Mrazu, písek na Duně).
        RgbColor? moundColor = null;
        foreach (var hazard in content.Hazards.Hazards)
        {
            if (hazard.Burial is { } burial)
            {
                moundColor = burial.MoundColor;
                break;
            }
        }

        _mound = moundColor is { } color ? new Rgba(color.R, color.G, color.B) : Sand;
        _frostNetworks = new bool[content.Networks.Count];
        _sinkNetworks = new bool[content.Networks.Count];
        for (int n = 0; n < _frostNetworks.Length; n++)
        {
            _frostNetworks[n] = content.Networks[n].ShortageLook == NetworkTypeDef.FrostLook;
            _anyFrost |= _frostNetworks[n];
            _sinkNetworks[n] = content.Networks[n].ShortageLook == NetworkTypeDef.SinkLook;
            _anySink |= _sinkNetworks[n];
        }

        _storm = content.Hazards.BurialIsStorm;
        _flora = content.Hazards.FloraIndex >= 0;
        if (_storm)
        {
            _mound = StormCloud;
            _moundShade = Rgba.Lerp(StormCloud, Rgba.Black, 0.3f);
            _moundLight = Rgba.Lerp(StormCloud, Lightning, 0.5f);
        }
        else
        {
            _moundShade = Rgba.Lerp(_mound, Rgba.Black, 0.18f);
            _moundLight = Rgba.Lerp(_mound, Rgba.White, 0.3f);
        }
    }

    /// <summary>Má svět vůbec co kreslit (jev nebo síť s vlastním vzhledem výpadku)?</summary>
    public bool HasAny => _content.Hazards.Count > 0 || _anyFrost || _anySink;

    /// <summary>Vyřazené budovy ve výřezu a běžící pás bouře.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="time">Čas animace (herní).</param>
    public void Paint(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        if (!HasAny)
        {
            return;
        }

        PaintAffected(simulation, view, time, sink);
        var band = simulation.CurrentHazard;
        if (band.Phase == HazardPhase.Active && band.Radius > 0)
        {
            PaintBand(band, time, sink);
        }
    }

    private void PaintAffected(Simulation simulation, RectI view, float time, IQuadSink sink)
    {
        simulation.BuildingsIn(
            FloorDiv(view.Left, TileSize) - 1, FloorDiv(view.Top, TileSize) - 1,
            -FloorDiv(-view.Right, TileSize) + 1, -FloorDiv(-view.Bottom, TileSize) + 1,
            _visible);
        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i >= buildings.Length)
            {
                continue;
            }

            ref readonly var building = ref buildings[i];
            if (_anyFrost && building.Stall == BuildingStall.NetworkShortage)
            {
                Frosted(building, time, sink);
                continue;
            }

            if (_anySink && building.Stall == BuildingStall.NetworkShortage)
            {
                Sinking(building, time, sink);
                continue;
            }

            if (building.DisabledTicks <= 0)
            {
                continue;
            }

            switch (building.DisabledCause)
            {
                case DisableCause.Flood:
                    Flooded(building, time, sink);
                    break;
                case DisableCause.Lava:
                    Scorched(building, time, sink);
                    break;
                case DisableCause.Burial when _storm:
                    Struck(building, time, sink);
                    break;
                case DisableCause.Burial when _flora:
                    Overgrown(building, time, sink);
                    break;
                case DisableCause.Burial:
                    Mound(building, sink);
                    break;
            }
        }
    }

    /// <summary>Kopeček písku nebo sněhu: tři vrstvy, světlejší hrana nahoře.</summary>
    private void Mound(in BuildingInstance building, IQuadSink sink)
    {
        Bounds(building, out int px, out int py, out int width, out int height);
        int mound = Math.Max(6, height * 3 / 5);
        const int layers = 3;
        for (int layer = 0; layer < layers; layer++)
        {
            int inset = width * layer / 7;
            int layerHeight = mound * (layers - layer) / layers;
            var rect = new RectI(px + inset, py + height - layerHeight, width - 2 * inset, layerHeight);
            sink.Fill(rect, layer == 0 ? _moundShade : _mound);
            sink.Fill(new RectI(rect.X, rect.Y, Math.Max(1, rect.Width / 2), 1), _moundLight);
        }
    }

    /// <summary>Voda po okna a vlnky, které se posouvají po hladině.</summary>
    private void Flooded(in BuildingInstance building, float time, IQuadSink sink)
    {
        Bounds(building, out int px, out int py, out int width, out int height);
        int water = Math.Max(4, height * 2 / 5);
        sink.Fill(new RectI(px - 1, py + height - water, width + 2, water + 1), FloodWater * 0.8f);
        for (int row = 0; row < 2; row++)
        {
            int y = py + height - water + 1 + row * (water / 2);
            float shift = (time * 6f + row * 5f + Hash(building.X, building.Y) * 20f) % 8f;
            for (float x = shift - 8f; x < width; x += 8f)
            {
                int wx = px + (int)x;
                int w = Math.Min(3, px + width - wx);
                if (wx >= px && w > 0)
                {
                    sink.Fill(new RectI(wx, y, w, 1), Foam * 0.7f);
                }
            }
        }
    }

    /// <summary>Ztuhlá kůra lávy s pomalu pulzujícími prasklinami.</summary>
    private void Scorched(in BuildingInstance building, float time, IQuadSink sink)
    {
        Bounds(building, out int px, out int py, out int width, out int height);
        int crust = Math.Max(5, height / 2);
        sink.Fill(new RectI(px - 1, py + height - crust, width + 2, crust + 1), Crust);
        for (int k = 0; k < 4; k++)
        {
            float h = Hash(building.X * 17 + k, building.Y * 5 + k);
            float glow = 0.55f + 0.45f * MathF.Sin(time * 1.3f + h * 9f);
            int cx = px + 2 + (int)(h * Math.Max(1, width - 4));
            int cy = py + height - crust + 1 + (int)(Hash(building.Y + k, building.X) * Math.Max(1, crust - 3));
            sink.Fill(new RectI(cx, cy, 1, 2), Magma * glow);
            sink.Fill(new RectI(cx + 1, cy + 1, 2, 1), Magma * (glow * 0.7f));
        }
    }

    /// <summary>Saze po zásahu bleskem a jiskry, které přeskakují.</summary>
    private void Struck(in BuildingInstance building, float time, IQuadSink sink)
    {
        Bounds(building, out int px, out int py, out int width, out int height);
        sink.Fill(new RectI(px, py, width, height), Soot * 0.45f);
        for (int k = 0; k < 3; k++)
        {
            float h = Hash(building.X * 23 + k, building.Y * 11 + k);
            if ((time * 2.5f + h * 7f) % 1f > 0.35f)
            {
                continue; // jiskra skáče, nesvítí pořád
            }

            int sx = px + 1 + (int)(h * Math.Max(1, width - 3));
            int sy = py + 1 + (int)(Hash(building.Y + k, building.X * 3) * Math.Max(1, height / 2));
            sink.Fill(new RectI(sx, sy, 2, 1), Lightning);
            sink.Fill(new RectI(sx + 1, sy + 1, 1, 2), Lightning * 0.7f);
        }
    }

    /// <summary>Úponky flóry od střechy dolů, některé s tyrkysovým světélkem.</summary>
    private void Overgrown(in BuildingInstance building, float time, IQuadSink sink)
    {
        Bounds(building, out int px, out int py, out int width, out int height);
        sink.Fill(new RectI(px, py, width, height), Soot * 0.3f);
        for (int x = 1; x < width - 1; x += 3)
        {
            float h = Hash(building.X * 131 + x, building.Y * 7);
            int length = height / 3 + (int)(h * height * 2 / 3);
            int sway = (int)MathF.Round(MathF.Sin(time * 0.7f + h * 6f));
            for (int y = 0; y < length; y += 2)
            {
                int offset = ((y / 2) % 2 == 0 ? 0 : 1) + sway;
                sink.Fill(new RectI(px + x + offset, py + y, 1, 2), Vine);
            }

            if (h > 0.6f)
            {
                float glow = 0.5f + 0.5f * MathF.Sin(time * 1.6f + h * 11f);
                sink.Fill(new RectI(px + x + sway, py + length, 2, 2), VineGlow * glow);
            }
        }
    }

    /// <summary>Budova bez vztlaku klesá do mraků: chuchvalce přes spodek, tři rychlosti.</summary>
    private void Sinking(in BuildingInstance building, float time, IQuadSink sink)
    {
        var def = _content.Buildings[building.DefIndex];
        if (!DependsOn(def, _sinkNetworks))
        {
            return;
        }

        Bounds(building, out int px, out int py, out int width, out int height);
        sink.Fill(new RectI(px, py, width, height), Soot * 0.35f);
        int band = Math.Max(4, height / 2);
        for (int row = 0; row < 3; row++)
        {
            int y = py + height - band + row * band / 3;
            float shift = (time * (3f + row) + Hash(building.X, building.Y + row) * 12f) % 10f;
            for (float x = shift - 10f; x < width; x += 10f)
            {
                int wx = px + Math.Max(0, (int)x);
                int w = Math.Min(7, px + width - wx);
                if (w > 0)
                {
                    sink.Fill(new RectI(wx, y, w, band / 3 + 1), CloudWisp * (0.55f + row * 0.15f));
                }
            }
        }
    }

    /// <summary>Zamrzlá budova: jinovatka, ledová hrana, rampouchy a třpytky.</summary>
    private void Frosted(in BuildingInstance building, float time, IQuadSink sink)
    {
        var def = _content.Buildings[building.DefIndex];
        if (!DependsOn(def, _frostNetworks))
        {
            return;
        }

        Bounds(building, out int px, out int py, out int width, out int height);
        sink.Fill(new RectI(px, py, width, height), Frost * 0.35f);
        sink.Fill(new RectI(px, py, width, 2), Ice * 0.9f);
        for (int x = 1; x < width - 1; x += 3)
        {
            int length = 2 + (int)(Hash(building.X * 131 + x, building.Y) * 4);
            sink.Fill(new RectI(px + x, py + height - 1, 1, length), Ice * 0.8f);
        }

        for (int k = 0; k < 3; k++)
        {
            float h = Hash(building.X * 7 + k, building.Y * 13 + k);
            float twinkle = 0.5f + 0.5f * MathF.Sin(time * 2.2f + h * 12f);
            int sx = px + 2 + (int)(h * (width - 4));
            int sy = py + 2 + (int)(Hash(building.Y + k, building.X) * (height - 4));
            sink.Fill(new RectI(sx, sy, 1, 1), Rgba.White * twinkle);
        }
    }

    /// <summary>
    /// Pás bouře přes město: tělo ve dvou vrstvách (měkký okraj), proužky
    /// unášené větrem (poloha je hash indexu, posun je čas — žádný stav)
    /// a v bouřkovém pásu blesky.
    /// </summary>
    private void PaintBand(in HazardView view, float time, IQuadSink sink)
    {
        var (moveXd, moveYd) = view.Movement;
        float moveX = (float)moveXd;
        float moveY = (float)moveYd;
        float acrossX = -moveY;
        float acrossY = moveX;
        float centerX = (view.CenterX + 0.5f) * TileSize + moveX * (float)(view.BandOffset * TileSize);
        float centerY = (view.CenterY + 0.5f) * TileSize + moveY * (float)(view.BandOffset * TileSize);
        float length = (float)(view.Radius * 2.2 * TileSize);
        float width = view.BandTiles * TileSize;
        // Tělo pásu: měkké chuchvalce podél pásu. Dřív dva otočené obdélníky —
        // tvrdý okraj, na snímku z bouře zbyla šedá deska přes město.
        int puffs = Math.Max(3, (int)(length / (width * BandPuffSpacing)));
        for (int i = 0; i <= puffs; i++)
        {
            float along = (i / (float)puffs - 0.5f) * length;
            float sway = (Hash(i, 21) - 0.5f) * width * 0.5f + MathF.Sin(time * 0.3f + i) * width * 0.08f;
            float size = width * (1.4f + Hash(i, 22) * 0.6f);
            float x = centerX + acrossX * along + moveX * sway;
            float y = centerY + acrossY * along + moveY * sway;
            sink.Sprite(FxImages.MistId, x - size * 0.5f, y - size * 0.5f, size, size, _mound * BandPuffOpacity);
        }

        // Jádro pásu tmavší — bouře má střed, ne jen závoj.
        for (int i = 0; i < puffs; i++)
        {
            float along = ((i + 0.5f) / puffs - 0.5f) * length * 0.9f;
            float size = width * (0.9f + Hash(i, 23) * 0.4f);
            float x = centerX + acrossX * along;
            float y = centerY + acrossY * along;
            sink.Sprite(FxImages.MistId, x - size * 0.5f, y - size * 0.5f, size, size, _moundShade * BandPuffOpacity);
        }

        if (_storm)
        {
            Lightnings(centerX, centerY, acrossX, acrossY, moveX, moveY, length, width, time, sink);
        }

        float moveRotation = MathF.Atan2(moveY, moveX);
        for (int i = 0; i < Streaks; i++)
        {
            float along = Hash(i, 1) - 0.5f;
            float depth = Hash(i, 2) - 0.5f;
            float speed = 0.6f + Hash(i, 3);
            float drift = (time * speed * 0.35f + Hash(i, 4)) % 1f - 0.5f;
            float x = centerX + acrossX * (along * length) + moveX * ((depth + drift) * width);
            float y = centerY + acrossY * (along * length) + moveY * ((depth + drift) * width);
            int streak = 3 + (int)(Hash(i, 5) * 9);
            var color = (i % 3 == 0 ? _moundLight : _moundShade) * 0.55f;
            sink.SpriteRotated(FxImages.PixelId, x, y, streak, 1f, 0f, 0f, moveRotation, color);
        }
    }

    private static void Lightnings(
        float centerX, float centerY, float acrossX, float acrossY, float moveX, float moveY,
        float length, float width, float time, IQuadSink sink)
    {
        const int Bolts = 7;
        for (int b = 0; b < Bolts; b++)
        {
            float phase = (time * 0.9f + Hash(b, 11)) % 1f;
            if (phase > BoltWindow)
            {
                continue;
            }

            float bright = 1f - phase / BoltWindow;
            float x = centerX + acrossX * ((Hash(b, 12) - 0.5f) * length) + moveX * ((Hash(b, 13) - 0.5f) * width);
            float y = centerY + acrossY * ((Hash(b, 12) - 0.5f) * length) + moveY * ((Hash(b, 13) - 0.5f) * width);

            // Záblesk: mrak kolem blesku se na okamžik rozsvítí — bez něj byl
            // blesk na snímku bílá nitka, kterou oko přehlédlo.
            const float Flash = 96f;
            sink.Sprite(FxImages.MistId, x - Flash * 0.5f, y - Flash * 0.3f, Flash, Flash, Lightning * (bright * 0.35f));
            for (int segment = 0; segment < BoltSegments; segment++)
            {
                float nextX = x + (Hash(b * 7 + segment, 14) - 0.5f) * 18f;
                float nextY = y + 10f + Hash(b, segment) * 8f;
                float dx = nextX - x;
                float dy = nextY - y;
                sink.SpriteRotated(FxImages.PixelId, x, y, MathF.Sqrt(dx * dx + dy * dy), 2f, 0f, 1f, MathF.Atan2(dy, dx), Lightning * bright);
                x = nextX;
                y = nextY;
            }
        }
    }

    private void Bounds(in BuildingInstance building, out int px, out int py, out int width, out int height)
    {
        var def = _content.Buildings[building.DefIndex];
        px = building.X * TileSize;
        py = building.Y * TileSize;
        width = def.FootprintWidth * TileSize;
        height = def.FootprintHeight * TileSize;
    }

    private static bool DependsOn(BuildingDef def, bool[] networks)
    {
        // Indexem, ne foreach: přes rozhraní by se enumerátor alokoval za každou budovu.
        var uses = def.Networks;
        for (int i = 0; i < uses.Count; i++)
        {
            var use = uses[i];
            if (use.Demand > 0 && use.NetworkIndex < networks.Length && networks[use.NetworkIndex])
            {
                return true;
            }
        }

        return false;
    }

    private static float Hash(int index, int salt)
    {
        unchecked
        {
            uint h = (uint)(index * 374761393 + salt * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) / (float)uint.MaxValue;
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
