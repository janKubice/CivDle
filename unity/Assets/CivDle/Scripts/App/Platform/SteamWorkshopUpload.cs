#nullable enable
using System;
using System.IO;
using CivDle.UI;
using Steamworks;

namespace CivDle.App.Platform
{
    /// <summary>
    /// Nahrání modu do Steam Workshopu (převod MonoGame <c>WorkshopUpload</c>).
    ///
    /// <para><b>Asynchronní ve třech krocích</b> (založit položku → naplnit ji →
    /// odeslat), každý může doběhnout o vteřiny později. Stav drží tahle třída,
    /// obrazovka se jen ptá (<see cref="IWorkshopUpload"/>) — zamrzlé okno je
    /// horší než pomalé nahrávání. Callbacky pumpuje
    /// <see cref="SteamPlatformServices.Pump"/>.</para>
    ///
    /// <para><b>Na co se při první publikaci narazí:</b> Steam chce odsouhlasit
    /// pravidla Workshopu v prohlížeči — do té doby je položka skrytá; náhled má
    /// limit 1 MB. Obojí jde hráči jako věta, ne jako číslo chyby.</para>
    /// </summary>
    public sealed class SteamWorkshopUpload : IWorkshopUpload
    {
        /// <summary>Strop náhledového obrázku, který Steam přijme.</summary>
        public const long MaxPreviewBytes = 1024 * 1024;

        private readonly uint _appId;
        private CallResult<CreateItemResult_t>? _createResult;
        private CallResult<SubmitItemUpdateResult_t>? _submitResult;

        private string _folder = string.Empty;
        private string _title = string.Empty;
        private string _description = string.Empty;
        private string _previewFile = string.Empty;
        private UGCUpdateHandle_t _update;
        private bool _disposed;

        /// <param name="appId">App ID edice (<see cref="Edition.SteamAppId"/>) — mod se publikuje pod ni.</param>
        public SteamWorkshopUpload(uint appId) => _appId = appId;

        public UploadStage Stage { get; private set; } = UploadStage.Idle;

        public double Progress { get; private set; }

        public ulong PublishedId { get; private set; }

        public string Error { get; private set; } = string.Empty;

        public bool NeedsLegalAgreement { get; private set; }

        public bool IsRunning => Stage == UploadStage.Creating || Stage == UploadStage.Uploading;

        public bool Begin(string folder, string title, string description, string previewFile)
        {
            if (IsRunning)
            {
                return false;
            }

            Error = string.Empty;
            NeedsLegalAgreement = false;
            PublishedId = 0;
            Progress = 0;
            if (CheckInput(folder, title, previewFile) is { } problem)
            {
                Fail(problem);
                return false;
            }

            _folder = Path.GetFullPath(folder); // Steam chce absolutní cestu
            _title = title.Trim();
            _description = description ?? string.Empty;
            _previewFile = string.IsNullOrEmpty(previewFile) ? string.Empty : Path.GetFullPath(previewFile);

            try
            {
                // Napřed volání (bez Steamu vyhodí), teprve pak registrace
                // odpovědi — bez Steamu se tak k nativní knihovně nic nepřihlásí.
                var call = SteamUGC.CreateItem(new AppId_t(_appId), EWorkshopFileType.k_EWorkshopFileTypeCommunity);
                _createResult ??= CallResult<CreateItemResult_t>.Create(OnCreated);
                _createResult.Set(call);
                Stage = UploadStage.Creating;
                return true;
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException
                                              || error is EntryPointNotFoundException)
            {
                Fail("workshop.error.noSteam");
                return false;
            }
        }

        public void Update()
        {
            if (Stage != UploadStage.Uploading)
            {
                return;
            }

            try
            {
                SteamUGC.GetItemUpdateProgress(_update, out ulong done, out ulong total);
                Progress = total > 0 ? Math.Max(0, Math.Min(1, done / (double)total)) : 0;
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException
                                              || error is EntryPointNotFoundException)
            {
                Fail("workshop.error.noSteam");
            }
        }

        /// <summary>
        /// Co jde zkontrolovat hned, než se cokoli pošle Steamu (lokalizační
        /// klíč problému, nebo <c>null</c>) — odpověď za vteřinu, ne po minutě
        /// nahrávání.
        /// </summary>
        public static string? CheckInput(string folder, string title, string previewFile)
        {
            if (!Directory.Exists(folder))
            {
                return "workshop.error.noFolder";
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                return "workshop.error.noTitle";
            }

            if (!string.IsNullOrEmpty(previewFile) && File.Exists(previewFile)
                && new FileInfo(previewFile).Length > MaxPreviewBytes)
            {
                return "workshop.error.previewTooBig";
            }

            return null;
        }

        /// <summary>
        /// Steamovský výsledek jako lokalizační klíč. Vyjmenované jsou jen ty,
        /// se kterými autor může něco udělat; zbytek dostane obecnou hlášku.
        /// </summary>
        public static string ResultKey(EResult result) => result switch
        {
            EResult.k_EResultInsufficientPrivilege => "workshop.error.banned",
            EResult.k_EResultTimeout => "workshop.error.timeout",
            EResult.k_EResultNotLoggedOn => "workshop.error.noSteam",
            EResult.k_EResultLimitExceeded => "workshop.error.quota",
            EResult.k_EResultFileNotFound => "workshop.error.noFolder",
            EResult.k_EResultAccessDenied => "workshop.error.accessDenied",
            _ => "workshop.error.generic",
        };

        private void OnCreated(CreateItemResult_t result, bool ioFailure)
        {
            if (_disposed)
            {
                return;
            }

            if (ioFailure || result.m_eResult != EResult.k_EResultOK)
            {
                Fail(ResultKey(ioFailure ? EResult.k_EResultIOFailure : result.m_eResult));
                return;
            }

            PublishedId = result.m_nPublishedFileId.m_PublishedFileId;

            // U první publikace: dokud autor neodsouhlasí pravidla v prohlížeči,
            // položka zůstane skrytá. Není to chyba, ale musí se to říct.
            NeedsLegalAgreement = result.m_bUserNeedsToAcceptWorkshopLegalAgreement;

            try
            {
                _update = SteamUGC.StartItemUpdate(new AppId_t(_appId), result.m_nPublishedFileId);
                SteamUGC.SetItemTitle(_update, _title);
                SteamUGC.SetItemDescription(_update, _description);
                SteamUGC.SetItemContent(_update, _folder);
                SteamUGC.SetItemVisibility(_update, ERemoteStoragePublishedFileVisibility.k_ERemoteStoragePublishedFileVisibilityPublic);
                SteamUGC.SetItemTags(_update, new[] { "mod" });
                if (_previewFile.Length > 0 && File.Exists(_previewFile))
                {
                    SteamUGC.SetItemPreview(_update, _previewFile);
                }

                _submitResult ??= CallResult<SubmitItemUpdateResult_t>.Create(OnSubmitted);
                _submitResult.Set(SteamUGC.SubmitItemUpdate(_update, "CivDle"));
                Stage = UploadStage.Uploading;
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException
                                              || error is EntryPointNotFoundException)
            {
                Fail("workshop.error.noSteam");
            }
        }

        private void OnSubmitted(SubmitItemUpdateResult_t result, bool ioFailure)
        {
            if (_disposed)
            {
                return;
            }

            if (ioFailure || result.m_eResult != EResult.k_EResultOK)
            {
                Fail(ResultKey(ioFailure ? EResult.k_EResultIOFailure : result.m_eResult));
                return;
            }

            NeedsLegalAgreement |= result.m_bUserNeedsToAcceptWorkshopLegalAgreement;
            Progress = 1;
            Stage = UploadStage.Done;
        }

        private void Fail(string key)
        {
            Error = key;
            Stage = UploadStage.Failed;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _createResult?.Dispose();
            _submitResult?.Dispose();
        }
    }
}
