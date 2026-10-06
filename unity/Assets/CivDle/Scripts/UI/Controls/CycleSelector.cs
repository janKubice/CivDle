#nullable enable
using System;
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Výběr z pevného seznamu šipkami „&lt; hodnota &gt;" (MonoGame
    /// <c>CycleSelector</c>) — nastavení, nová hra. Dokola: za poslední
    /// položkou je první.
    /// </summary>
    public sealed class CycleSelector : VisualElement
    {
        private readonly int _count;
        private readonly Func<int, string> _labelFor;
        private readonly Label _label;

        public CycleSelector(int count, int initialIndex, Func<int, string> labelFor)
        {
            _count = Math.Max(1, count);
            _labelFor = labelFor;
            Index = Math.Max(0, Math.Min(_count - 1, initialIndex));
            AddToClassList("civ-cycle");
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;

            var previous = UiKit.SmallButton("<", () => Move(-1));
            _label = new Label();
            _label.AddToClassList("civ-cycle-value");
            _label.style.width = 220;
            _label.style.unityTextAlign = UnityEngine.TextAnchor.MiddleCenter;
            var next = UiKit.SmallButton(">", () => Move(+1));
            Add(previous);
            Add(_label);
            Add(next);
            Refresh();
        }

        /// <summary>Vybraná položka.</summary>
        public int Index { get; private set; }

        /// <summary>Hráč vybral jinou položku.</summary>
        public event Action<int>? SelectionChanged;

        /// <summary>Přepíše text (změna jazyka).</summary>
        public void Refresh() => _label.text = _labelFor(Index);

        private void Move(int delta)
        {
            Index = (Index + delta + _count) % _count;
            Refresh();
            SelectionChanged?.Invoke(Index);
        }
    }
}
