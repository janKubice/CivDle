#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Tooltipy UI (runtime UI Toolkit je sám nezobrazuje) — obdoba MonoGame
    /// <c>RichTooltip</c>: tmavý panel s barevnými řádky podle druhu
    /// (<see cref="TipLine"/>: cena zlatě, výroba zeleně…), široký nejvýš
    /// <see cref="MaxWidth"/> px.
    ///
    /// <para>Jeden panel na celé UI ve vrstvě vyskakovacích; prvky se k němu
    /// hlásí přes <see cref="Attach"/>. Text se bere až při zobrazení (funkce),
    /// takže tooltip suroviny ukazuje čísla z téhle chvíle.</para>
    /// </summary>
    public sealed class Tooltips
    {
        /// <summary>Prodleva, než se tooltip ukáže.</summary>
        public const long DelayMs = 260;

        /// <summary>Nejširší řádek tooltipu.</summary>
        public const float MaxWidth = 420f;

        private static readonly Vector2 Offset = new Vector2(16f, 18f);

        private readonly VisualElement _layer;
        private readonly VisualElement _panel;
        private readonly List<Label> _rows = new List<Label>();
        private VisualElement? _owner;
        private IVisualElementScheduledItem? _pending;
        private Vector2 _pointer;

        public Tooltips(VisualElement layer)
        {
            _layer = layer;
            _panel = new VisualElement { name = "tooltip", pickingMode = PickingMode.Ignore };
            _panel.AddToClassList("civ-tooltip");
            _panel.style.position = UnityEngine.UIElements.Position.Absolute;
            _panel.style.display = DisplayStyle.None;
            _layer.Add(_panel);

            // Velikost bubliny je známá až po rozvržení. Při zobrazení se
            // umisťovala podle staré (nebo žádné) velikosti a u pravého okraje
            // vylezla z obrazovky — po změně rozměrů se proto umístí znovu.
            _panel.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (_panel.style.display == DisplayStyle.Flex)
                {
                    PlaceAtPointer();
                }
            });
        }

        /// <summary>Připojí tooltip k prvku; <paramref name="text"/> se volá až při zobrazení.</summary>
        public void Attach(VisualElement target, Func<string?> text)
        {
            target.RegisterCallback<PointerEnterEvent>(evt => Schedule(target, text, evt.position));
            target.RegisterCallback<PointerMoveEvent>(evt =>
            {
                _pointer = evt.position;
                if (_owner == target && _panel.style.display == DisplayStyle.Flex)
                {
                    PlaceAtPointer();
                }
            });
            target.RegisterCallback<PointerLeaveEvent>(_ => Hide(target));
            target.RegisterCallback<DetachFromPanelEvent>(_ => Hide(target));
        }

        /// <summary>Pevný text tooltipu.</summary>
        public void Attach(VisualElement target, string text) => Attach(target, () => text);

        /// <summary>Schová tooltip (zavření obrazovky, kliknutí).</summary>
        public void HideAll()
        {
            _pending?.Pause();
            _owner = null;
            _panel.style.display = DisplayStyle.None;
        }

        private void Schedule(VisualElement target, Func<string?> text, Vector2 pointer)
        {
            _pointer = pointer;
            _owner = target;
            _pending?.Pause();
            _pending = target.schedule.Execute(() => Show(target, text)).StartingIn(DelayMs);
        }

        private void Show(VisualElement target, Func<string?> text)
        {
            if (_owner != target)
            {
                return;
            }

            string? content = text();
            if (string.IsNullOrEmpty(content))
            {
                return;
            }

            Fill(content!);
            _panel.style.display = DisplayStyle.Flex;
            _panel.BringToFront();
            PlaceAtPointer();
        }

        private void Fill(string content)
        {
            string[] lines = content.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i >= _rows.Count)
                {
                    var row = new Label { pickingMode = PickingMode.Ignore };
                    row.AddToClassList("civ-tooltip-row");
                    row.style.maxWidth = MaxWidth;
                    row.style.whiteSpace = WhiteSpace.Normal;
                    _panel.Add(row);
                    _rows.Add(row);
                }

                var kind = TipLine.Split(lines[i], out string line);
                var label = _rows[i];
                label.text = line.Length == 0 ? " " : line;
                label.style.color = UiKit.Color(TipLine.ColorFor(kind));
                label.style.display = DisplayStyle.Flex;
            }

            for (int i = lines.Length; i < _rows.Count; i++)
            {
                _rows[i].style.display = DisplayStyle.None;
            }
        }

        private void PlaceAtPointer()
        {
            var layerSize = _layer.layout.size;
            var local = _layer.WorldToLocal(_pointer) + Offset;
            float width = _panel.resolvedStyle.width;
            float height = _panel.resolvedStyle.height;
            if (!float.IsNaN(width) && local.x + width > layerSize.x)
            {
                local.x = Mathf.Max(0f, layerSize.x - width);
            }

            if (!float.IsNaN(height) && local.y + height > layerSize.y)
            {
                local.y = Mathf.Max(0f, _layer.WorldToLocal(_pointer).y - height - 4f);
            }

            _panel.style.left = local.x;
            _panel.style.top = local.y;
        }

        private void Hide(VisualElement target)
        {
            if (_owner != target)
            {
                return;
            }

            _pending?.Pause();
            _owner = null;
            _panel.style.display = DisplayStyle.None;
        }
    }
}
