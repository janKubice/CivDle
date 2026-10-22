using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui;

/// <summary>
/// Vyzvednutí nasnímané šablony (převod <c>CollectCapturedTemplate</c>
/// z MonoGame <c>GameplayScreen</c>). Nástroj mapy jen řekne „hráč dotáhl
/// obdélník"; pojmenování a uložení do profilu patří sem — nástroj neví,
/// kam se šablony ukládají, a vědět nemá.
/// </summary>
public static class TemplateCapture
{
    /// <summary>
    /// Vyzvedne obdélník z nástroje a uloží z něj šablonu do profilu.
    /// Prázdný výběr se neukládá — seznam plný nul by byl jen nepořádek.
    /// </summary>
    /// <param name="message">Hláška pro hráče (uloženo / prázdný výběr).</param>
    /// <param name="color">Barva hlášky.</param>
    /// <returns>
    /// Stav: <see cref="Outcome.None"/> (nic se nenasnímalo),
    /// <see cref="Outcome.Empty"/>, nebo <see cref="Outcome.Saved"/> — pak se
    /// profil změnil a volající ho má uložit.
    /// </returns>
    public static Outcome TryCollect(
        MapTools tools, Simulation simulation, GameContent content, Localization loc, PlayerProfile profile,
        out string message, out Rgba color)
    {
        message = string.Empty;
        color = UiPalette.Text;
        if (!tools.TryTakeCapturedArea(out var area))
        {
            return Outcome.None;
        }

        var template = TemplateTool.Capture(
            simulation, content,
            loc.Format("templates.defaultName", profile.Templates.Count + 1),
            area.X, area.Y, area.X + area.Width - 1, area.Y + area.Height - 1);
        if (template.IsEmpty)
        {
            message = loc["toast.templateEmpty"];
            color = UiPalette.TextBright;
            return Outcome.Empty;
        }

        profile.Templates.Add(template.ToSaved());
        message = loc.Format("toast.templateSaved", template.Buildings.Count);
        color = UiPalette.Good;
        return Outcome.Saved;
    }

    /// <summary>Jak dopadlo vyzvednutí.</summary>
    public enum Outcome
    {
        None,
        Empty,
        Saved,
    }
}
