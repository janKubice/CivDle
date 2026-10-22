#nullable enable
using System.Collections.Generic;
using System.Linq;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Nová hra+ (endgame.md C3; převod MonoGame <c>NewGamePlusScreen</c>):
    /// nový svět s volitelnými pravidly a vším, co je v profilu.
    ///
    /// <para><b>Město první kapitoly se neztratí.</b> Hlavní slot savu je
    /// jeden; nový svět ho přepíše. Proto ho tok hry napřed uloží a zkopíruje
    /// do archivu, odkud ho jde z menu kdykoli vrátit.</para>
    /// </summary>
    public sealed class NewGamePlusScreen : DialogScreen
    {
        private readonly Simulation _current;
        private readonly HashSet<ScenarioRule> _chosen = new HashSet<ScenarioRule>();
        private string? _status;

        public NewGamePlusScreen(UiContext ui, Simulation current)
            : base(ui, 640f)
        {
            _current = current;
            Rebuild();
        }

        public override bool IsOverlay => false;

        /// <summary>Přepne pravidlo (tlačítko, testy).</summary>
        internal void Toggle(ScenarioRule rule)
        {
            if (!_chosen.Remove(rule))
            {
                _chosen.Add(rule);
            }

            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["ngplus.title"]);
            Line(Body, loc["ngplus.desc"], UiPalette.Text);
            Header(Body, loc["ngplus.rules"]);
            var chips = ChipRow(Body);
            foreach (var rule in WorldRules.NewGamePlusChoices)
            {
                var captured = rule;
                Chip(chips, loc[ScenarioText.RuleKey(rule)], _chosen.Contains(rule), () => Toggle(captured), 300f);
            }

            if (_status != null)
            {
                Line(Body, _status, UiPalette.Bad);
            }

            AddButton(loc["ngplus.start"], Start);
            AddButton(loc["newgame.back"], Close);
        }

        /// <summary>Pravidla v pořadí z dat; když se archiv nepovede, nový svět se nezaloží.</summary>
        private void Start()
        {
            var rules = WorldRules.NewGamePlusChoices.Where(_chosen.Contains).ToList();
            _status = Ui.Flow.StartNewGamePlus(_current, CityName(), rules);
            if (_status != null)
            {
                Rebuild();
            }
        }

        /// <summary>Jméno největšího sídla — pod ním se město v archivu pozná.</summary>
        private string CityName()
        {
            var names = _current.Content.SettlementNames;
            if (names.Count == 0 || _current.Settlements.Count == 0)
            {
                return "mesto";
            }

            var biggest = _current.Settlements.OrderByDescending(s => s.BuildingCount).First();
            return names[biggest.NameIndex % names.Count];
        }
    }
}
