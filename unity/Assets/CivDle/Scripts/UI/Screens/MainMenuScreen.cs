#nullable enable
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Hlavní menu (převod MonoGame <c>MainMenuScreen</c>): znak, jméno hry,
    /// jedno velké tlačítko, které hraje (Pokračovat, nebo Hrát), a vpravo
    /// dole deník vývoje.
    ///
    /// <para>Při úplně první návštěvě jen to podstatné — hrát, vlastní svět,
    /// nastavení, konec; návod a ostatní přibudou, až má hráč rozehranou hru.
    /// Položky obrazovek, které ještě nejsou převedené (výzvy, kronika, mody…
    /// — fáze F5), se zatím neukazují.</para>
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
            var logo = ui.Icon("ui.logo");
            if (logo != null)
            {
                Q<VisualElement>("logo").style.backgroundImage = new StyleBackground(logo);
            }

            Build();
        }

        /// <summary>Hlavní menu je vždycky celá obrazovka (nad živým městem).</summary>
        public override bool IsOverlay => false;

        /// <summary>Escape v menu nic nezavírá.</summary>
        public override bool HandleEscape() => true;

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
            _buttons.Add(hasSave
                ? UiKit.PrimaryButton(loc["menu.continue"], Continue)
                : UiKit.PrimaryButton(loc["menu.play"], Ui.Flow.QuickStart, loc["tip.play"], tips));
            if (hasSave)
            {
                _buttons.Add(UiKit.MenuButton(loc["menu.newGame"], Ui.Flow.QuickStart, loc["tip.play"], tips));
            }

            _buttons.Add(UiKit.MenuButton(loc["menu.customWorld"], () => Ui.Screens.Push(new NewGameScreen(Ui)), loc["tip.customWorld"], tips));
            if (hasSave)
            {
                _buttons.Add(UiKit.MenuButton(loc["menu.howto"], () => Ui.Screens.Push(new HowToPlayScreen(Ui, dimBackground: false))));
                _buttons.Add(UiKit.MenuButton(loc["menu.chains"], () => Ui.Screens.Push(new ChainsScreen(Ui))));
                _buttons.Add(UiKit.MenuButton(loc["menu.chronicle"], () => Ui.Screens.Push(new ChronicleScreen(Ui))));
            }

            _buttons.Add(UiKit.MenuButton(loc["menu.settings"], () => Ui.Screens.Push(new SettingsScreen(Ui))));
            _buttons.Add(UiKit.MenuButton(loc["menu.quit"], Ui.Flow.Exit));

            _status.text = _statusText ?? string.Empty;
            _status.style.display = string.IsNullOrEmpty(_statusText) ? DisplayStyle.None : DisplayStyle.Flex;
            BuildDevlog();
        }

        private void BuildDevlog()
        {
            var devlog = Q<VisualElement>("devlog");
            var entries = Ui.HomeContent.Devlog;
            devlog.style.display = entries.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var list = Q<ScrollView>("devlog-list");
            list.Clear();
            var loc = Ui.Loc;
            foreach (var entry in entries)
            {
                var block = new VisualElement();
                block.AddToClassList("civ-devlog-entry");
                // Nadpis i řádky jdou z jazyků — deník je tak i anglicky.
                string title = string.IsNullOrEmpty(entry.Date) ? loc[entry.TitleKey] : $"{loc[entry.TitleKey]}  ·  {entry.Date}";
                block.Add(UiKit.Label(title, "civ-text-bright"));
                for (int i = 0; i < entry.LineCount; i++)
                {
                    var line = UiKit.Label("• " + loc[entry.LineKey(i)], "civ-wrap");
                    line.style.width = 356;
                    block.Add(line);
                }

                list.Add(block);
            }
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
