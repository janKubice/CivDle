#nullable enable
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Cena jako malá mřížka: v každém řádku ikona suroviny, počet a jméno.
    /// Na co hráč nemá, zčervená <b>jen ta surovina, která chybí</b> - dřív
    /// zčervenal celý řádek ceny a hráč musel porovnávat čísla s lištou, aby
    /// zjistil, co mu chybí. Se zapnutými barevnými značkami (pro barvoslepé)
    /// dostane chybějící surovina i značku <c>cue.no</c>.
    ///
    /// <para>Barvy se přepisují jen při změně (volá se každý snímek, když je
    /// katalog otevřený).</para>
    /// </summary>
    public sealed class CostGrid
    {
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly string _missingCue;
        private bool? _cues;

        /// <summary>Od kolika surovin se cena skládá do dvou sloupců.</summary>
        public const int CompactAbove = 3;

        public CostGrid(UiContext ui, IReadOnlyList<ResourceAmount> cost)
        {
            Root = new VisualElement { pickingMode = PickingMode.Ignore };
            Root.AddToClassList("civ-cost-grid");

            // Víc než tři suroviny: dva sloupce jen s ikonou a počtem (jména jsou
            // v bublině karty). Jinak by dlouhá cena natáhla kartu a s ní celé menu.
            Root.EnableInClassList("civ-cost-compact", cost.Count > CompactAbove);
            _missingCue = ui.Loc["cue.no"] + " ";
            var content = ui.Content;
            foreach (var amount in cost)
            {
                var resource = content.Resources[amount.ResourceIndex];
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("civ-cost-entry");
                var icon = UiKit.Icon(ui.Icon($"icon.{resource.Id}"), 16f);
                icon.pickingMode = PickingMode.Ignore;
                row.Add(icon);
                var count = UiKit.Label(Numbers(amount.Amount), "civ-cost-amount");
                count.pickingMode = PickingMode.Ignore;
                var name = UiKit.Label(ui.Loc[resource.NameKey], "civ-cost-name");
                name.pickingMode = PickingMode.Ignore;
                row.Add(count);
                row.Add(name);
                Root.Add(row);
                _entries.Add(new Entry(amount.ResourceIndex, amount.Amount, count, name));
            }
        }

        /// <summary>Mřížka (vkládá se do karty budovy nebo položky podmenu).</summary>
        public VisualElement Root { get; }

        /// <summary>Je cena prázdná (zóna, budova zdarma)?</summary>
        public bool IsEmpty => _entries.Count == 0;

        /// <summary>Obarví suroviny podle zásob; vrací, jestli je na všechno.</summary>
        public bool Refresh(Simulation sim, bool colorCues)
        {
            bool cuesChanged = _cues != colorCues;
            _cues = colorCues;
            bool all = true;
            foreach (var entry in _entries)
            {
                bool enough = sim.GetResource(entry.ResourceIndex) >= entry.Amount;
                all &= enough;
                if (entry.Enough == enough && !cuesChanged)
                {
                    continue;
                }

                entry.Enough = enough;
                var color = UiKit.Color(enough ? UiPalette.TextBright : UiPalette.Bad);
                entry.Count.style.color = color;
                entry.Name.style.color = enough ? UiKit.Color(UiPalette.TextDim) : color;
                entry.Count.text = (!enough && colorCues ? _missingCue : string.Empty) + Numbers(entry.Amount);
            }

            return all;
        }

        private static string Numbers(int amount) => CivDle.Core.Numbers.Format(amount);

        private sealed class Entry
        {
            public Entry(int resourceIndex, int amount, Label count, Label name)
            {
                ResourceIndex = resourceIndex;
                Amount = amount;
                Count = count;
                Name = name;
            }

            public int ResourceIndex { get; }

            public int Amount { get; }

            public Label Count { get; }

            public Label Name { get; }

            public bool? Enough { get; set; }
        }
    }
}
