using CivDle.Core.Sim;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Kresba lidí ve městě (převod kreslení MonoGame <c>AgentSystem.Draw</c>):
/// chodci lehce poskakují, vozíky drncají, loďky se houpou na vlnách, kdo
/// postává, přenáší váhu z nohy na nohu, rybář pokyvuje s prutem — bez
/// pohybu by z nich byly cedule. Kotva je u nohou, kdo jde doleva, dívá se
/// doleva.
/// </summary>
public sealed class AgentPainter
{
    private readonly (int Width, int Height)[] _sizes = new (int, int)[5];

    public AgentPainter(SpriteCatalog sprites)
    {
        for (int kind = 0; kind < _sizes.Length; kind++)
        {
            if (sprites.Get(SpriteId((AgentKind)kind)) is { } image)
            {
                _sizes[kind] = (image.Width, image.Height);
            }
        }
    }

    /// <summary>Sprite druhu chodce.</summary>
    public static string SpriteId(AgentKind kind) => kind switch
    {
        AgentKind.Person or AgentKind.Idler => "agent.person",
        AgentKind.Fisherman => "agent.fisherman",
        AgentKind.Boat => "agent.boat",
        _ => "agent.cart",
    };

    /// <summary>Všichni lidé, vozíky a loďky u kamery.</summary>
    public void Paint(Agents agents, IQuadSink sink)
    {
        for (int i = 0; i < agents.Count; i++)
        {
            ref readonly var agent = ref agents[i];
            var (width, height) = _sizes[(int)agent.Kind];
            if (width == 0)
            {
                continue;
            }

            float bob = agent.Kind switch
            {
                AgentKind.Person => MathF.Abs(MathF.Sin(agent.Phase * 8f)) * 1.5f,
                AgentKind.Idler => MathF.Sin(agent.Phase * 1.6f) * 0.7f,
                AgentKind.Fisherman => MathF.Sin(agent.Phase * 1.1f) * 0.5f,
                AgentKind.Boat => MathF.Sin(agent.Phase * 2.2f) * 1.6f,
                _ => MathF.Sin(agent.Phase * 14f) * 0.6f,
            };

            sink.Sprite(SpriteId(agent.Kind), agent.X - width * 0.5f, agent.Y - bob - height, width, height, Rgba.White, agent.FaceLeft);
        }
    }
}

/// <summary>
/// Vyšlapané stezky (převod MonoGame <c>WornPathRenderer</c>): kudy lidé
/// chodí mimo cesty, tam zem zhnědne — cesta vzniká chůzí, ne stavbou. Pod
/// budovou ani pod silnicí se nekreslí.
///
/// <para><b>Oproti MonoGame:</b> prochází se stopy (nejvýš
/// <see cref="FootfallMap.MaxCells"/>), ne každá dlaždice výřezu — z dálky
/// je dlaždic desítky tisíc a stop pár set.</para>
/// </summary>
public static class WornPathPainter
{
    /// <summary>Barva vyšlapané hlíny.</summary>
    public static readonly Rgba Trodden = new(122, 104, 76);

    /// <summary>Nejsilnější krytí stezky.</summary>
    public const float MaxAlpha = 0.38f;

    /// <summary>Od jakého opotřebení je stezka vidět.</summary>
    public const float Visible = 0.12f;

    private const int TileSize = BuildingGeometry.TileSize;

    /// <summary>Krytí stezky podle opotřebení (pod prahem nic).</summary>
    public static float Alpha(float wear)
    {
        if (wear < Visible)
        {
            return 0f;
        }

        return Math.Clamp((wear - Visible) / (1f - Visible), 0f, 1f) * MaxAlpha;
    }

    /// <summary>Stezky ve výřezu.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <returns>Kolik dlaždic stezky se nakreslilo.</returns>
    public static int Paint(FootfallMap footfall, Simulation simulation, RectI view, IQuadSink sink)
    {
        int minX = FloorDiv(view.Left, TileSize);
        int minY = FloorDiv(view.Top, TileSize);
        int maxX = -FloorDiv(-view.Right, TileSize);
        int maxY = -FloorDiv(-view.Bottom, TileSize);
        int painted = 0;
        foreach (var pair in footfall)
        {
            if (pair.Value < Visible)
            {
                continue;
            }

            FootfallMap.TileOf(pair.Key, out int x, out int y);
            if (x < minX || x > maxX || y < minY || y > maxY || simulation.IsOccupied(x, y) || simulation.HasRoadAt(x, y))
            {
                continue;
            }

            sink.Fill(new RectI(x * TileSize, y * TileSize, TileSize, TileSize), Trodden * Alpha(pair.Value));
            painted++;
        }

        return painted;
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
