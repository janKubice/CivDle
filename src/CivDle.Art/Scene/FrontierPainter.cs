using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Obrana (převod MonoGame <c>FrontierRenderer</c>): útočníci jako sprity
/// s ukazatelem zdraví (jen když už něco dostali) a zasažené budovy
/// šrafované rudě. Kdo kde je a co se stalo, drží simulace
/// (<c>Simulation.Frontier</c>); kreslí se jen v režimu obrany a zblízka.
/// </summary>
public sealed class FrontierPainter
{
    /// <summary>Pod tímhle přiblížením se obrana nekreslí.</summary>
    public const float MinZoom = 0.5f;

    private const int TileSize = BuildingGeometry.TileSize;
    private const int BarWidth = 16;

    private static readonly Rgba HealthFull = new(196, 90, 78);
    private static readonly Rgba HealthBack = new Rgba(20, 20, 24) * 0.7f;
    private static readonly Rgba Hit = new Rgba(220, 90, 70) * 0.28f;
    private static readonly Rgba HitEdge = new Rgba(230, 120, 90) * 0.8f;

    private readonly GameContent _content;
    private readonly List<int> _visible = new();

    public FrontierPainter(GameContent content) => _content = content;

    /// <summary>Zásahy budov a útočníci ve výřezu.</summary>
    /// <returns>Kreslilo se něco?</returns>
    public bool Paint(Simulation simulation, RectI view, float zoom, IQuadSink sink)
    {
        if (!simulation.FrontierDefense || zoom < DetailLevel.Scale(MinZoom))
        {
            return false;
        }

        Damage(simulation, view, sink);
        Attackers(simulation, view, sink);
        return true;
    }

    private void Attackers(Simulation simulation, RectI view, IQuadSink sink)
    {
        var attackers = simulation.Frontier.Attackers;
        var defs = _content.Frontier.Attackers;
        for (int i = 0; i < attackers.Length; i++)
        {
            float px = attackers[i].X * TileSize;
            float py = attackers[i].Y * TileSize;
            if (px < view.Left - TileSize || px > view.Right + TileSize || py < view.Top - TileSize || py > view.Bottom + TileSize)
            {
                continue;
            }

            var def = defs[attackers[i].TypeIndex];
            sink.Sprite(def.Sprite, (int)(px - TileSize / 2f), (int)(py - TileSize / 2f), TileSize, TileSize, Rgba.White);

            // Zdraví až po prvním zásahu — plná lišta nad každým by byla šum.
            float fraction = attackers[i].Health / (float)Math.Max(1, def.Health);
            if (fraction < 0.999f)
            {
                int left = (int)(px - BarWidth / 2f);
                int top = (int)(py - TileSize * 0.6f);
                sink.Fill(new RectI(left, top, BarWidth, 3), HealthBack);
                sink.Fill(new RectI(left, top, Math.Max(1, (int)(BarWidth * Math.Clamp(fraction, 0f, 1f))), 3), HealthFull);
            }
        }
    }

    private void Damage(Simulation simulation, RectI view, IQuadSink sink)
    {
        simulation.BuildingsIn(
            FloorDiv(view.Left, TileSize) - 1, FloorDiv(view.Top, TileSize) - 1,
            -FloorDiv(-view.Right, TileSize) + 1, -FloorDiv(-view.Bottom, TileSize) + 1,
            _visible);
        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];

            // Zasypané a zaplavené kreslí HazardPainter, ne šrafování zásahu.
            if (i >= buildings.Length || buildings[i].DisabledTicks <= 0 || buildings[i].DisabledCause != DisableCause.Attack)
            {
                continue;
            }

            var def = _content.Buildings[buildings[i].DefIndex];
            int px = buildings[i].X * TileSize;
            int py = buildings[i].Y * TileSize;
            int width = def.FootprintWidth * TileSize;
            int height = def.FootprintHeight * TileSize;
            sink.Fill(new RectI(px, py, width, height), Hit);
            sink.Fill(new RectI(px, py, width, 2), HitEdge);
            sink.Fill(new RectI(px, py + height - 2, width, 2), HitEdge);
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
