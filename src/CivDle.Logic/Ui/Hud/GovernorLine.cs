using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui.Hud;

/// <summary>
/// Řádek „co guvernér dělá" pod lištou surovin (převod
/// <c>RefreshGovernorLine</c>).
///
/// <para>Guvernér hlásí stav jednou za kolo auto-stavby a mezi koly bývá
/// „nic". Řádek proto drží poslední hlášení <see cref="HoldTicks"/> tiků —
/// jinak by blikal. Toast přijde jednou a zmizí; tenhle řádek visí, dokud
/// stav trvá, a bublina radí, jak z toho ven.</para>
/// </summary>
public sealed class GovernorLine
{
    /// <summary>Jak dlouho drží řádek poslední hlášení (tiky, 6 s).</summary>
    public static readonly long HoldTicks = (long)(Simulation.TicksPerSecond * 6);

    private GovernorStatus _shown = GovernorStatus.Idle;
    private long _seenTick;

    /// <summary>Stav, který řádek právě ukazuje.</summary>
    public GovernorStatus Shown => _shown;

    /// <summary>Obnoví řádek podle simulace (volá se každý snímek, levné).</summary>
    public HudLine Update(GameContent content, Localization loc, Simulation simulation)
    {
        var status = simulation.GovernorStatus;
        long tick = simulation.TickCount;
        if (status.Activity != GovernorActivity.Idle)
        {
            _shown = status;
            _seenTick = tick;
        }
        else if (tick - _seenTick > HoldTicks || tick < _seenTick)
        {
            _shown = GovernorStatus.Idle; // „tick < seen": Vzestup vynuloval čas
        }

        string line = GovernorStatusText.Line(content, loc, _shown);
        if (line.Length == 0)
        {
            return HudLine.Hidden;
        }

        var color = GovernorStatusText.NeedsPlayer(_shown)
            ? UiPalette.Warn
            : _shown.Activity == GovernorActivity.Building ? UiPalette.Good : UiPalette.TextDim;
        return new HudLine(line, color, GovernorStatusText.Hint(loc, _shown));
    }
}
