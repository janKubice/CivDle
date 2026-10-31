#nullable enable
using CivDle.Core;
using CivDle.Logic.Ui;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Kronika napříč hrami (převod MonoGame <c>ChronicleScreen</c>): rekordy
    /// jednoho světa, souhrn všech her a sbírka osídlených biomů. Čte jen
    /// profil hráče — dá se otevřít z menu i ze hry.
    /// </summary>
    public sealed class ChronicleScreen : DialogScreen
    {
        public ChronicleScreen(UiContext ui)
            : base(ui, 500f)
        {
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var profile = Ui.Profile.Current;
            var biomes = Ui.Content.Biomes;
            SetTitle(loc["menu.chronicle"]);
            var list = RememberScroll(440f);

            // Rekordy jednoho světa: „co nejvíc se mi kdy povedlo".
            Header(list, loc["chronicle.records"]);
            KeyValue(list, loc["chronicle.bestPopulation"], Numbers.Format(profile.BestPopulation));
            KeyValue(list, loc["chronicle.bestBuildings"], Numbers.Format(profile.BestBuildings));
            KeyValue(list, loc["chronicle.bestSettlements"], Numbers.Format(profile.BestSettlements));
            KeyValue(list, loc["chronicle.bestAscension"], profile.BestAscension.ToString());
            KeyValue(list, loc["chronicle.bestEra"], BestEraName());
            KeyValue(list, loc["chronicle.longestRun"], profile.LongestRunSeconds > 0 ? DurationFormat.Human(profile.LongestRunSeconds) : "—");

            // Souhrn napříč hrami: „co všechno už mám za sebou".
            Header(list, loc["chronicle.totals"]);
            KeyValue(list, loc["chronicle.challengesDone"], profile.ChallengesCompleted.ToString());
            KeyValue(list, loc["chronicle.bestContracts"], Numbers.Format(profile.BestContracts));
            KeyValue(list, loc["chronicle.bestWonders"], Numbers.Format(profile.BestWonders));
            KeyValue(list, loc["chronicle.achievements"], $"{UnlockedAchievements(profile)} / {Ui.HomeContent.Achievements.Count}");
            KeyValue(list, loc["chronicle.playtime"], profile.TotalPlaySeconds > 0 ? DurationFormat.Human(profile.TotalPlaySeconds) : "—");

            int land = 0;
            for (int i = 0; i < biomes.Count; i++)
            {
                land += biomes[i].IsWater ? 0 : 1;
            }

            Header(list, loc.Format("chronicle.biomes", profile.SettledBiomes.Count, land));
            for (int i = 0; i < biomes.Count; i++)
            {
                var biome = biomes[i];
                if (biome.IsWater)
                {
                    continue; // na vodě se nestaví, do sbírky nepatří
                }

                bool settled = profile.SettledBiomes.Contains(biome.Id);
                var line = Line(list, settled ? loc[biome.NameKey] : "· · ·", settled ? UiPalette.Text : UiPalette.TextDim);
                if (!settled)
                {
                    Ui.Tooltips.Attach(line, loc["chronicle.locked"]);
                }
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Jméno nejvyšší dosažené éry. Kronika drží ID, ne přeložený text —
        /// jinak by po přepnutí jazyka zůstal nápis v původním jazyce. Éra,
        /// která z dat zmizela (mod), je pomlčka.
        /// </summary>
        private string BestEraName()
        {
            string id = Ui.Profile.Current.BestEraId;
            return string.IsNullOrEmpty(id) || !Ui.Content.Eras.TryIndexOf(id, out int index)
                ? "—"
                : Ui.Loc[Ui.Content.Eras[index].NameKey];
        }

        /// <summary>
        /// Odemčené achievementy, které hra pořád má — profil může nést ID
        /// vyřazená z dat (sada se vešla do limitu Steamu), ta se nepočítají.
        /// </summary>
        private int UnlockedAchievements(Core.Config.PlayerProfile profile)
        {
            int count = 0;
            foreach (string id in profile.UnlockedAchievements)
            {
                if (Ui.HomeContent.Achievements.TryIndexOf(id, out _))
                {
                    count++;
                }
            }

            return count;
        }
    }
}
