#nullable enable
namespace CivDle.UI
{
    /// <summary>
    /// Přechody hry, o které obrazovky žádají — nová hra, pokračování, návrat
    /// do menu, uložení, konec (obdoba toho, co MonoGame obrazovky dělaly přes
    /// <c>ScreenManager</c> a <c>WorldLauncher</c>).
    ///
    /// <para>Rozhraní žije v UI, implementuje ho kompoziční kořen (App), který
    /// jediný umí měnit scény a skládat simulace. Obrazovka tak neví nic
    /// o scénách ani o savech — jen řekne, co hráč chce.</para>
    /// </summary>
    public interface IGameFlow
    {
        /// <summary>Je rozehraná hra v hlavním slotu?</summary>
        bool HasSave { get; }

        /// <summary>Pokračovat v rozehrané hře (načtení, dohnání offline). Vrací chybu k zobrazení, nebo <c>null</c>.</summary>
        string? Continue();

        /// <summary>Hrát: prověřený svět bez jediné otázky (MonoGame <c>WorldLauncher.QuickStart</c>).</summary>
        void QuickStart();

        /// <summary>Vlastní svět: seed, předvolba terénu, sandbox, obrana.</summary>
        void StartCustom(long seed, int presetIndex, bool sandbox, bool frontier);

        /// <summary>Uložit rozehranou hru teď. Vrací, jestli se to povedlo.</summary>
        bool SaveNow();

        /// <summary>Uložit a vrátit se do hlavního menu.</summary>
        void QuitToMenu();

        /// <summary>Uložit a ukončit hru.</summary>
        void Exit();
    }
}
