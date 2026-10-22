using CivDle.Core.Galaxy;

namespace CivDle.Logic.Ui.Screens;

/// <summary>
/// Texty a výběry karty světa na mapě galaxie (převod pomocníků MonoGame
/// <c>GalaxyScreen</c>): hvězdy, proč nejde stavět loď, stav obchodní trasy
/// a které trasy jde se světem založit. Pravidla drží
/// <see cref="GalaxySession"/>; tady se jen překládají a vybírají.
/// </summary>
public static class GalaxyText
{
    /// <summary>Hvězdy jako znaky — ★ za splněnou, ☆ za zbývající ze tří (mistrovská navíc).</summary>
    public static string Stars(int earned) =>
        new string('★', Math.Min(earned, 4)) + new string('☆', Math.Max(0, 3 - earned));

    /// <summary>Lokalizační klíč důvodu, proč kolonizační loď nejde založit.</summary>
    public static string BlockerKey(ShipBlocker blocker) => blocker switch
    {
        ShipBlocker.GalaxyClosed => "galaxy.lockedGate",
        ShipBlocker.NotHome => "galaxy.ship.notHome",
        ShipBlocker.NoSpaceport => "galaxy.ship.noSpaceport",
        ShipBlocker.ShipInProgress => "galaxy.ship.busy",
        ShipBlocker.AlreadyColony => "galaxy.colony",
        _ => "galaxy.lockedStars",
    };

    /// <summary>Lokalizační klíč stavu trasy.</summary>
    public static string RouteStatusKey(TradeRouteStatus status) => status switch
    {
        TradeRouteStatus.WaitingForGoods => "galaxy.trade.status.waiting",
        TradeRouteStatus.DestinationFull => "galaxy.trade.status.full",
        TradeRouteStatus.NoPort => "galaxy.trade.status.noport",
        _ => "galaxy.trade.status.running",
    };

    /// <summary>
    /// Trasy, které jde se světem založit: jeho vývoz k ostatním koloniím
    /// a jejich vývoz k němu. Co jde založit, rozhoduje
    /// <see cref="GalaxySession.CanOpenRoute"/>.
    /// </summary>
    public static List<(string From, string To, string Resource)> PossibleRoutes(GalaxySession session, string worldId)
    {
        var result = new List<(string, string, string)>();
        foreach (string other in session.State.Records.Keys.ToList())
        {
            if (other == worldId)
            {
                continue;
            }

            foreach (var (from, to) in new[] { (worldId, other), (other, worldId) })
            {
                var content = session.Contents.For(from);
                foreach (int r in content.World.ExportIndices)
                {
                    string resource = content.Resources[r].Id;
                    if (session.CanOpenRoute(from, to, resource) == TradeBlocker.None)
                    {
                        result.Add((from, to, resource));
                    }
                }
            }
        }

        return result;
    }
}
