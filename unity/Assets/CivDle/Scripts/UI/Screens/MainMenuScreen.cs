#nullable enable
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Hlavní menu: znak a jméno hry a krátký sloupec tlačítek - Pokračovat,
    /// Nová hra, Vlastní svět, Načíst hru, Výzvy, Statistiky, Nastavení,
    /// Konec. Dřív přes deset položek (návod, řetězce, kronika, muzeum,
    /// archiv, časosběry, online…); statistiky a sbírky jsou teď pod jedním
    /// tlačítkem (<see cref="StatsHubScreen"/>), ovládání v Nastavení a stav
    /// online služeb jako drobné ikony vpravo dole vedle verze hry.
    ///
    /// <para>Nová hra a vlastní svět se ptají na slot uložené hry
    /// (<see cref="SaveSlotsScreen"/>); obsazený se přepíše jen po potvrzení.
    /// Úplně první hra (žádný save) začne rovnou v prvním slotu.</para>
    /// </summary>
    public sealed class MainMenuScreen : UiScreen
    {
        private readonly VisualElement _buttons;
        private readonly Label _status;
        private string? _statusText;

        public MainMenuScreen(UiContext ui, string? statusText = null)
            : base(ui, "MainMenu")
        {
            _statusText = statusText;
            _buttons = Q<VisualElement>("buttons");
            _status = Q<Label>("status");
            Q<VisualElement>("demo-badge").style.display = ui.IsDemo ? DisplayStyle.Flex : DisplayStyle.None;

            // Znak hry je stejný jako ikona na Steamu (tools/make_brand_assets.py).
            var logo = Q<VisualElement>("logo");
            if (Resources.Load<Texture2D>("Brand/emblem") is { } emblem)
            {
                logo.style.backgroundImage = new StyleBackground(emblem);
            }
            else if (ui.Icon("ui.logo") is { } fallback)
            {
                logo.style.backgroundImage = new StyleBackground(fallback);
            }

            Build();
        }

        /// <summary>Hlavní menu je vždycky celá obrazovka (nad živým městem).</summary>
        public override bool IsOverlay => false;

        /// <summary>Escape v menu nic nezavírá.</summary>
        public override bool HandleEscape() => true;

        public override void OnActivated()
        {
            base.OnActivated();
            Build(); // po návratu z výběru slotu, výzev nebo statistik se může změnit, co je k dispozici
        }

        public override void OnLanguageChanged()
        {
            base.OnLanguageChanged();
            Build();
        }

        private void Build()
        {
            var loc = Ui.Loc;
            var tips = Ui.Tooltips;
            _buttons.Clear();

            bool hasSave = Ui.Flow.HasSave;
            if (hasSave)
            {
                _buttons.Add(UiKit.PrimaryButton(loc["menu.continue"], Continue));
                _buttons.Add(UiKit.MenuButton(loc["menu.newGame"], () => NewGame(SaveSlotsScreen.Purpose.NewGame), loc["tip.play"], tips));
            }
            else
            {
                _buttons.Add(UiKit.PrimaryButton(loc["menu.play"], () => NewGame(SaveSlotsScreen.Purpose.NewGame), loc["tip.play"], tips));
            }

            _buttons.Add(UiKit.MenuButton(loc["menu.customWorld"], () => NewGame(SaveSlotsScreen.Purpose.CustomWorld), loc["tip.customWorld"], tips));
            if (hasSave)
            {
                _buttons.Add(UiKit.MenuButton(loc["menu.loadGame"],
                    () => Ui.Screens.Push(new SaveSlotsScreen(Ui, SaveSlotsScreen.Purpose.Load, ShowStatus))));
            }

            // Výzvy: druhý způsob, jak začít. V demu ne — demo má ukázat jádro.
            if (!Ui.IsDemo && Ui.HomeContent.Scenarios.IsEnabled)
            {
                _buttons.Add(UiKit.MenuButton(loc["scenarios.title"], () => Ui.Screens.Push(new ScenariosScreen(Ui))));
            }

            if (hasSave)
            {
                _buttons.Add(UiKit.MenuButton(loc["menu.stats"], () => Ui.Screens.Push(new StatsHubScreen(Ui))));
            }

            _buttons.Add(UiKit.MenuButton(loc["menu.settings"], () => Ui.Screens.Push(new SettingsScreen(Ui))));
            _buttons.Add(UiKit.MenuButton(loc["menu.quit"], Ui.Flow.Exit));

            _status.text = _statusText ?? string.Empty;
            _status.style.display = string.IsNullOrEmpty(_statusText) ? DisplayStyle.None : DisplayStyle.Flex;
            BuildFooter();
        }

        /// <summary>
        /// Nová hra nebo vlastní svět: s uloženými hrami výběr slotu (obsazený
        /// jen po potvrzení), bez nich rovnou do prvního slotu.
        /// </summary>
        private void NewGame(SaveSlotsScreen.Purpose purpose)
        {
            if (Ui.Slots.UsedCount > 0)
            {
                Ui.Screens.Push(new SaveSlotsScreen(Ui, purpose));
                return;
            }

            Ui.Flow.SelectSlot(0);
            if (purpose == SaveSlotsScreen.Purpose.NewGame)
            {
                Ui.Flow.QuickStart();
            }
            else
            {
                Ui.Screens.Push(new NewGameScreen(Ui));
            }
        }

        /// <summary>
        /// Vpravo dole: verze hry a drobné ikony online služeb (Steam,
        /// achievementy, žebříčky, kamarádi) se zelenou či červenou tečkou; co
        /// znamenají, řekne bublina. V demu jen verze.
        /// </summary>
        private void BuildFooter()
        {
            var footer = Q<VisualElement>("footer");
            footer.Clear();
            var loc = Ui.Loc;
            if (!Ui.IsDemo)
            {
                var platform = Ui.Platform;
                Indicator(footer, "ui.online", loc["online.platform"], platform.IsAvailable, platform.IsAvailable ? "online.platform.on" : "online.platform.off");
                Indicator(footer, "ui.trophy", loc["online.achievements"], platform.IsAvailable, platform.IsAvailable ? "online.achievements.on" : "online.achievements.off");
                Indicator(footer, "ui.leaderboard", loc["online.leaderboards"], platform.HasOnlineLeaderboards,
                    platform.HasOnlineLeaderboards ? "online.leaderboards.on" : "online.leaderboards.off");
                Indicator(footer, "ui.population", loc["online.friends"], platform.IsAvailable, platform.IsAvailable ? "online.friends.on" : "online.friends.off");
            }

            footer.Add(UiKit.Label(loc.Format("menu.version", GameVersion), "civ-menu-version"));
        }

        private void Indicator(VisualElement footer, string icon, string caption, bool on, string meaningKey)
        {
            var box = new VisualElement();
            box.AddToClassList("civ-online-indicator");
            box.Add(UiKit.Icon(Ui.Icon(icon), 20f));
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("civ-online-dot");
            dot.EnableInClassList("civ-online-on", on);
            box.Add(dot);
            Ui.Tooltips.Attach(box, () => caption + "\n" + Ui.Loc[meaningKey]);
            footer.Add(box);
        }

        /// <summary>
        /// Verze hry pro hráče: verze buildu (build.ps1 ji bere ze souboru
        /// VERSION v kořeni repa), v editoru „dev".
        /// </summary>
        private static string GameVersion =>
            Application.isEditor || string.IsNullOrEmpty(Application.version) || Application.version.Contains("-") ? "dev" : Application.version;

        /// <summary>Hláška pod tlačítky (save nejde načíst).</summary>
        private void ShowStatus(string text)
        {
            _statusText = text;
            Build();
        }

        private void Continue()
        {
            string? error = Ui.Flow.Continue();
            if (error != null)
            {
                _statusText = error;
                Build();
            }
        }
    }
}
