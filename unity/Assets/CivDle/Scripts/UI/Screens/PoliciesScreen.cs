#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Guvernér a politiky růstu (převod MonoGame <c>PoliciesScreen</c>):
    /// co guvernér dělá a proč, míra vylepšování, zaměření růst ↔ kvalita,
    /// kategorie, rezerva, slučování; pod tím politiky (zap/vyp) a styly
    /// čtvrtí. Zapnutá politika hned mění auto-stavbu i plnění zón.
    ///
    /// <para>Jen volá příkazy simulace; pravidla (co je odemčené, co smí
    /// guvernér stavět) jsou v ní.</para>
    /// </summary>
    public sealed class PoliciesScreen : DialogScreen
    {
        private const float PanelWidth = 520f;

        /// <summary>Kolik bodů plánu se ukáže — víc by z přehledu udělalo výpis.</summary>
        private const int PlanLines = 3;

        /// <summary>Zaměření guvernéra jako táhlo: od „jen růst" po „jen kvalita".</summary>
        private static readonly GovernorFocus[] FocusSteps =
        {
            GovernorFocus.Growth,
            GovernorFocus.MostlyGrowth,
            GovernorFocus.Balanced,
            GovernorFocus.MostlyQuality,
            GovernorFocus.Quality,
        };

        private static readonly int[] ReserveSteps = { 0, 10, 25, 50, 75 };

        private readonly Simulation _simulation;

        public PoliciesScreen(UiContext ui, Simulation simulation)
            : base(ui, PanelWidth)
        {
            _simulation = simulation;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["policy.title"]);
            var list = RememberScroll(560f);
            GovernorSection(list);
            var policies = Ui.Content.Policies;
            for (int i = 0; i < policies.Count; i++)
            {
                PolicyCard(list, i);
            }

            if (Ui.Content.Districts.Styles.Count > 0 && Ui.Content.Districts.Types.Count > 0)
            {
                StylesSection(list);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private void GovernorSection(VisualElement parent)
        {
            var loc = Ui.Loc;
            var sim = _simulation;
            var box = Card(parent);
            Header(box, loc["hud.governor"]).style.marginTop = 0f;

            // Co guvernér právě dělá — auto-stavba běží i před odemčením správy
            // vylepšení, takže stav patří nad zámek.
            var status = sim.GovernorStatus;
            string line = GovernorStatusText.Line(Ui.Content, loc, status);
            if (line.Length > 0)
            {
                Line(box, line, GovernorStatusText.NeedsPlayer(status) ? UiPalette.Warn : UiPalette.TextBright);
                Line(box, GovernorStatusText.Hint(loc, status), UiPalette.TextDim);
            }

            AddPlan(box);

            // Výzkum si guvernér vybírá jen na požádání — strom je hráčova volba.
            bool research = sim.Plan.ChoosesResearch;
            SmallButton(box, loc.Format("governor.research", loc[research ? "common.on" : "common.off"]), () =>
            {
                sim.Plan.SetChoosesResearch(!sim.Plan.ChoosesResearch);
                Rebuild();
            }, tooltip: loc["governor.researchDesc"]).style.alignSelf = Align.FlexStart;

            if (!sim.IsGovernorUnlocked)
            {
                Line(box, loc["governor.locked"], UiPalette.TextDim);
                return;
            }

            Line(box, loc["governor.desc"], LightGray);

            // Tempo výstavby černé na bílém: zrychlení z upgradů je jinak vidět
            // jen „nějak rychleji" a hráč nepozná, jestli se bonus projevil.
            Line(box, loc.Format("governor.pace",
                (sim.AutoBuildInterval / (double)Simulation.TicksPerSecond).ToString("0.#"), sim.AutoBuildBudget), UiPalette.Accent);
            Line(box, loc.Format("governor.level", loc[$"governor.level{sim.AutoUpgradeLevel}"]),
                sim.AutoUpgradeLevel > 0 ? UiPalette.Good : LightGray);

            var levels = ChipRow(box);
            for (int level = 0; level <= Simulation.MaxAutoUpgradeLevel; level++)
            {
                int captured = level;
                bool unlocked = level <= sim.MaxUnlockedAutoUpgradeLevel;

                // Zamčený stupeň musí být poznat pozadím, ne jen zašedlým textem.
                Chip(levels, unlocked ? level.ToString() : "×", sim.AutoUpgradeLevel == level, () =>
                {
                    sim.SetAutoUpgradeLevel(captured);
                    Rebuild();
                }, 44f, unlocked ? UiPalette.Panel : UiPalette.PanelDeep, unlocked ? UiPalette.Text : UiPalette.TextDim);
            }

            FocusRow(box);
            CategoryRows(box);

            // U zamčeného stupně musí být vidět, ČÍM se odemkne.
            if (sim.MaxUnlockedAutoUpgradeLevel < Simulation.MaxAutoUpgradeLevel)
            {
                Line(box, loc[sim.MaxUnlockedAutoUpgradeLevel < 2 ? "governor.locked2" : "governor.locked3"], UiPalette.TextDim);
            }

            Reserve(box);

            // Automatické slučování je vlastní přepínač, ne další stupeň: mění
            // půdorys města a je nevratné.
            if (!sim.IsAutoMergeUnlocked)
            {
                Line(box, loc["governor.mergeLocked"], UiPalette.TextDim).style.marginTop = 8f;
                return;
            }

            Line(box, loc["governor.mergeDesc"], LightGray).style.marginTop = 8f;
            SmallButton(box, loc.Format("governor.merge", loc[sim.AutoMerge ? "common.on" : "common.off"]), () =>
            {
                sim.SetAutoMerge(!sim.AutoMerge);
                Rebuild();
            }, tooltip: loc["tip.governorMerge"]).style.alignSelf = Align.FlexStart;
        }

        /// <summary>
        /// Plán guvernéra: co město teď nejvíc potřebuje a čím to řeší. Stav
        /// říká, <em>co</em> guvernér dělá; plán říká <em>proč</em>.
        /// </summary>
        private void AddPlan(VisualElement box)
        {
            var loc = Ui.Loc;
            var agenda = _simulation.GovernorAgenda;
            Header(box, loc["governor.plan"]);
            if (agenda.Count == 0)
            {
                Line(box, loc["governor.plan.none"], UiPalette.TextDim);
                return;
            }

            for (int i = 0; i < agenda.Count && i < PlanLines; i++)
            {
                Line(box, "• " + GovernorPlanText.Line(Ui.Content, loc, agenda[i]), i == 0 ? UiPalette.TextBright : UiPalette.Text);
            }
        }

        /// <summary>
        /// Táhlo velikost ↔ kvalita: kdo chce kompaktní vypiplané město, řekne
        /// guvernérovi, ať nezabírá krajinu; kdo chce expandovat, ať nechá
        /// vylepšování být.
        /// </summary>
        private void FocusRow(VisualElement box)
        {
            var loc = Ui.Loc;
            var plan = _simulation.Plan;
            Header(box, loc.Format("governor.focus", loc[FocusKey(plan.Focus)]));
            var row = ChipRow(box);
            foreach (var focus in FocusSteps)
            {
                var captured = focus;
                Chip(row, loc[FocusKey(focus) + ".short"], plan.Focus == focus, () =>
                {
                    _simulation.Plan.SetFocus(captured);
                    Rebuild();
                }, 84f);
            }

            // Krajní volby znamenají, že jedna půlka práce úplně stojí — jinak
            // vypadá guvernér, který nestaví, jako rozbitý.
            if (!plan.BuildsAtAll || !plan.UpgradesAtAll)
            {
                Line(box, loc[plan.BuildsAtAll ? "governor.focus.noBuild" : "governor.focus.noUpgrade"], UiPalette.Warn);
            }
        }

        /// <summary>Co všechno smí guvernér stavět — kategorie z obsahu (i z modů).</summary>
        private void CategoryRows(VisualElement box)
        {
            var loc = Ui.Loc;
            var plan = _simulation.Plan;
            Header(box, loc["governor.categories"]);
            Line(box, loc["governor.categories.hint"], LightGray);
            var row = ChipRow(box);
            foreach (string category in AutoBuildCategories())
            {
                string captured = category;
                Chip(row, loc[$"category.{category}"], plan.AllowsCategory(category), () =>
                {
                    _simulation.Plan.SetCategoryAllowed(captured, !_simulation.Plan.AllowsCategory(captured));
                    Rebuild();
                }, 146f, idleText: UiPalette.TextDim);
            }
        }

        /// <summary>
        /// Kategorie, ve kterých guvernér umí něco postavit — vypínač kategorie,
        /// kde nic nestaví, by nedělal nic.
        /// </summary>
        private IEnumerable<string> AutoBuildCategories() =>
            Enumerable.Range(0, Ui.Content.Buildings.Count)
                .Where(_simulation.GovernorConsiders)
                .Select(i => Ui.Content.Buildings[i].Category)
                .Distinct()
                .OrderBy(c => c, StringComparer.Ordinal);

        /// <summary>
        /// Rezerva surovin: kolik guvernér nesmí utratit. Vrací hráči kontrolu
        /// nad tím, co si schoval — bez ní si automatiku dřív nebo později vypne.
        /// </summary>
        private void Reserve(VisualElement box)
        {
            var loc = Ui.Loc;
            if (!_simulation.IsGovernorReserveUnlocked)
            {
                Line(box, loc["governor.reserveLocked"], UiPalette.TextDim).style.marginTop = 8f;
                return;
            }

            Line(box, loc["governor.reserveDesc"], LightGray).style.marginTop = 8f;
            int current = (int)Math.Round(_simulation.GovernorReserve * 100);
            Line(box, loc.Format("governor.reserve", current), UiPalette.Good);
            var row = ChipRow(box);
            foreach (int percent in ReserveSteps)
            {
                int captured = percent;
                Chip(row, percent + " %", current == percent, () =>
                {
                    _simulation.SetGovernorReserve(captured / 100.0);
                    Rebuild();
                }, 62f);
            }
        }

        private void PolicyCard(VisualElement list, int index)
        {
            var loc = Ui.Loc;
            var policy = Ui.Content.Policies[index];
            bool active = _simulation.IsPolicyActive(index);

            // Zapnutá politika má být vidět na první pohled — pozadím.
            var card = Card(list, active ? UiPalette.PanelGood : UiPalette.Panel);
            Line(card, loc[policy.NameKey], active ? UiPalette.Good : UiPalette.Text);
            Line(card, loc[policy.DescriptionKey], LightGray);

            // Odměna za výzvu, kterou hráč ještě nemá: ukázat, ne schovat — ať
            // ví, kde si ji vysloužit. Zapnout ale nejde.
            if (!active && !_simulation.IsPolicyAvailable(index))
            {
                Line(card, loc.Format("policy.locked", LockedBy(policy.UnlockedBy)), UiPalette.Warn);
                return;
            }

            SmallButton(card, active ? loc["policy.on"] : loc["policy.off"], () =>
            {
                _simulation.TogglePolicy(index);
                Rebuild();
            }).style.alignSelf = Align.FlexStart;
        }

        /// <summary>
        /// Styly čtvrtí (endgame.md, B4): každému druhu čtvrti jeden styl.
        /// „Změnit" projde dostupné styly, které druhu sedí, a vrátí se na výchozí.
        /// </summary>
        private void StylesSection(VisualElement list)
        {
            var loc = Ui.Loc;
            var districts = Ui.Content.Districts;
            var box = Card(list);
            Line(box, loc["styles.title"], UiPalette.TextBright);
            Line(box, loc["styles.desc"], LightGray);
            for (int t = 0; t < districts.Types.Count; t++)
            {
                int type = t;
                int style = _simulation.DistrictStyleOf(type);
                string styleName = style >= 0 ? loc[districts.Styles[style].NameKey] : loc["districtStyle.default"];
                var row = Row(box);
                Cell(row, loc.Format("styles.row", loc[districts.Types[type].NameKey], styleName), 330f, UiPalette.Text);
                SmallButton(row, loc["styles.change"], () =>
                {
                    _simulation.SetDistrictStyle(type, NextStyle(type, _simulation.DistrictStyleOf(type)));
                    Rebuild();
                });
            }
        }

        /// <summary>Další dostupný styl, který druhu čtvrti sedí; za posledním výchozí (−1).</summary>
        private int NextStyle(int type, int current)
        {
            var styles = Ui.Content.Districts.Styles;
            for (int step = 1; step <= styles.Count; step++)
            {
                int candidate = current + step;
                if (candidate >= styles.Count)
                {
                    return -1;
                }

                if (_simulation.IsDistrictStyleAvailable(candidate) && styles[candidate].FitsType(type))
                {
                    return candidate;
                }
            }

            return -1;
        }

        /// <summary>Jméno výzvy (či cíle), která politiku odemkne.</summary>
        private string LockedBy(string? unlockKey)
        {
            var loc = Ui.Loc;
            if (unlockKey is null)
            {
                return string.Empty;
            }

            if (unlockKey.StartsWith(ChallengeRewards.Prefix, StringComparison.Ordinal))
            {
                int scenario = Ui.Content.Scenarios.IndexOf(unlockKey.Substring(ChallengeRewards.Prefix.Length));
                return scenario >= 0 ? loc[Ui.Content.Scenarios[scenario].NameKey] : loc["scenarios.title"];
            }

            return loc[$"quest.{unlockKey.Substring("quest:".Length)}"];
        }

        private static string FocusKey(GovernorFocus focus) =>
            $"governor.focus.{focus.ToString().ToLowerInvariant()}";
    }
}
