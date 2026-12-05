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

            // Výzvy hned pod novou hrou: druhý způsob, jak začít, ne vedlejší
            // obrazovka. V demu ne — demo má ukázat jádro.
            if (!Ui.IsDemo && Ui.HomeContent.Scenarios.IsEnabled)
            {
                _buttons.Add(UiKit.MenuButton(loc["scenarios.title"], () => Ui.Screens.Push(new ScenariosScreen(Ui))));
            }
            if (hasSave)
            {
                _buttons.Add(UiKit.MenuButton(loc["menu.howto"], () => Ui.Screens.Push(new HowToPlayScreen(Ui, dimBackground: false))));
                _buttons.Add(UiKit.MenuButton(loc["menu.controls"], () => Ui.Screens.Push(new ControlsScreen(Ui))));
                _buttons.Add(UiKit.MenuButton(loc["menu.chains"], () => Ui.Screens.Push(new ChainsScreen(Ui))));

                // Stav online funkcí jen tam, kde nějaké jsou: v demu by hlásil
                // samé „nedostupné" — a to vypadá jako rozbitá hra.
                if (!Ui.IsDemo)
                {
                    _buttons.Add(UiKit.MenuButton(loc["menu.online"], () => Ui.Screens.Push(new OnlineStatusScreen(Ui))));
                }

                _buttons.Add(UiKit.MenuButton(loc["menu.chronicle"], () => Ui.Screens.Push(new ChronicleScreen(Ui))));

                // Konec kapitoly jde pustit znovu, až ho hráč jednou viděl — dřív
                // by tlačítko prozradilo, že hra nějaký konec má. A jen když ho
                // uložené město opravdu umí přehrát (brána v něm stojí otevřená):
                // jinak tlačítko vedlo na chybovou hlášku. Demo bránu ani galaxii nemá.
                var profile = Ui.Profile.Current;
                if (!Ui.IsDemo && profile.ChapterEndingSeen && profile.MainCityGateOpen)
                {
                    _buttons.Add(UiKit.MenuButton(loc["menu.ending"], ReplayEnding));
                }

                if (!Ui.IsDemo && profile.GalaxyEndingSeen && profile.MainCityGalaxyUnited)
                {
                    _buttons.Add(UiKit.MenuButton(loc["menu.galaxyEnding"], ReplayGalaxyEnding));
                }

                // Muzeum světů, jakmile je v galaktické sbírce aspoň jeden svět.
                if (!Ui.IsDemo && profile.Galaxy.Count > 0)
                {
                    _buttons.Add(UiKit.MenuButton(loc["museum.title"], () => Ui.Screens.Push(new MuseumScreen(Ui))));
                }

                // Archiv měst (Nová hra+) jen tehdy, když v něm něco je.
                if (!Ui.IsDemo && Ui.Saves.ArchivedFiles().Count > 0)
                {
                    _buttons.Add(UiKit.MenuButton(loc["archive.title"], () => Ui.Screens.Push(new ArchiveScreen(Ui))));
                }

                // Sbírka časosběrů, až když v ní něco je — prázdná police v menu by byla jen slib.
                if (Ui.Saves.Timelapses.ListFiles().Count > 0)
                {
                    _buttons.Add(UiKit.MenuButton(loc["timelapse.collection"], () => Ui.Screens.Push(new TimelapseListScreen(Ui))));
                }
            }

            _buttons.Add(UiKit.MenuButton(loc["menu.settings"], () => Ui.Screens.Push(new SettingsScreen(Ui))));
            _buttons.Add(UiKit.MenuButton(loc["menu.quit"], Ui.Flow.Exit));

            _status.text = _statusText ?? string.Empty;
            _status.style.display = string.IsNullOrEmpty(_statusText) ? DisplayStyle.None : DisplayStyle.Flex;
            BuildDevlog();
        }

        /// <summary>
        /// Přehraje konec kapitoly nad uloženým městem — jen ke čtení, bez
        /// dohánění offline. Brána stojí na Domovině: když hráč zrovna hraje
        /// kolonii, přehraje se nad snímkem Domoviny.
        /// </summary>
        private void ReplayEnding()
        {
            var loaded = Ui.Saves.TryLoad(Ui.Galaxy, out _);
            var home = loaded == null
                ? null
                : loaded.Simulation.Content.World.IsHome
                    ? loaded.Simulation
                    : Core.Galaxy.GalaxySession.Resume(Ui.Galaxy, loaded).PeekWorld(Core.Content.WorldScope.HomeId);
            if (home == null || !home.IsGateOpened)
            {
                ShowStatus(Ui.Loc["menu.endingMissing"]);
                return;
            }

            Ui.Screens.Push(new EndingScreen(Ui, home, replay: true, newGamePlus: null));
        }

        /// <summary>Epilog galaxie znovu: nad galaxií z uložené hry, jen ke čtení.</summary>
        private void ReplayGalaxyEnding()
        {
            var loaded = Ui.Saves.TryLoad(Ui.Galaxy, out _);
            var session = loaded == null ? null : Core.Galaxy.GalaxySession.Resume(Ui.Galaxy, loaded);
            var home = session?.PeekWorld(Core.Content.WorldScope.HomeId);
            if (session == null || home == null || !home.IsGalaxyUnited)
            {
                ShowStatus(Ui.Loc["menu.galaxyEndingMissing"]);
                return;
            }

            Ui.Screens.Push(new EndingScreen(Ui, home, replay: true, newGamePlus: null, galaxy: session));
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

        /// <summary>Hláška pod tlačítky (save nejde načíst, konec ještě nebyl).</summary>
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
