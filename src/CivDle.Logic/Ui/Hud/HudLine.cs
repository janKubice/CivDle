using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Hud;

/// <summary>
/// Jeden řádek HUD: text, barva a volitelná bublina. Prázdný text = řádek se
/// nemá ukázat (HUD mlčí o mechanice, kterou hráč ještě nepotkal).
///
/// <para>Hodnota, ne prvek UI: logika řekne <b>co</b> a <b>jakou barvou</b>,
/// UI Toolkit jen přepíše popisek. Díky tomu jdou pravidla HUD (kdy řádek
/// zčervená, kdy zmizí) testovat bez enginu.</para>
/// </summary>
/// <param name="Text">Text řádku; prázdný = skrýt.</param>
/// <param name="Color">Barva textu.</param>
/// <param name="Tooltip">Bublina; <c>null</c> = ponechat tu, kterou prvek má.</param>
public readonly record struct HudLine(string Text, Rgba Color, string? Tooltip = null)
{
    /// <summary>Skrytý řádek.</summary>
    public static HudLine Hidden => new(string.Empty, UiPalette.Text);

    /// <summary>Má se řádek ukázat?</summary>
    public bool IsVisible => Text.Length > 0;
}
