using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Megastruktury, které něco dělají (převod MonoGame <c>SpectacleRenderer</c>):
/// z kosmodromu startují rakety, urychlovač bliskne, orbitální prstenec
/// pulzuje, huť vyšlehne, maják se nadechne. Div se stavěl desítky minut —
/// tohle z něj dělá místo, kam se vyplatí koukat i potom.
///
/// <para><b>Nic si nepamatuje:</b> fáze podívané je čistá funkce herního
/// času a polohy budovy — nic se neukládá a po načtení savu se nic
/// nerozsynchronizuje. Rozestavěná megastruktura mlčí. Který efekt a jak
/// často, je v datech (<c>spectacle</c> v buildings.json); tady je jen jak
/// to nakreslit (behavior-ID z data-driven-content.md).</para>
///
/// <para><b>Oproti MonoGame:</b> budovy se hledají indexem ve výřezu (s
/// rezervou dolů na stoupající raketu), ne průchodem celého města, a posun
/// rozvrhu je deterministický hash (MonoGame <c>HashCode.Combine</c> se
/// mezi spuštěními liší).</para>
/// </summary>
public sealed class SpectaclePainter
{
    /// <summary>Pod tímhle přiblížením je podívaná pár pixelů — nemá smysl ji kreslit.</summary>
    public const float MinZoom = 0.5f;

    /// <summary>Jak dlouho jeden výstup trvá (s); zbytek intervalu je klid.</summary>
    public const float ShowSeconds = 2.6f;

    /// <summary>O kolik dlaždic pod výřez se ještě hledá (raketa stoupá 620 pixelů).</summary>
    private const int MarginBelowTiles = 40;

    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly List<int> _visible = new();

    public SpectaclePainter(GameContent content) => _content = content;

    /// <summary>Kreslí podívané dostavěných megastruktur ve výřezu (aditivně).</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <returns>Kolik podívaných zrovna hraje.</returns>
    public int Paint(Simulation simulation, RectI view, float zoom, IQuadSink sink)
    {
        if (zoom < DetailLevel.Scale(MinZoom))
        {
            return 0;
        }

        double now = simulation.TickCount / (double)Simulation.TicksPerSecond;
        simulation.BuildingsIn(
            FloorDiv(view.Left, TileSize) - 2, FloorDiv(view.Top, TileSize) - 2,
            FloorDiv(view.Right, TileSize) + 2, FloorDiv(view.Bottom, TileSize) + MarginBelowTiles,
            _visible);

        int playing = 0;
        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i >= buildings.Length)
            {
                continue;
            }

            ref readonly var building = ref buildings[i];
            var def = _content.Buildings[building.DefIndex];
            if (def.Spectacle is not { } spectacle || !building.IsComplete)
            {
                continue; // staveniště mlčí — podívaná je odměna za dostavbu
            }

            // Posun podle polohy: dvě stejné budovy vedle sebe nestartují naráz.
            double phase = (now + Offset(building.X, building.Y, spectacle.IntervalSeconds)) % spectacle.IntervalSeconds;
            if (phase > ShowSeconds)
            {
                continue;
            }

            float t = (float)(phase / ShowSeconds);
            int width = def.FootprintWidth * TileSize;
            int height = def.FootprintHeight * TileSize;
            float centerX = building.X * TileSize + width * 0.5f;
            float centerY = building.Y * TileSize + height * 0.5f;
            Draw(spectacle.Effect, centerX, centerY, width, height, t, sink);
            playing++;
        }

        return playing;
    }

    /// <summary>Kdy která budova hraje — deterministicky z polohy (0 až interval).</summary>
    public static double Offset(int tileX, int tileY, double interval)
    {
        unchecked
        {
            uint h = (uint)(tileX * 374761393 + tileY * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return h % 1000 / 1000.0 * interval;
        }
    }

    private static void Draw(SpectacleEffect effect, float x, float y, int width, int height, float t, IQuadSink sink)
    {
        switch (effect)
        {
            case SpectacleEffect.RocketLaunch: RocketLaunch(x, y, height, t, sink); break;
            case SpectacleEffect.ParticleBeam: ParticleBeam(x, y, width, t, sink); break;
            case SpectacleEffect.RingPulse: RingPulse(x, y, width, t, sink); break;
            case SpectacleEffect.ForgeFlare: ForgeFlare(x, y, height, t, sink); break;
            case SpectacleEffect.SpireBeacon: SpireBeacon(x, y, height, t, sink); break;
        }
    }

    /// <summary>Start rakety: první třetina je odpal na zemi, zbytek stoupání s vlečkou.</summary>
    private static void RocketLaunch(float x, float y, int height, float t, IQuadSink sink)
    {
        const float IgnitionPart = 0.28f;
        if (t < IgnitionPart)
        {
            float glow = 1f - t / IgnitionPart;
            int size = (int)(height * (0.5f + 0.4f * glow));
            sink.Fill(new RectI((int)x - size / 2, (int)(y - size / 4), size, size / 2), new Rgba(255, 170, 70) * (0.55f * glow));
            return;
        }

        float rise = (t - IgnitionPart) / (1f - IgnitionPart);
        float fade = 1f - rise * rise;
        float rocketY = y - rise * 620f;

        // Vlečka: pár kotoučů kouře pod raketou, řidších směrem dolů.
        for (int i = 1; i <= 5; i++)
        {
            float trailY = rocketY + i * 26f;
            if (trailY > y)
            {
                break;
            }

            int puff = 6 + i;
            sink.Fill(new RectI((int)x - puff / 2, (int)trailY, puff, puff), new Rgba(255, 190, 120) * (0.30f * fade / i));
        }

        sink.Fill(new RectI((int)x - 2, (int)rocketY - 8, 4, 12), Rgba.White * fade);
        sink.Fill(new RectI((int)x - 3, (int)rocketY + 4, 6, 8), new Rgba(255, 200, 110) * fade);
    }

    /// <summary>Urychlovač: prstenec se rozsvítí a na vrcholu bliskne.</summary>
    private static void ParticleBeam(float x, float y, int width, float t, IQuadSink sink)
    {
        float power = MathF.Sin(t * MathF.PI);
        int radius = (int)(width * 0.45f);
        var glow = new Rgba(140, 245, 210) * (0.45f * power);
        sink.Fill(new RectI((int)x - radius, (int)y - 2, radius * 2, 4), glow);
        sink.Fill(new RectI((int)x - 2, (int)y - radius, 4, radius * 2), glow);

        // Záblesk na vrcholu — ten okamžik, kvůli kterému se hráč otočí.
        if (power > 0.85f)
        {
            int flash = (int)(width * 1.1f * (power - 0.85f) / 0.15f);
            sink.Fill(new RectI((int)x - flash / 2, (int)y - flash / 2, flash, flash), new Rgba(220, 255, 245) * 0.5f);
        }
    }

    /// <summary>Orbitální prstenec: kruhová vlna, která se rozjede přes okolí (obrys, ne výplň).</summary>
    private static void RingPulse(float x, float y, int width, float t, IQuadSink sink)
    {
        float fade = 1f - t;
        int size = (int)(width * (0.6f + t * 4.5f));
        var color = new Rgba(120, 220, 255) * (0.4f * fade);
        int left = (int)x - size / 2;
        int top = (int)y - size / 4;
        sink.Fill(new RectI(left, top, size, 2), color);
        sink.Fill(new RectI(left, top + size / 2, size, 2), color);
        sink.Fill(new RectI(left, top, 2, size / 2), color);
        sink.Fill(new RectI(left + size - 2, top, 2, size / 2), color);
    }

    /// <summary>Huť světa: výšleh roztaveného kovu z komína.</summary>
    private static void ForgeFlare(float x, float y, int height, float t, IQuadSink sink)
    {
        float power = MathF.Sin(t * MathF.PI);
        int flame = (int)(height * 0.8f * power);
        if (flame < 2)
        {
            return;
        }

        int top = (int)(y - height * 0.4f) - flame;
        sink.Fill(new RectI((int)x - 4, top, 8, flame), new Rgba(255, 140, 60) * (0.55f * power));
        sink.Fill(new RectI((int)x - 2, top, 4, flame), new Rgba(255, 230, 160) * (0.6f * power));
    }

    /// <summary>Maják: pomalé nadechnutí světla na vrcholu věže.</summary>
    private static void SpireBeacon(float x, float y, int height, float t, IQuadSink sink)
    {
        float power = MathF.Sin(t * MathF.PI);
        int size = (int)(height * (0.3f + 0.35f * power));
        float top = y - height * 0.45f;
        sink.Fill(new RectI((int)x - size / 2, (int)top - size / 2, size, size), new Rgba(255, 225, 150) * (0.35f * power));
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
