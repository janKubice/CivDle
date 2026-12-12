#nullable enable
using System;
using CivDle.Core;
using CivDle.Core.Save;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Výběr slotu uložené hry - tři karty s tím, co ve slotu je (jméno
    /// města, obyvatelé, odehraný čas, kdy uloženo), nebo „Prázdný slot".
    ///
    /// <para><b>Nová hra / vlastní svět:</b> prázdný slot začne hned, obsazený
    /// až po potvrzení přepsání. Dřív „Nová hra" bez varování začala od nuly
    /// a první autosave rozehrané město přepsal. <b>Načíst:</b> obsazený slot
    /// se načte, prázdný nic nedělá.</para>
    /// </summary>
    public sealed class SaveSlotsScreen : DialogScreen
    {
        /// <summary>K čemu hráč slot vybírá.</summary>
        public enum Purpose
        {
            /// <summary>Rychlá nová hra.</summary>
            NewGame,

            /// <summary>Vlastní svět (po výběru slotu nastavení světa).</summary>
            CustomWorld,

            /// <summary>Načíst uloženou hru.</summary>
            Load,
        }

        private readonly Purpose _purpose;
        private readonly Action<string>? _onError;

        public SaveSlotsScreen(UiContext ui, Purpose purpose, Action<string>? onError = null)
            : base(ui, 560f)
        {
            _purpose = purpose;
            _onError = onError;
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc[_purpose == Purpose.Load ? "slots.loadTitle" : "slots.newTitle"],
                loc[_purpose == Purpose.Load ? "slots.loadHint" : "slots.newHint"]);
            var slots = Ui.Slots;
            for (int i = 0; i < SaveSlots.Count; i++)
            {
                int index = i;
                var info = slots.Info(i);
                bool usable = info != null || _purpose != Purpose.Load;
                var card = new Button(() => Choose(index));
                card.AddToClassList("civ-button");
                card.AddToClassList("civ-slot-card");
                card.EnableInClassList("civ-slot-empty", info == null);
                card.EnableInClassList("civ-slot-active", info != null && i == slots.ActiveIndex);
                card.SetEnabled(usable);

                var title = UiKit.Label(loc.Format("slots.slot", i + 1), "civ-slot-number");
                card.Add(title);
                if (info == null)
                {
                    card.Add(UiKit.Label(loc["slots.empty"], "civ-slot-name"));
                }
                else
                {
                    string name = info.CityName.Length > 0 ? info.CityName : loc["slots.unnamed"];
                    card.Add(UiKit.Label(name, "civ-slot-name"));
                    string saved = info.SavedAtUtc.ToLocalTime().ToString("d. M. yyyy  HH:mm");
                    string details = info.CityName.Length > 0
                        ? loc.Format("slots.details", Numbers.Format(info.Population), DurationFormat.Human(info.PlaySeconds), saved)
                        : loc.Format("slots.savedAt", saved);
                    card.Add(UiKit.Label(details, "civ-slot-details"));
                }

                card.Query<VisualElement>().ForEach(child =>
                {
                    if (child != card)
                    {
                        child.pickingMode = PickingMode.Ignore;
                    }
                });
                Body.Add(card);
            }

            AddButton(loc["panel.back"], Close);
        }

        private void Choose(int index)
        {
            var loc = Ui.Loc;
            var info = Ui.Slots.Info(index);
            if (_purpose == Purpose.Load)
            {
                if (info == null)
                {
                    return;
                }

                Ui.Flow.SelectSlot(index);
                Close();
                if (Ui.Flow.Continue() is { } error)
                {
                    _onError?.Invoke(error);
                }

                return;
            }

            if (info == null)
            {
                Start(index);
                return;
            }

            string name = info.CityName.Length > 0 ? info.CityName : loc["slots.unnamed"];
            Ui.Screens.Push(new ConfirmScreen(Ui, loc["slots.overwriteTitle"],
                loc.Format("slots.overwriteText", index + 1, name), loc["slots.overwrite"], () => Start(index)));
        }

        private void Start(int index)
        {
            Ui.Flow.SelectSlot(index);
            Close();
            if (_purpose == Purpose.NewGame)
            {
                Ui.Flow.QuickStart();
            }
            else
            {
                Ui.Screens.Push(new NewGameScreen(Ui));
            }
        }
    }
}
