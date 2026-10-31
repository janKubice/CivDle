#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using CivDle.Core.Platform;
using Steamworks;

namespace CivDle.App.Platform
{
    /// <summary>
    /// Sdílené žebříčky Steamu: najdou se (nebo založí) podle definic hry,
    /// skóre se nahrává „nech lepší" a špička se stahuje do mezipaměti.
    ///
    /// <para><b>Všechno je asynchronní</b> — Steam odpoví až v
    /// <c>SteamAPI.RunCallbacks</c> o pár snímků později. Hra se proto ptá na
    /// mezipaměť (<see cref="Top"/>, <see cref="Player"/>) a obrazovka se
    /// překreslí, když se změní <see cref="Revision"/>. Skóre poslané dřív, než
    /// je žebříček nalezený, počká ve frontě.</para>
    ///
    /// <para><b>Hra žebříčky zakládá sama</b> (<c>FindOrCreateLeaderboard</c>
    /// s řazením a zobrazením z <see cref="LeaderboardDef"/>), ve Steamworks se
    /// ručně zadávat nemusí. Hodnoty nad int32 převádí
    /// <see cref="LeaderboardScores"/>; přesná hodnota jede v detailech zápisu
    /// (dvě čísla int32), takže ji hra ukáže přesně.</para>
    /// </summary>
    public sealed class SteamLeaderboards : IDisposable
    {
        /// <summary>Kolik zápisů špičky se stahuje.</summary>
        public const int TopCount = 10;

        /// <summary>Jak často se smí špička téhož žebříčku stáhnout znovu.</summary>
        private const double RefreshSeconds = 60;

        private readonly Dictionary<string, Board> _boards = new Dictionary<string, Board>(StringComparer.Ordinal);
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _disposed;

        /// <summary>Roste, když dorazí nová data (obrazovka se překreslí).</summary>
        public int Revision { get; private set; }

        /// <summary>Žebříčky hry (statické i výzev). Volá kořen po načtení obsahu.</summary>
        public void Define(IEnumerable<LeaderboardDef> definitions)
        {
            foreach (var definition in definitions)
            {
                if (!_boards.ContainsKey(definition.Id))
                {
                    _boards.Add(definition.Id, new Board(definition));
                }
            }
        }

        /// <summary>Nahraje skóre (Steam si nechá lepší z nového a starého).</summary>
        public void Submit(string id, long value)
        {
            if (_disposed || !_boards.TryGetValue(id, out var board))
            {
                return;
            }

            board.Pending = board.Pending is { } pending && Better(board.Definition, pending, value) ? pending : value;
            if (board.Found)
            {
                Upload(board);
            }
            else
            {
                Find(board);
            }
        }

        /// <summary>Špička z mezipaměti (prázdná, dokud nedorazí); starší než minuta se obnoví.</summary>
        public IReadOnlyList<LeaderboardEntry> Top(string id)
        {
            if (!_boards.TryGetValue(id, out var board))
            {
                return Array.Empty<LeaderboardEntry>();
            }

            if (_clock.Elapsed.TotalSeconds - board.DownloadedAt > RefreshSeconds)
            {
                Refresh(id);
            }

            return board.Top;
        }

        /// <summary>Má žebříček stažená data (aspoň jednou)?</summary>
        public bool HasData(string id) => _boards.TryGetValue(id, out var board) && board.Received;

        /// <summary>Hráčův zápis (pořadí), nebo <c>null</c>.</summary>
        public LeaderboardEntry? Player(string id) => _boards.TryGetValue(id, out var board) ? board.Player : null;

        /// <summary>Požádá o čerstvou špičku a hráčovo pořadí.</summary>
        public void Refresh(string id)
        {
            if (_disposed || !_boards.TryGetValue(id, out var board))
            {
                return;
            }

            board.WantsDownload = true;
            if (board.Found)
            {
                Download(board);
            }
            else
            {
                Find(board);
            }
        }

        public void Dispose()
        {
            _disposed = true;
            foreach (var board in _boards.Values)
            {
                board.Dispose();
            }
        }

        private void Find(Board board)
        {
            if (board.Finding)
            {
                return;
            }

            board.Finding = true;
            var definition = board.Definition;
            var call = SteamUserStats.FindOrCreateLeaderboard(
                definition.Id,
                definition.Ascending ? ELeaderboardSortMethod.k_ELeaderboardSortMethodAscending : ELeaderboardSortMethod.k_ELeaderboardSortMethodDescending,
                definition.IsTime ? ELeaderboardDisplayType.k_ELeaderboardDisplayTypeTimeMilliSeconds : ELeaderboardDisplayType.k_ELeaderboardDisplayTypeNumeric);
            board.FindResult ??= CallResult<LeaderboardFindResult_t>.Create((result, ioFailure) => OnFound(board, result, ioFailure));
            board.FindResult.Set(call);
        }

        private void OnFound(Board board, LeaderboardFindResult_t result, bool ioFailure)
        {
            board.Finding = false;
            if (_disposed || ioFailure || result.m_bLeaderboardFound == 0)
            {
                return;
            }

            board.Handle = result.m_hSteamLeaderboard;
            board.Found = true;
            if (board.Pending.HasValue)
            {
                Upload(board);
            }

            if (board.WantsDownload)
            {
                Download(board);
            }
        }

        private void Upload(Board board)
        {
            if (board.Pending is not { } value)
            {
                return;
            }

            board.Pending = null;
            int score = LeaderboardScores.ToPlatform(board.Definition.Scale, value);
            board.Details[0] = (int)(value >> 32);
            board.Details[1] = (int)(value & 0xFFFFFFFF);
            var call = SteamUserStats.UploadLeaderboardScore(
                board.Handle, ELeaderboardUploadScoreMethod.k_ELeaderboardUploadScoreMethodKeepBest, score, board.Details, board.Details.Length);
            board.UploadResult ??= CallResult<LeaderboardScoreUploaded_t>.Create((result, ioFailure) =>
            {
                // Nové pořadí a špička: stáhnout znovu, ať obrazovka ukáže výsledek.
                if (!ioFailure && result.m_bSuccess != 0 && result.m_bScoreChanged != 0)
                {
                    board.DownloadedAt = double.MinValue + 1;
                    Refresh(board.Definition.Id);
                }
            });
            board.UploadResult.Set(call);
        }

        private void Download(Board board)
        {
            if (board.Downloading)
            {
                return;
            }

            board.Downloading = true;
            board.WantsDownload = false;
            board.DownloadedAt = _clock.Elapsed.TotalSeconds;
            var top = SteamUserStats.DownloadLeaderboardEntries(board.Handle, ELeaderboardDataRequest.k_ELeaderboardDataRequestGlobal, 1, TopCount);
            board.TopResult ??= CallResult<LeaderboardScoresDownloaded_t>.Create((result, ioFailure) =>
            {
                board.Downloading = false;
                if (!ioFailure)
                {
                    board.Top = Read(board, result);
                    board.Received = true;
                    Revision++;
                }
            });
            board.TopResult.Set(top);

            var around = SteamUserStats.DownloadLeaderboardEntries(board.Handle, ELeaderboardDataRequest.k_ELeaderboardDataRequestGlobalAroundUser, 0, 0);
            board.PlayerResult ??= CallResult<LeaderboardScoresDownloaded_t>.Create((result, ioFailure) =>
            {
                if (!ioFailure)
                {
                    var entries = Read(board, result);
                    board.Player = entries.Count > 0 ? entries[0] : (LeaderboardEntry?)null;
                    Revision++;
                }
            });
            board.PlayerResult.Set(around);
        }

        private static IReadOnlyList<LeaderboardEntry> Read(Board board, LeaderboardScoresDownloaded_t result)
        {
            var me = SteamUser.GetSteamID();
            var entries = new List<LeaderboardEntry>(result.m_cEntryCount);
            var details = new int[2];
            for (int i = 0; i < result.m_cEntryCount; i++)
            {
                if (!SteamUserStats.GetDownloadedLeaderboardEntry(result.m_hSteamLeaderboardEntries, i, out var entry, details, details.Length))
                {
                    continue;
                }

                // Přesná hodnota z detailů; bez nich (cizí verze hry) zpět ze skóre.
                long value = entry.m_cDetails >= 2
                    ? ((long)details[0] << 32) | (uint)details[1]
                    : LeaderboardScores.FromPlatform(board.Definition.Scale, entry.m_nScore);

                // Jména cizích hráčů Steam zná až po dotazu; do té doby „[unknown]".
                SteamFriends.RequestUserInformation(entry.m_steamIDUser, bRequireNameOnly: true);
                string name = SteamFriends.GetFriendPersonaName(entry.m_steamIDUser);
                entries.Add(new LeaderboardEntry(entry.m_nGlobalRank, name, value, entry.m_steamIDUser == me));
            }

            return entries;
        }

        private static bool Better(LeaderboardDef definition, long a, long b) => definition.Ascending ? a <= b : a >= b;

        /// <summary>Stav jednoho žebříčku a jeho rozběhnuté dotazy.</summary>
        private sealed class Board : IDisposable
        {
            public Board(LeaderboardDef definition) => Definition = definition;

            public LeaderboardDef Definition { get; }

            public SteamLeaderboard_t Handle;
            public bool Found;
            public bool Finding;
            public bool Downloading;
            public bool WantsDownload;
            public bool Received;
            public long? Pending;
            public double DownloadedAt = double.MinValue;
            public IReadOnlyList<LeaderboardEntry> Top = Array.Empty<LeaderboardEntry>();
            public LeaderboardEntry? Player;
            public readonly int[] Details = new int[2];
            public CallResult<LeaderboardFindResult_t>? FindResult;
            public CallResult<LeaderboardScoreUploaded_t>? UploadResult;
            public CallResult<LeaderboardScoresDownloaded_t>? TopResult;
            public CallResult<LeaderboardScoresDownloaded_t>? PlayerResult;

            public void Dispose()
            {
                FindResult?.Dispose();
                UploadResult?.Dispose();
                TopResult?.Dispose();
                PlayerResult?.Dispose();
            }
        }
    }
}
