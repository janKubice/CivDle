#nullable enable
using System;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Chyba, se kterou hra nemůže pokračovat (převod MonoGame <c>StartupAlert</c>
    /// — tam to bylo okno Windows, tady obrazovka): co se stalo, co zkusit
    /// a kde leží log. Texty jsou hotové věty (rada podle druhu chyby se
    /// skládá v App, kde se ví, co selhalo), protože při rozbitém obsahu
    /// nemusí jít načíst ani lokalizace.
    /// </summary>
    public sealed class ErrorScreen : UiScreen
    {
        /// <param name="primary">Hlavní akce (Zpět do menu, Zkusit znovu); <c>null</c> = jen Konec.</param>
        public ErrorScreen(UiContext ui, string title, string message, string advice, string logPath, (string Text, Action Run)? primary, string quitText)
            : base(ui, "Error")
        {
            Q<Label>("title").text = title;
            Q<Label>("message").text = message;
            Q<Label>("advice").text = advice;
            Q<Label>("log").text = logPath;
            var buttons = Q<VisualElement>("buttons");
            if (primary is { } action)
            {
                buttons.Add(UiKit.MenuButton(action.Text, action.Run));
            }

            buttons.Add(UiKit.MenuButton(quitText, ui.Flow.Exit));
        }

        public override bool IsOverlay => false;

        /// <summary>Escape chybu nezavře — není kam se vrátit.</summary>
        public override bool HandleEscape() => true;
    }
}
