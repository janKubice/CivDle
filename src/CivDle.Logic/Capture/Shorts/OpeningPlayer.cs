using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Capture.Shorts;

/// <summary>
/// Náhradní hráč pro časosběr růstu: první minuty kliká na suroviny a staví
/// úvodní budovy u místa startu, výzkum bere nejlevnější, pak nechá město
/// guvernérovi — stejně jako náhradní hráč balančního nástroje
/// (<c>tools/CivDle.Balance/ChallengeRun</c>), jen pro video.
///
/// <para>Proč ne plánované město (<see cref="CityFixture"/>): časosběr „z jedné
/// chatrče velkoměsto" má růst tak, jak roste u hráče — podél cest, čtvrť po
/// čtvrti. Mřížka bloků položená naráz by vypadala jako kulisa.</para>
/// </summary>
public sealed class OpeningPlayer
{
    private static readonly string[] Opening = { "house", "farm", "lumber_camp", "sawmill", "quarry", "house", "house" };

    private readonly Simulation _sim;
    private readonly GameContent _content;
    private readonly List<(int X, int Y, int Resource)> _nodes;
    private readonly int _startX;
    private readonly int _startY;
    private readonly double _clickSeconds;
    private long _ticks;
    private int _opening;

    /// <param name="clickSeconds">Jak dlouho hráč kliká a staví sám; pak jen výzkum a guvernér.</param>
    public OpeningPlayer(Simulation sim, int startX, int startY, double clickSeconds = 600)
    {
        _sim = sim;
        _content = sim.Content;
        _startX = startX;
        _startY = startY;
        _clickSeconds = clickSeconds;
        _nodes = NodesAround(sim, _content, startX, startY);
    }

    /// <summary>Kolik herních sekund už odehrál.</summary>
    public double Seconds => _ticks / Simulation.TicksPerSecond;

    /// <summary>Odehraje daný počet tiků: každou herní sekundu kliky, občas stavba a výzkum.</summary>
    public void Play(int ticks)
    {
        int perSecond = (int)Simulation.TicksPerSecond;
        for (int i = 0; i < ticks; i++)
        {
            if (_ticks % perSecond == 0)
            {
                long second = _ticks / perSecond;
                if (second < _clickSeconds)
                {
                    Click();
                    if (second % 5 == 0)
                    {
                        BuildOpening();
                    }
                }

                if (second % 30 == 0)
                {
                    ResearchCheapest();
                }
            }

            _sim.Tick();
            _ticks++;
        }
    }

    private static List<(int X, int Y, int Resource)> NodesAround(Simulation sim, GameContent content, int x, int y)
    {
        var nodes = new List<(int X, int Y, int Resource, int Distance)>();
        for (int dy = -25; dy <= 25; dy++)
        {
            for (int dx = -25; dx <= 25; dx++)
            {
                if (content.Biomes[sim.BiomeAt(x + dx, y + dy)].ClickYield is { } yield)
                {
                    nodes.Add((x + dx, y + dy, yield.ResourceIndex, dx * dx + dy * dy));
                }
            }
        }

        return nodes.OrderBy(n => n.Distance).Select(n => (n.X, n.Y, n.Resource)).ToList();
    }

    /// <summary>Tři kliky za sekundu na surovinu, které je poměrně nejméně.</summary>
    private void Click()
    {
        for (int click = 0; click < 3; click++)
        {
            var wanted = _nodes.Select(n => n.Resource).Distinct()
                .OrderBy(r => _sim.GetResource(r) / Math.Max(1, _sim.GetStorageCap(r)));
            foreach (int resource in wanted)
            {
                if (_sim.GetResource(resource) >= _sim.GetStorageCap(resource) - 1)
                {
                    continue;
                }

                int node = _nodes.FindIndex(n => n.Resource == resource && _sim.NodeChargesLeft(n.X, n.Y) > 0);
                if (node >= 0 && _sim.TryHarvest(_nodes[node].X, _nodes[node].Y, out _, out _))
                {
                    break;
                }
            }
        }
    }

    /// <summary>Úvodní budovy po jedné, jak na ně má.</summary>
    private void BuildOpening()
    {
        if (_opening >= Opening.Length)
        {
            return;
        }

        int def = _content.Buildings.IndexOf(Opening[_opening]);
        if (def < 0)
        {
            _opening++;
            return;
        }

        if (_sim.IsBuildingBuildable(def) && _sim.CanAfford(def) && PlaceNear(def))
        {
            _opening++;
        }
    }

    private bool PlaceNear(int def)
    {
        for (int r = 2; r < 24; r++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r
                        && _sim.CanPlace(def, _startX + dx, _startY + dy) == PlacementResult.Ok
                        && _sim.TryPlaceBuilding(def, _startX + dx, _startY + dy) == PlacementResult.Ok)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private void ResearchCheapest()
    {
        int best = -1;
        double bestCost = double.MaxValue;
        for (int t = 0; t < _content.Techs.Count; t++)
        {
            if (_sim.CanResearch(t) == PlacementResult.Ok && _sim.TotalResearchCost(t) < bestCost)
            {
                bestCost = _sim.TotalResearchCost(t);
                best = t;
            }
        }

        if (best >= 0)
        {
            _sim.TryResearch(best);
        }
    }
}
