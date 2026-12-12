#nullable enable
using System;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Statistiky a sbírky pod jedním tlačítkem hlavního menu: statistiky
    /// (dřív „Kronika"), Muzeum světů, Archiv měst, časosběry a přehrání
    /// konců. Dřív každé vlastním tlačítkem v hlavním menu, které tak mělo
    /// přes deset položek.
    ///
    /// <para>Ukazuje jen to, co má obsah - prázdná police by byla jen slib.
    /// Konce jdou přehrát jen tehdy, když je uložené město opravdu umí
    /// (brána otevřená, galaxie sjednocená).</para>
    /// </summary>
    public sealed class StatsHubScreen : DialogScreen
    {
        private string? _status;

        public StatsHubScreen(UiContext ui)
            : base(ui, 420f)
        {
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["stats.hubTitle"]);
            Entry("ui.stats", loc["menu.stats"], loc["tip.chronicle"], () => Ui.Screens.Push(new ChronicleScreen(Ui)));

            var profile = Ui.Profile.Current;
            if (!Ui.IsDemo && profile.Galaxy.Count > 0)
            {
                Entry("ui.trophy", loc["museum.title"], null, () => Ui.Screens.Push(new MuseumScreen(Ui)));
            }

            if (!Ui.IsDemo && Ui.Saves.ArchivedFiles().Count > 0)
            {
                Entry("ui.settlements", loc["archive.title"], null, () => Ui.Screens.Push(new ArchiveScreen(Ui)));
            }

            if (Ui.Saves.Timelapses.ListFiles().Count > 0)
            {
                Entry("ui.play", loc["timelapse.collection"], null, () => Ui.Screens.Push(new TimelapseListScreen(Ui)));
            }

            if (!Ui.IsDemo && profile.ChapterEndingSeen && profile.MainCityGateOpen)
            {
                Entry("ui.ascend", loc["menu.ending"], null, ReplayEnding);
            }

            if (!Ui.IsDemo && profile.GalaxyEndingSeen && profile.MainCityGalaxyUnited)
            {
                Entry("ui.online", loc["menu.galaxyEnding"], null, ReplayGalaxyEnding);
            }

            if (_status != null)
            {
                Line(Body, _status, UiPalette.Bad, center: true);
            }

            AddButton(loc["panel.close"], Close);
        }

        private void Entry(string icon, string text, string? tooltip, Action open)
        {
            var button = new Button(open);
            button.AddToClassList("civ-button");
            button.AddToClassList("civ-hub-entry");
            if (Ui.Icon(icon) is { } sprite)
            {
                var image = UiKit.Icon(sprite, 28f);
                image.pickingMode = PickingMode.Ignore;
                button.Add(image);
            }

            var label = UiKit.Label(text, "civ-hub-label");
            label.pickingMode = PickingMode.Ignore;
            button.Add(label);
            if (tooltip != null)
            {
                Ui.Tooltips.Attach(button, tooltip);
            }

            Body.Add(button);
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

        private void ShowStatus(string text)
        {
            _status = text;
            Rebuild();
        }
    }
}
