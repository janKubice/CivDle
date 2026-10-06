#nullable enable
using UnityEngine.UIElements;

namespace CivDle.UI.Controls
{
    /// <summary>
    /// Popisek s textem z lokalizace: v UXML <c>&lt;civ:LocLabel key="menu.play"/&gt;</c>.
    /// Text dosadí <see cref="UiKit.Localize"/> při sestavení obrazovky a při
    /// změně jazyka — prvek sám jazyk nezná (žádný globální stav).
    /// </summary>
    [UxmlElement]
    public partial class LocLabel : Label
    {
        /// <summary>Klíč textu v jazykových souborech.</summary>
        [UxmlAttribute("key")]
        public string Key { get; set; } = string.Empty;
    }

    /// <summary>
    /// Tlačítko s textem a volitelným tooltipem z lokalizace:
    /// <c>&lt;civ:LocButton key="menu.settings" tooltip-key="tip.settings"/&gt;</c>.
    /// </summary>
    [UxmlElement]
    public partial class LocButton : Button
    {
        /// <summary>Klíč textu tlačítka.</summary>
        [UxmlAttribute("key")]
        public string Key { get; set; } = string.Empty;

        /// <summary>Klíč tooltipu; prázdný = bez tooltipu.</summary>
        [UxmlAttribute("tooltip-key")]
        public string TooltipKey { get; set; } = string.Empty;
    }
}
