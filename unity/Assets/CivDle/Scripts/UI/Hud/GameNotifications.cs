#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Platform;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using CivDle.Logic.Ui.Hud;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Co rozehraná hra zapisuje do profilu hráče (převod <c>SyncAchievements</c>,
    /// <c>RecordChallengeWin</c>, <c>SyncChronicle</c>, <c>SyncMuseum</c>
    /// a <c>GrantDailyReward</c> z MonoGame <c>GameplayScreen</c>).
    ///
    /// <para>Profil je účet-wide: achievementy, vyhrané výzvy, kronika rekordů,
    /// sbírka světů a denní odměna přežijí každou hru. Simulace profil nezná —
    /// odemčení z výzev jí předává tahle třída.</para>
    /// </summary>
    public sealed class ProfileSync
    {
        private readonly UiContext _ui;
        private readonly Simulation _simulation;
        private readonly Func<GalaxySession?> _session;
        private readonly Func<IReadOnlyCollection<int>?> _seenFauna;
        private double _unsavedPlaySeconds;

        /// <param name="seenFauna">Druhy zvěře, které se ukázaly u kamery (Muzeum světů); <c>null</c> = žádné.</param>
        public ProfileSync(UiContext ui, Simulation simulation, Func<GalaxySession?> session, Func<IReadOnlyCollection<int>?>? seenFauna = null)
        {
            _ui = ui;
            _simulation = simulation;
            _session = session;
            _seenFauna = seenFauna ?? (() => null);
        }

        /// <remarks>
        /// Všechno, co se indexuje podle simulace (achievementy, éry, biomy),
        /// se čte z obsahu <b>té simulace</b>, ne z „právě hraného" obsahu UI —
        /// při cestě mezi světy se obsah UI přepne na nový svět dřív, než stará
        /// scéna naposledy uloží svou kroniku.
        /// </remarks>
        private PlayerProfile Profile => _ui.Profile.Current;

        /// <summary>
        /// Na začátku hry: už odemčené achievementy se nespouštějí znovu
        /// a odměny dohraných výzev platí i tady.
        /// </summary>
        public void Begin()
        {
            _simulation.SeedUnlockedAchievements(Profile.UnlockedAchievements);
            RecordChallengeWin(announce: null);
            _simulation.SetProfileUnlocks(ChallengeRewards.UnlockKeys(_simulation.Content.Scenarios, Profile.WonChallenges));
            RefreshAccount();
        }

        private AccountMetrics? _account;
        private bool _challengeTimeSent;

        /// <summary>
        /// Čísla účtu (kolonie, hvězdy galaxie, obchodní trasy, dohrané výzvy)
        /// → simulaci (achievementy účtu se pak odemknou obvyklou cestou)
        /// a do statistik a žebříčku platformy. Posílá se jen změna.
        /// </summary>
        public void RefreshAccount()
        {
            var account = AccountProgress.Measure(Profile, _ui.Galaxy, _session()?.State, _ui.HomeContent.Scenarios);
            _simulation.SetAccountMetrics(account);
            if (_account != account && !_simulation.Sandbox)
            {
                _account = account;
                PlatformCatalog.PushAccount(_ui.Platform, account);
                _ui.Platform.Flush();
            }
        }

        /// <summary>Odehraný čas (reálný — hráč se ptá „kolik hodin jsem v tom nechal").</summary>
        public void AddPlayTime(float seconds) => _unsavedPlaySeconds += seconds;

        /// <summary>
        /// Nově odemčené achievementy do profilu a na platformu (Steam si drží
        /// vlastní stav — bez toho by se achievement odemkl ve hře, ale ve
        /// Steamu ne). Statistiky a rekordy jdou spolu s nimi: obojí se mění
        /// zřídka a Steam ukládá dávkově.
        /// </summary>
        public void SyncAchievements()
        {
            var content = _simulation.Content;
            bool changed = false;
            for (int i = 0; i < content.Achievements.Count; i++)
            {
                string id = content.Achievements[i].Id;
                if (_simulation.IsAchievementUnlocked(i) && !Profile.UnlockedAchievements.Contains(id))
                {
                    Profile.UnlockedAchievements.Add(id);
                    _ui.Platform.UnlockAchievement(PlatformCatalog.AchievementApiName(id));
                    changed = true;
                }
            }

            if (changed)
            {
                _ui.Profile.Save();
                PlatformCatalog.PushStats(_ui.Platform, _simulation);
                PlatformCatalog.PushScores(_ui.Platform, _simulation);
                _ui.Platform.Flush();
            }
        }

        /// <summary>Splněná denní výzva (počítadlo do profilu).</summary>
        public void CountChallenge()
        {
            Profile.ChallengesCompleted++;
            _ui.Profile.Save();
        }

        /// <summary>
        /// Vyhraná výzva → do profilu; odměna se tím odemkne v každé další hře
        /// i v téhle. Vrací jména odměn k oslavě (prázdné, když se nic nezapsalo).
        /// </summary>
        public string RecordChallengeWin(Action? announce)
        {
            if (_simulation.Scenario is not { } scenario || _simulation.ScenarioResult != ScenarioOutcome.Won)
            {
                return string.Empty;
            }

            // Čas do žebříčku výzvy i při opakované výhře — lepší čas přepíše horší.
            if (!_challengeTimeSent)
            {
                _challengeTimeSent = true;
                PlatformCatalog.SubmitChallengeWin(_ui.Platform, _simulation);
                _ui.Platform.Flush();
            }

            if (!Profile.MarkChallengeWon(scenario.Id))
            {
                return string.Empty;
            }

            _ui.Profile.Save();
            _simulation.SetProfileUnlocks(ChallengeRewards.UnlockKeys(_simulation.Content.Scenarios, Profile.WonChallenges));
            RefreshAccount();
            announce?.Invoke();
            return ChallengeRewardNames.Of(_simulation.Content, _ui.Loc, scenario.Id, Profile.WonChallenges);
        }

        /// <summary>
        /// Kronika: rekordy hry, odehraný čas, zastavěné biomy a sbírka světů.
        /// Volá se s ukládáním, ne každý snímek (profil jde na disk).
        /// </summary>
        public void SyncChronicle()
        {
            var eras = _simulation.Content.Eras;
            int eraIndex = _simulation.CurrentEraIndex;
            bool changed = Profile.RecordRun(new RunRecord(
                _simulation.Population,
                _simulation.Buildings.Length,
                _simulation.AscensionLevel,
                _simulation.Settlements.Count,
                eraIndex >= 0 && eraIndex < eras.Count ? eras[eraIndex].Order : -1,
                eraIndex >= 0 && eraIndex < eras.Count ? eras[eraIndex].Id : string.Empty,
                _simulation.ContractsCompleted,
                _simulation.WondersCompleted,
                _simulation.TickCount / Simulation.TicksPerSecond));

            // Čas po přírůstcích — celek by se každým uložením připočetl znovu.
            if (_unsavedPlaySeconds > 0)
            {
                Profile.AddPlaytime(_unsavedPlaySeconds);
                _unsavedPlaySeconds = 0;
                changed = true;

                // Statistika ve Steamworks existuje — bez tohohle zůstala všem na nule.
                PlatformCatalog.PushPlaytime(_ui.Platform, Profile.TotalPlaySeconds);
                _ui.Platform.Flush();
            }

            // Stav hlavního města pro menu (přehrát konec kapitoly / epilog galaxie):
            // nabízí se jen to, co jde z uloženého města opravdu přehrát.
            if (!_simulation.InScenario)
            {
                bool home = _simulation.Content.World.IsHome;
                bool gateOpen = _session() is { IsOpen: true } || (home && _simulation.IsGateOpened);
                bool united = home ? _simulation.IsGalaxyUnited : Profile.MainCityGalaxyUnited && gateOpen;
                if (gateOpen != Profile.MainCityGateOpen || united != Profile.MainCityGalaxyUnited)
                {
                    Profile.MainCityGateOpen = gateOpen;
                    Profile.MainCityGalaxyUnited = united;
                    changed = true;
                }
            }

            var biomes = _simulation.Content.Biomes;
            for (int i = 0; i < biomes.Count; i++)
            {
                if (_simulation.HasSettledBiome(i) && Profile.RecordBiome(biomes[i].Id))
                {
                    changed = true;
                }
            }

            // Muzeum světů jen s otevřenou galaxií: hvězdy, zvěř viděná u kamery, rekord, divy.
            if (_session() is { IsOpen: true } && !_simulation.InScenario)
            {
                var fauna = _simulation.Content.Fauna;
                var seen = new List<string>();
                if (_seenFauna() is { } indices)
                {
                    foreach (int index in indices)
                    {
                        seen.Add(fauna[index].Id);
                    }
                }

                changed |= Profile.RecordWorld(
                    _simulation.Content.World.Id,
                    GalaxyState.StarsOf(_simulation),
                    seen,
                    _simulation.Population,
                    _simulation.WondersCompleted);
            }

            if (changed)
            {
                _ui.Profile.Save();
            }

            RefreshAccount(); // nové hvězdy, kolonie a trasy → achievementy účtu
        }

        /// <summary>
        /// Denní odměna (roste se sérií dní). Během průvodce ne — odměna
        /// nepropadne, datum se nezapíše a přijde příště, až hráč ví, co s ní.
        /// Vrací odměnu k ukázání, nebo <c>null</c>.
        /// </summary>
        public (int Streak, IReadOnlyList<ResourceAmount> Reward)? GrantDailyReward(DateTime utcNow)
        {
            if (!_simulation.IsTutorialFinished)
            {
                return null;
            }

            var result = DailyReward.Evaluate(_simulation.Content.Gameplay.DailyReward, Profile.LastDailyRewardDate, Profile.DailyStreak, utcNow);
            if (!result.Due || result.Reward.Count == 0)
            {
                return null;
            }

            foreach (var amount in result.Reward)
            {
                _simulation.AddResource(amount.ResourceIndex, amount.Amount);
            }

            Profile.LastDailyRewardDate = DailyReward.TodayKey(utcNow);
            Profile.DailyStreak = result.Streak;
            _ui.Profile.Save();
            return (result.Streak, result.Reward);
        }
    }

    /// <summary>
    /// Oznámení ze simulace (splněné úkoly, achievementy, milníky, Vzestup)
    /// → zprávy, oslavy a zápisy do profilu. Převod <c>DrainNotifications</c>.
    ///
    /// <para>Během tichého startu průvodce se ukazuje jen to, co k prvním
    /// krokům patří — guvernér a automatika by jinak zasypaly nového hráče
    /// zprávami dřív, než ví, co dělá.</para>
    /// </summary>
    public sealed class GameNotifications
    {
        private readonly HudContext _hud;
        private readonly HudController _hudController;
        private readonly ProfileSync _profile;

        public GameNotifications(HudContext hud, HudController hudController, ProfileSync profile)
        {
            _hud = hud;
            _hudController = hudController;
            _profile = profile;
        }

        /// <summary>Konec kapitoly (otevřená brána, sjednocená galaxie) — průlet a epilog přijdou s F5.</summary>
        public event Action<bool>? EndingReached;

        /// <summary>Vyzvedne všechna oznámení, která simulace od minula vyrobila.</summary>
        public void Drain()
        {
            var sim = _hud.Simulation;
            var loc = _hud.Ui.Loc;
            bool capture = _hud.Host.CaptureMode;
            while (sim.TryDequeueNotification(out var note))
            {
                string subject = note.HasSubjectArg ? loc.Format(note.SubjectKey, note.SubjectArg) : loc[note.SubjectKey];
                var color = HudText.NotificationColor(note.Kind);
                bool quiet = _hud.Guide.IsQuietStart && !OnboardingGuide.BelongsToStart(note.Kind);
                if (!capture && !quiet)
                {
                    _hudController.Toasts.Add($"{loc[note.TitleKey]}: {subject}", color);
                    _hud.Ui.Sounds.PlayChime(); // dobrá zpráva → příjemné cinknutí
                }

                // Milník a Vzestup dostanou oslavu — tisící obyvatel se nemá ztratit v rohu.
                if (!capture && note.Kind is NotificationKind.Milestone or NotificationKind.Ascended or NotificationKind.BuildingMilestone)
                {
                    _hudController.Celebration.Show(subject, color);
                }

                if (!capture && note.TitleKey == "toast.wonderDone")
                {
                    _hudController.Celebration.Show(subject, UiPalette.TextBright);
                }

                // Splněný úkol / Vzestup mění cíle; Velký cíl odemyká pomník hned do katalogu.
                if (note.Kind is NotificationKind.QuestCompleted or NotificationKind.Ascended)
                {
                    _hudController.Objectives.MarkDirty();
                    _hudController.RefreshBuildMenu();
                }

                // Hvězda světa je úkol: zapsat do sbírky hned, ať achievement za
                // hvězdy galaxie nečeká na autosave.
                if (note.Kind == NotificationKind.QuestCompleted)
                {
                    _profile.SyncChronicle();
                }

                if (note.Kind == NotificationKind.AchievementUnlocked)
                {
                    _profile.SyncAchievements();
                }
                else if (note.TitleKey == "toast.challenge")
                {
                    _profile.CountChallenge();
                }
                else if (note.TitleKey == "toast.scenarioWon")
                {
                    string rewards = _profile.RecordChallengeWin(_hudController.RefreshBuildMenu);
                    if (!capture && rewards.Length > 0)
                    {
                        _hudController.Celebration.Show(loc.Format("challenge.rewardUnlocked", rewards), UiPalette.TextBright);
                    }
                }
                else if (note.TitleKey == "toast.gateOpened" && !capture)
                {
                    EndingReached?.Invoke(false);
                }
                else if (note.TitleKey == "toast.galaxyUnited" && !capture)
                {
                    EndingReached?.Invoke(true);
                }
            }
        }
    }
}
