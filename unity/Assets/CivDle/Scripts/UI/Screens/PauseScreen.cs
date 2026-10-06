#nullable enable
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Pauza nad hrou (převod MonoGame <c>PauseScreen</c>): pokračovat,
    /// uložit, nápověda, nastavení, do menu, konec. Odchod z rozehrané hry
    /// vždycky uloží — hráč nemá přijít o postup proto, že zapomněl kliknout
    /// na Uložit.
    ///
    /// <para>Ovládání, stav online a časosběr (MonoGame je v pauze má) přijdou
    /// s jejich obrazovkami ve F5.</para>
    /// </summary>
    public sealed class PauseScreen : UiScreen
    {
        private readonly Label _saveStatus;

        public PauseScreen(UiContext ui)
            : base(ui, "Pause")
        {
            _saveStatus = Q<Label>("save-status");
            Build();
        }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        private void Build()
        {
            var loc = Ui.Loc;
            var buttons = Q<VisualElement>("buttons");
            buttons.Clear();
            buttons.Add(UiKit.MenuButton(loc["pause.resume"], Close));
            buttons.Add(UiKit.MenuButton(loc["pause.save"], Save));
            buttons.Add(UiKit.MenuButton(loc["menu.howto"], () => Ui.Screens.Push(new HowToPlayScreen(Ui))));
            buttons.Add(UiKit.MenuButton(loc["pause.settings"], () => Ui.Screens.Push(new SettingsScreen(Ui))));
            buttons.Add(UiKit.MenuButton(loc["pause.mainMenu"], Ui.Flow.QuitToMenu));
            buttons.Add(UiKit.MenuButton(loc["pause.quit"], Ui.Flow.Exit));
        }

        private void Save()
        {
            bool saved = Ui.Flow.SaveNow();
            _saveStatus.text = Ui.Loc[saved ? "pause.saved" : "pause.saveFailed"];
            _saveStatus.EnableInClassList("civ-text-good", saved);
            _saveStatus.EnableInClassList("civ-text-bad", !saved);
        }
    }
}
