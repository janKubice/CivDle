using CivDle.Core;
using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Ui.Hud;

/// <summary>Hlavní cíl panelu „co teď": nadpis, návod, pokrok a co tlačítko „Ukaž mi" otevře.</summary>
/// <param name="CaptionKey">Nadpis karty (<c>hud.objective</c>, <c>hud.bigGoal</c>).</param>
/// <param name="Name">Jméno cíle.</param>
/// <param name="Hint">Věta „jak na to" — bez ní hráč ví co, ale ne kudy.</param>
/// <param name="Condition">Podmínka, jejíž pokrok se ukazuje.</param>
/// <param name="Focus">Kam ukázat; <see cref="FocusKind.None"/> = bez tlačítka.</param>
/// <param name="IsGuide">Krok průvodce (s tlačítkem „Přeskočit průvodce").</param>
public sealed record ObjectiveHeadline(
    string CaptionKey, string Name, string Hint, GoalCondition Condition, FocusHint Focus, bool IsGuide);

/// <summary>Vedlejší cíl pod hlavním: jméno, podmínka, bublina.</summary>
public sealed record ObjectiveSideGoal(string Name, GoalCondition Condition, string Tooltip);

/// <summary>Obsah panelu cílů v jednom okamžiku (staví se znovu jen při změně).</summary>
/// <param name="Headline">Hlavní cíl; <c>null</c>, když není co ukázat.</param>
/// <param name="SideGoals">Vedlejší cíle (nejvýš <see cref="Objectives.MaxSideGoals"/>).</param>
/// <param name="ScenarioOutcomeKey">Výsledek scénáře (<c>scenario.won</c>/<c>lost</c>); <c>null</c> = běží.</param>
/// <param name="ScenarioTimed">Scénář s limitem — panel ukazuje odpočet.</param>
public sealed record ObjectivePanel(
    ObjectiveHeadline? Headline,
    IReadOnlyList<ObjectiveSideGoal> SideGoals,
    string? ScenarioOutcomeKey,
    bool ScenarioTimed);

/// <summary>
/// Co ukázat v panelu „co teď" — převod obsahu MonoGame <c>ObjectiveTracker</c>.
///
/// <para>Vzniklo z hráčovy zpětné vazby „nevím, co po mně hra chce". Hráč
/// vždycky vidí <b>jednu</b> další věc: zadání scénáře, jinak krok průvodce,
/// jinak první běžící úkol (Velký cíl s vlastním nadpisem). Dokud vede
/// průvodce, vedlejší úkoly se neukazují — „průvodce chce 12 dřeva, úkol 15,
/// co teď?" mátlo.</para>
///
/// <para>Přestavuje se jen při změně (<see cref="NeedsRebuild"/>); pokrok se
/// dopisuje každý snímek (<see cref="Progress"/>).</para>
/// </summary>
public sealed class Objectives
{
    /// <summary>Kolik vedlejších cílů panel nejvýš ukáže.</summary>
    public const int MaxSideGoals = 2;

    private bool _dirty = true;
    private int _builtForStep = -1;
    private ScenarioOutcome _builtForOutcome = ScenarioOutcome.Running;

    /// <summary>Obsah se změnil (splněný úkol, Vzestup) — přestavět při dalším snímku.</summary>
    public void MarkDirty() => _dirty = true;

    /// <summary>
    /// Je potřeba panel přestavět? Krok průvodce i konec scénáře se mění
    /// v simulaci, ne kliknutím v UI — panel si je hlídá sám.
    /// </summary>
    public bool NeedsRebuild(Simulation sim) =>
        _dirty || _builtForStep != sim.TutorialStep || _builtForOutcome != sim.ScenarioResult;

    /// <summary>Sestaví obsah panelu a zapamatuje si, pro jaký stav.</summary>
    public ObjectivePanel Build(GameContent content, Localization loc, Simulation sim)
    {
        _dirty = false;
        _builtForStep = sim.TutorialStep;
        _builtForOutcome = sim.ScenarioResult;

        var side = new List<ObjectiveSideGoal>();

        // Zadání scénáře je nade vším: jediný cíl, který má konec.
        if (sim.Scenario is { } scenario)
        {
            var brief = new ObjectiveHeadline(
                "hud.objective",
                loc[scenario.NameKey],
                loc.Format("scenarios.goal", GoalText.Of(scenario.Goal, loc)),
                scenario.Goal,
                FocusHint.None,
                IsGuide: false);
            string? outcome = sim.ScenarioResult switch
            {
                ScenarioOutcome.Won => "scenario.won",
                ScenarioOutcome.Lost => "scenario.lost",
                _ => null,
            };
            return new ObjectivePanel(brief, side, outcome, outcome is null && scenario.HasTimeLimit);
        }

        if (sim.CurrentTutorialStep is { } step)
        {
            // Práh Vzestupu se do textu dosazuje: napsané číslo se rozešlo s daty.
            var guide = new ObjectiveHeadline(
                "hud.objective",
                loc[step.NameKey],
                loc.Format(step.HintKey, sim.AscensionRequirement()),
                step.Condition,
                step.Focus,
                IsGuide: true);
            return new ObjectivePanel(guide, side, null, false);
        }

        // Jen běžící úkoly: přerostlé úvodní ani skryté Velké cíle sem nepatří.
        var pending = new List<QuestDef>();
        for (int i = 0; i < content.Quests.Count && pending.Count <= MaxSideGoals; i++)
        {
            if (sim.IsQuestActive(i))
            {
                pending.Add(content.Quests[i]);
            }
        }

        ObjectiveHeadline? headline = null;
        int firstSide = 0;
        if (pending.Count > 0)
        {
            var main = pending[0];
            headline = new ObjectiveHeadline(
                main.Group == QuestGroup.Late ? "hud.bigGoal" : "hud.objective",
                loc[main.NameKey],
                loc[main.DescriptionKey],
                main.Condition,
                FocusHint.None,
                IsGuide: false);
            firstSide = 1;
        }

        for (int i = firstSide; i < pending.Count && side.Count < MaxSideGoals; i++)
        {
            side.Add(new ObjectiveSideGoal(
                loc[pending[i].NameKey],
                pending[i].Condition,
                loc[pending[i].DescriptionKey] + '\n'
                    + loc.Format("panel.reward", CostFormat.Line(content, loc, pending[i].Reward))));
        }

        // Nekonečný úkol jen tehdy, když by panel jinak zůstal poloprázdný.
        if (side.Count < MaxSideGoals)
        {
            long target = sim.DynamicQuestTarget;
            var dynamic = content.QuestsDynamic;
            side.Add(new ObjectiveSideGoal(
                loc.Format("quest.dynamic", target),
                new GoalCondition(dynamic.BaseCondition.Kind, dynamic.BaseCondition.Param, target),
                loc.Format("quest.dynamic.desc", target)));
        }

        return new ObjectivePanel(headline, side, null, false);
    }

    /// <summary>Pokrok podmínky: kolik z kolika (ořezané na cíl) a podíl 0–1.</summary>
    public static (long Current, long Target, double Fraction) Progress(Simulation sim, GoalCondition condition)
    {
        long current = Math.Min(sim.EvaluateMetric(condition.Kind, condition.Param), condition.Target);
        double fraction = condition.Target > 0 ? current / (double)condition.Target : 1.0;
        return (current, condition.Target, Math.Clamp(fraction, 0.0, 1.0));
    }

    /// <summary>Odpočet scénáře s limitem („zbývá 12 min").</summary>
    public static string ScenarioTimeLeft(Localization loc, Simulation sim) =>
        loc.Format("scenario.timeLeft", DurationFormat.Human(sim.ScenarioSecondsLeft));
}

/// <summary>
/// Cíl scénáře slovy. Tentýž cíl se ukazuje při výběru výzvy i celou hru
/// v rohu — kdyby si ho každé místo skládalo po svém, slibovalo by menu něco
/// jiného, než co hra počítá.
/// </summary>
public static class GoalText
{
    /// <summary>Podmínka jako věta pro hráče.</summary>
    public static string Of(GoalCondition goal, Localization loc) => goal.Kind switch
    {
        MetricKind.Population => loc.Format("goal.population", Numbers.Format(goal.Target)),
        MetricKind.TotalBuildings => loc.Format("goal.buildings", Numbers.Format(goal.Target)),
        MetricKind.DefenceWaves => loc.Format("goal.waves", Numbers.Format(goal.Target)),
        _ => loc.Format("goal.generic", goal.Kind.ToString(), Numbers.Format(goal.Target)),
    };
}

/// <summary>Texty pravidel výzev (obrazovka Výzev, Nová hra+).</summary>
public static class ScenarioText
{
    /// <summary>
    /// Lokalizační klíč pravidla (<c>scenarios.rule.noRoads</c>). Z názvu výčtu,
    /// ne z ručního seznamu: nové pravidlo tak nemůže zůstat bez popisu tiše —
    /// chybějící klíč odhalí test lokalizace.
    /// </summary>
    public static string RuleKey(ScenarioRule rule)
    {
        string name = rule.ToString();
        return $"scenarios.rule.{char.ToLowerInvariant(name[0])}{name.Substring(1)}";
    }
}
