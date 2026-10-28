#nullable enable
using System;

namespace CivDle.UI
{
    /// <summary>V jaké fázi je nahrávání do Workshopu.</summary>
    public enum UploadStage
    {
        /// <summary>Nic neběží.</summary>
        Idle,

        /// <summary>Zakládá se položka ve Workshopu.</summary>
        Creating,

        /// <summary>Nahrávají se soubory.</summary>
        Uploading,

        /// <summary>Hotovo; <see cref="IWorkshopUpload.PublishedId"/> nese ID položky.</summary>
        Done,

        /// <summary>Nepovedlo se; důvod je v <see cref="IWorkshopUpload.Error"/>.</summary>
        Failed,
    }

    /// <summary>
    /// Nahrání modu do Steam Workshopu, jak ho vidí obrazovka (správce modů).
    ///
    /// <para><b>Proč rozhraní:</b> UI na Steamworks nezávisí — implementaci
    /// (<c>CivDle.App.Platform.SteamWorkshopUpload</c>) dodá kompoziční kořen,
    /// jen když Steam běží. Bez něj se tlačítko „Publikovat" neukáže.</para>
    ///
    /// <para><b>Nic se nečeká:</b> publikace je asynchronní (založit položku →
    /// naplnit → odeslat) a obrazovka se jen ptá na <see cref="Stage"/>
    /// a <see cref="Progress"/> a mezitím normálně kreslí.</para>
    /// </summary>
    public interface IWorkshopUpload : IDisposable
    {
        /// <summary>V jaké fázi to je.</summary>
        UploadStage Stage { get; }

        /// <summary>Postup nahrávání 0–1 (jen ve fázi <see cref="UploadStage.Uploading"/>).</summary>
        double Progress { get; }

        /// <summary>ID publikované položky, když se to povedlo.</summary>
        ulong PublishedId { get; }

        /// <summary>Proč to selhalo (lokalizační klíč), nebo prázdné.</summary>
        string Error { get; }

        /// <summary>Musí autor odsouhlasit pravidla Workshopu v prohlížeči? Do té doby je položka skrytá.</summary>
        bool NeedsLegalAgreement { get; }

        /// <summary>Běží to zrovna?</summary>
        bool IsRunning { get; }

        /// <summary>
        /// Rozjede publikaci. <c>false</c>, když se ani nedá začít (chybí složka,
        /// jméno, náhled je moc velký) — to je odpověď hned, důvod v <see cref="Error"/>.
        /// </summary>
        bool Begin(string folder, string title, string description, string previewFile);

        /// <summary>Dočte postup; volá se jednou za snímek, dokud <see cref="IsRunning"/>.</summary>
        void Update();
    }
}
