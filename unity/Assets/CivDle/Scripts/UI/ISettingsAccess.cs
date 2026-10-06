#nullable enable
using System;
using CivDle.Core.Config;
using CivDle.Logic.Input;

namespace CivDle.UI
{
    /// <summary>
    /// Nastavení hráče, jak ho vidí obrazovky: číst, změnit (uloží se a hned
    /// promítne), dozvědět se o změně. Implementuje App (<c>SettingsService</c>).
    /// </summary>
    public interface ISettingsAccess
    {
        GameSettings Current { get; }

        /// <summary>Uloží a promítne nové nastavení (okno, detail, jazyk, měřítko UI).</summary>
        void Update(GameSettings settings);

        event Action<GameSettings>? Changed;
    }

    /// <summary>
    /// Profil hráče napříč hrami (achievementy, rekordy, viděné momenty,
    /// přemapování kláves). Implementuje App (<c>ProfileService</c>).
    /// </summary>
    public interface IProfileAccess
    {
        PlayerProfile Current { get; }

        KeyMap Keys { get; }

        void Save();
    }
}
