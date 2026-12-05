#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Platform;
using Steamworks;
using UnityEngine;

namespace CivDle.App.Platform
{
    /// <summary>
    /// Steam jako herní platforma — achievementy, statistiky, jméno hráče
    /// a mody z Workshopu (převod MonoGame <c>SteamPlatformServices</c>).
    ///
    /// <para><b>Obálka, ne náhrada.</b> Všechno se zapisuje i do lokální
    /// implementace: hráč o postup nepřijde, když si hru jednou spustí bez
    /// Steamu, a čtení jde vždycky z lokálních dat, která jsou po ruce hned.
    /// Steam se ptá asynchronně a čekat na odpověď uprostřed snímku nejde.</para>
    ///
    /// <para><b>Když Steam neběží, hra běží dál.</b> <see cref="TryCreate"/>
    /// vrátí <c>null</c> a volající zůstane u lokální implementace. Chybí-li
    /// nativní knihovna (jiná platforma), je to jen „Steam tu není".</para>
    ///
    /// <para><b>Sdílené žebříčky</b> jdou přes <see cref="SteamLeaderboards"/>
    /// (asynchronně, mezipaměť); osobní rekord se dál drží i lokálně. S modem se
    /// do sdílených žebříčků neposílá (<see cref="ModsActive"/>) — čísla
    /// z upravených dat by je znehodnotila a zpětně se to vzít nedá.</para>
    ///
    /// <para><b>Demo bez statistik</b> (<c>stats: false</c>): demo aplikace na
    /// Steamworks nemá achievementy ani statistiky a žebříčky má hra v demu
    /// zamčené. Dřív je demo přesto posílalo — <c>SetAchievement</c> tiše
    /// selhával a <c>FindOrCreateLeaderboard</c> zakládal v demo aplikaci
    /// žebříčky, které nikdo neuvidí. Teď jde všechno jen do lokálního profilu;
    /// po koupi plné hry je <see cref="CatchUp"/> dožene do Steamu.</para>
    ///
    /// <para>Vrstva: aplikace. Jádro a UI znají jen <see cref="IPlatformServices"/>
    /// a <see cref="ILeaderboardFeed"/>.</para>
    /// </summary>
    public sealed class SteamPlatformServices : IPlatformServices, ILeaderboardFeed, IRichPresence, IDisposable
    {
        private readonly IPlatformServices _local;
        private readonly bool _stats;
        private readonly SteamLeaderboards _boards = new SteamLeaderboards();
        private Callback<GameOverlayActivated_t>? _overlay;
        private PresenceState _presence;

        /// <summary>
        /// Hráč otevřel (true) nebo zavřel Steam overlay (Shift+Tab). Hra se má
        /// zastavit — overlay je přes celou obrazovku a idle hra nesmí utíkat,
        /// zatímco hráč píše kamarádovi.
        /// </summary>
        public event Action<bool>? OverlayChanged;

        /// <summary>Stav pro přátele (Rich Presence); posílá se jen změna.</summary>
        public void SetPresence(PresenceState state)
        {
            if (_disposed || state == _presence)
            {
                return;
            }

            _presence = state;
            Guarded(() =>
            {
                foreach (var (key, value) in state.Keys())
                {
                    SteamFriends.SetRichPresence(key, value);
                }
            });
        }

        /// <summary>Běží mody? Pak se do sdílených žebříčků neposílá. Nastaví kořen po načtení obsahu.</summary>
        public bool ModsActive { get; set; }

        /// <summary>Žebříčky hry (statické i výzev) — kořen je předá po načtení obsahu.</summary>
        public void DefineLeaderboards(IEnumerable<LeaderboardDef> definitions) => _boards.Define(definitions);

        public int Revision => _boards.Revision;

        public LeaderboardEntry? PlayerEntry(string leaderboardId) => _boards.Player(leaderboardId);

        public void Refresh(string leaderboardId)
        {
            if (!_disposed && _stats)
            {
                Guarded(() => _boards.Refresh(leaderboardId));
            }
        }

        /// <summary>
        /// Achievementy, které čekají, až Steam pošle statistiky hráče — dřív je
        /// SDK 1.60 nepřijme (<c>SetAchievement</c> tiše vrátí false).
        /// </summary>
        private readonly List<string> _pending = new List<string>();

        private Callback<UserStatsReceived_t>? _statsReceived;
        private bool _statsReady;
        private bool _disposed;

        private SteamPlatformServices(IPlatformServices local, bool stats)
        {
            _local = local;
            _stats = stats;
            _statsReceived = Callback<UserStatsReceived_t>.Create(OnStatsReceived);
            _overlay = Callback<GameOverlayActivated_t>.Create(result => OverlayChanged?.Invoke(result.m_bActive != 0));
        }

        /// <summary>
        /// Zkusí nastartovat Steam. <c>null</c>, když neběží, hra není přes něj
        /// spuštěná (v editoru a Development buildu ji pustí <c>steam_appid.txt</c>),
        /// nebo tu nativní knihovna vůbec není.
        /// </summary>
        /// <param name="local">Lokální implementace, do které se zapisuje souběžně.</param>
        /// <param name="stats">
        /// Achievementy, statistiky a žebříčky Steamu. Demo je nemá (viz poznámka u třídy).
        /// </param>
        public static SteamPlatformServices? TryCreate(IPlatformServices local, bool stats = true)
        {
            try
            {
                if (!Packsize.Test())
                {
                    Debug.LogWarning("CivDle: Steamworks.NET je pro jinou platformu (Packsize) — Steam se nezapne.");
                    return null;
                }

                var result = SteamAPI.InitEx(out string message);
                if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    Debug.Log($"CivDle: Steam není k dispozici ({result}: {message}).");
                    return null;
                }
            }
            catch (Exception error) when (error is DllNotFoundException || error is BadImageFormatException
                                              || error is EntryPointNotFoundException || error is InvalidOperationException)
            {
                // Nativní knihovna chybí nebo je pro jinou architekturu — to není
                // chyba hry, jen tu Steam není.
                Debug.Log($"CivDle: Steam není k dispozici ({error.Message}).");
                return null;
            }

            // SDK 1.60 drží achievementy a statistiky až po této žádosti; dřív
            // by SetAchievement tiše selhal (od 1.61 to Steam dělá sám).
            if (stats)
            {
                SteamUserStats.RequestCurrentStats();
            }

            Debug.Log(stats ? "CivDle: Steam připojen." : "CivDle: Steam připojen (bez achievementů a žebříčků — demo).");
            return new SteamPlatformServices(local, stats);
        }

        /// <summary>
        /// Nechá Steam zpracovat, co mu přišlo. Volá se jednou za snímek —
        /// bez toho se nedoručí žádná odpověď (Workshop) a Steam se po chvíli
        /// tváří, že hra zamrzla.
        /// </summary>
        public void Pump()
        {
            if (!_disposed)
            {
                SteamAPI.RunCallbacks();
            }
        }

        public bool IsAvailable => !_disposed;

        /// <summary>Sdílené žebříčky Steamu — viz poznámka u třídy.</summary>
        public bool HasOnlineLeaderboards => !_disposed && _stats;

        /// <summary>S modem ne: čísla z upravených dat by sdílené žebříčky znehodnotila. V demu ne vůbec.</summary>
        public bool LeaderboardsAllowed => _stats && !ModsActive && _local.LeaderboardsAllowed;

        /// <summary>Jméno ze Steamu; když se nepovede, zůstane lokální.</summary>
        public string PlayerName
        {
            get
            {
                string? name = null;
                Guarded(() => name = SteamFriends.GetPersonaName());
                return string.IsNullOrWhiteSpace(name) ? _local.PlayerName : name!;
            }
        }

        public void UnlockAchievement(string apiName)
        {
            _local.UnlockAchievement(apiName);
            if (!_stats)
            {
                return;
            }

            if (!_statsReady)
            {
                _pending.Add(apiName);
                return;
            }

            Guarded(() =>
            {
                SteamUserStats.SetAchievement(apiName);
                SteamUserStats.StoreStats();
            });
        }

        /// <summary>
        /// Dožene achievementy odemčené dřív mimo Steam (profil hráče) — hráč,
        /// který hru hrál napřímo, je po prvním spuštění přes Steam uvidí i tam.
        /// Odemknutý achievement Steam nezmění, takže opakování nevadí.
        /// </summary>
        public void CatchUp(IEnumerable<string> apiNames)
        {
            if (!_stats)
            {
                return;
            }

            _pending.AddRange(apiNames);
            if (_statsReady)
            {
                ApplyPending();
            }
        }

        private void OnStatsReceived(UserStatsReceived_t result)
        {
            if (_disposed || result.m_nGameID != SteamUtils.GetAppID().m_AppId || result.m_eResult != EResult.k_EResultOK)
            {
                return;
            }

            _statsReady = true;
            ApplyPending();
        }

        /// <summary>Zapíše čekající achievementy a uloží je jedním <c>StoreStats</c> (Steam ukládá dávkově).</summary>
        private void ApplyPending()
        {
            if (_pending.Count == 0)
            {
                return;
            }

            Guarded(() =>
            {
                foreach (string apiName in _pending)
                {
                    SteamUserStats.SetAchievement(apiName);
                }

                SteamUserStats.StoreStats();
            });
            _pending.Clear();
        }

        /// <summary>Čte se z lokálních dat — jsou po ruce hned a Steam je jen kopie navíc.</summary>
        public bool IsAchievementUnlocked(string apiName) => _local.IsAchievementUnlocked(apiName);

        public void SetStat(string apiName, long value)
        {
            _local.SetStat(apiName, value);

            // Steam bere jen 32bitová čísla; populace v pozdní hře je přeteče.
            // Statistika je tabulka na profilu, ne podklad pro výpočet —
            // „přes dvě miliardy" je pravdivější než přetečení.
            int clamped = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, value));
            if (_stats)
            {
                Guarded(() => SteamUserStats.SetStat(apiName, clamped));
            }
        }

        public void SetStat(string apiName, double value)
        {
            _local.SetStat(apiName, value);
            if (_stats)
            {
                Guarded(() => SteamUserStats.SetStat(apiName, (float)value));
            }
        }

        public double GetStat(string apiName) => _local.GetStat(apiName);

        /// <summary>Do osobního rekordu (lokálně) a do sdíleného žebříčku Steamu.</summary>
        public void SubmitScore(string leaderboardId, long score)
        {
            _local.SubmitScore(leaderboardId, score);
            if (LeaderboardsAllowed)
            {
                Guarded(() => _boards.Submit(leaderboardId, score));
            }
        }

        /// <summary>
        /// Špička ze Steamu (mezipaměť, obnoví se sama); dokud nedorazí, osobní
        /// rekord — obrazovka nemá ukazovat prázdno.
        /// </summary>
        public IReadOnlyList<LeaderboardEntry> TopScores(string leaderboardId, int count)
        {
            IReadOnlyList<LeaderboardEntry> online = Array.Empty<LeaderboardEntry>();
            Guarded(() => online = _boards.Top(leaderboardId));
            if (!_boards.HasData(leaderboardId))
            {
                return _local.TopScores(leaderboardId, count);
            }

            return online.Count <= count ? online : new List<LeaderboardEntry>(online).GetRange(0, count);
        }

        public long? PersonalBest(string leaderboardId) => _local.PersonalBest(leaderboardId);

        public IReadOnlyList<WorkshopItem> WorkshopItems() => _local.WorkshopItems();

        /// <summary>
        /// Složky odebraných modů z Workshopu — každá je jeden mod. Steam je
        /// stahuje na pozadí a odpovídá synchronně, takže to jde rovnou.
        /// </summary>
        public IReadOnlyList<string> SubscribedModDirectories()
        {
            var directories = new List<string>(_local.SubscribedModDirectories());
            Guarded(() =>
            {
                uint count = SteamUGC.GetNumSubscribedItems();
                if (count == 0)
                {
                    return;
                }

                var ids = new PublishedFileId_t[count];
                uint got = SteamUGC.GetSubscribedItems(ids, count);
                for (uint i = 0; i < got; i++)
                {
                    if (SteamUGC.GetItemInstallInfo(ids[i], out _, out string folder, 1024, out _)
                        && !string.IsNullOrWhiteSpace(folder))
                    {
                        directories.Add(folder);
                    }
                }
            });

            return directories;
        }

        public void Flush()
        {
            _local.Flush();
            if (_stats)
            {
                Guarded(() => SteamUserStats.StoreStats());
            }
        }

        /// <summary>Řekne Steamu, že hra končí. Lokální data zůstanou.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            if (_stats)
            {
                Guarded(() => SteamUserStats.StoreStats());
            }

            _disposed = true;
            _statsReceived?.Dispose();
            _statsReceived = null;
            _overlay?.Dispose();
            _overlay = null;
            _boards.Dispose();
            try
            {
                SteamFriends.ClearRichPresence(); // hra končí — přátelé nemají vidět starý stav
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException)
            {
                Debug.Log($"CivDle: Rich Presence se nesmazala ({error.Message}).");
            }

            try
            {
                SteamAPI.Shutdown();
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException)
            {
                Debug.Log($"CivDle: Steam se neukončil čistě ({error.Message}).");
            }
        }

        /// <summary>
        /// Zavolá Steam a spolkne jeho selhání. Steam může kdykoli spadnout,
        /// odhlásit se nebo restartovat; hra kvůli tomu spadnout nesmí —
        /// achievement, který se nezapsal do Steamu, je pořád zapsaný lokálně.
        /// </summary>
        private void Guarded(Action action)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                action();
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException
                                              || error is EntryPointNotFoundException)
            {
                Debug.Log($"CivDle: Steam neodpověděl ({error.Message}).");
            }
        }
    }
}
