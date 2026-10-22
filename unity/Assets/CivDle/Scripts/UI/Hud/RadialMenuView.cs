#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Input;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Kruhová nabídka na levou spoušť ovladače (kreslení MonoGame
    /// <c>RadialMenu.Draw</c>): ztmavená obrazovka, položky v kruhu, vybraná
    /// větší a zvýrazněná, její jméno pod kruhem. Co je vybrané a co se spustí,
    /// rozhoduje <see cref="RadialMenu"/> v logice (testované bez ovladače).
    ///
    /// <para>Položky dělají přesně to, co tlačítka v liště — jiná cesta
    /// k témuž. Přestaví se při změně jazyka.</para>
    /// </summary>
    public sealed class RadialMenuView
    {
        /// <summary>Poloměr kruhu jako podíl kratší strany HUD.</summary>
        public const float RadiusFraction = 0.22f;

        private const float SlotSize = 48f;
        private const float SelectedSize = 64f;

        private readonly UiContext _ui;
        private readonly VisualElement _root;
        private readonly Label _label;
        private readonly List<VisualElement> _slots = new List<VisualElement>();
        private int _shownSelected = -2;

        public RadialMenuView(UiContext ui, VisualElement parent)
        {
            _ui = ui;
            _root = new VisualElement { name = "radial-menu", pickingMode = PickingMode.Ignore };
            _root.style.position = Position.Absolute;
            _root.style.left = 0;
            _root.style.top = 0;
            _root.style.right = 0;
            _root.style.bottom = 0;

            // Ztmavení pod nabídkou: kruh musí být čitelný i nad rozsvíceným městem.
            _root.style.backgroundColor = UiKit.Color(new Logic.Primitives.Rgba(0, 0, 0, 115)); // 45 %, alfu přepočte UiKit
            _root.style.display = DisplayStyle.None;

            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.style.position = Position.Absolute;
            _label.style.color = UiKit.Color(UiPalette.TextBright);
            _label.style.unityTextAlign = UnityEngine.TextAnchor.MiddleCenter;
            _label.style.fontSize = 20;
            _root.Add(_label);

            _root.RegisterCallback<GeometryChangedEvent>(_ => Place());
            parent.Add(_root);
        }

        /// <summary>Výběr a spuštění položky.</summary>
        public RadialMenu Menu { get; } = new RadialMenu();

        /// <summary>Je nabídka vidět (drží se spoušť)?</summary>
        public bool IsOpen => Menu.IsOpen;

        /// <summary>Naplní nabídku a přestaví kruh.</summary>
        public void SetItems(IEnumerable<RadialItem> items)
        {
            Menu.SetItems(items);
            foreach (var slot in _slots)
            {
                slot.RemoveFromHierarchy();
            }

            _slots.Clear();
            for (int i = 0; i < Menu.Count; i++)
            {
                var slot = new VisualElement { pickingMode = PickingMode.Ignore };
                slot.style.position = Position.Absolute;
                slot.style.alignItems = Align.Center;
                slot.style.justifyContent = Justify.Center;
                if (Menu[i].IconId is { } iconId && _ui.Icon(iconId) is { } icon)
                {
                    var image = UiKit.Icon(icon, SlotSize - 8f);
                    image.pickingMode = PickingMode.Ignore;
                    slot.Add(image);
                }

                _slots.Add(slot);
                _root.Add(slot);
            }

            _shownSelected = -2;
            Place();
        }

        /// <summary>
        /// Posune nabídku podle ovladače (každý snímek nad hrou). Vrací, jestli
        /// je otevřená — pak levý stick a spouště patří jí, ne kameře.
        /// </summary>
        public bool Update(in PadState pad)
        {
            Menu.Update(pad);
            var display = Menu.IsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (_root.style.display != display)
            {
                _root.style.display = display;
            }

            if (Menu.IsOpen && Menu.Selected != _shownSelected)
            {
                _shownSelected = Menu.Selected;
                Place();
            }

            return Menu.IsOpen;
        }

        /// <summary>Rozmístí položky do kruhu (při změně velikosti nebo výběru).</summary>
        private void Place()
        {
            float width = _root.resolvedStyle.width;
            float height = _root.resolvedStyle.height;
            if (float.IsNaN(width) || float.IsNaN(height) || width <= 0f || height <= 0f)
            {
                return;
            }

            float cx = width * 0.5f;
            float cy = height * 0.5f;
            float radius = Math.Min(width, height) * RadiusFraction;
            for (int i = 0; i < _slots.Count; i++)
            {
                double angle = 2 * Math.PI * i / _slots.Count;
                float x = cx + (float)Math.Sin(angle) * radius;
                float y = cy - (float)Math.Cos(angle) * radius;
                bool active = i == Menu.Selected;
                float size = (active ? SelectedSize : SlotSize) + 12f;
                var slot = _slots[i];
                slot.style.left = x - size * 0.5f;
                slot.style.top = y - size * 0.5f;
                slot.style.width = size;
                slot.style.height = size;
                slot.style.backgroundColor = UiKit.Color(active ? UiPalette.Accent : UiPalette.Panel);
            }

            // Jméno vybrané položky pod kruhem — ikony samy o sobě nestačí.
            bool hasLabel = Menu.Selected >= 0 && Menu.Selected < Menu.Count;
            _label.text = hasLabel ? Menu[Menu.Selected].Label : string.Empty;
            _label.style.left = 0;
            _label.style.right = 0;
            _label.style.top = cy + radius + 40f;
        }
    }
}
