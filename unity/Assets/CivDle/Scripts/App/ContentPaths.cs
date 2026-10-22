#nullable enable
using System;
using System.IO;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Kde hra hledá obsah, mody a profil hráče.
    ///
    /// <para><b>Data jsou jen jedna:</b> v editoru se čte rovnou
    /// <c>&lt;repo&gt;/data</c> a <c>&lt;repo&gt;/mods</c> (žádná kopie, žádná
    /// synchronizace); hotový build je má vedle <c>CivDle.exe</c> — stejné
    /// rozložení jako MonoGame verze, takže návody pro moddery platí dál
    /// (docs/unity/02-architektura.md §10).</para>
    ///
    /// <para><b>Profil</b> (savy, nastavení) zůstává v
    /// <c>%APPDATA%\CivDle</c>, ne v <c>Application.persistentDataPath</c> —
    /// jinak by hráčům osiřely savy z MonoGame verze a Steam Cloud by hledal
    /// jinde.</para>
    ///
    /// <para><b>V editoru se do skutečného profilu nezapisuje:</b> nastavení,
    /// savy a logy jdou do <c>&lt;repo&gt;/dist/unity/editor-profile</c>
    /// (<see cref="ProfileDirectory"/>). Skutečný profil hráče
    /// (<see cref="PlayerProfileDirectory"/>) se v editoru jen čte — testy si
    /// z něj berou archivovaná města, nastavení se z něj převezme jako výchozí.
    /// Hotová hra má obě cesty stejné.</para>
    /// </summary>
    public sealed class ContentPaths
    {
        public ContentPaths(string dataDirectory, string modsDirectory, string profileDirectory, string? playerProfileDirectory = null)
        {
            DataDirectory = dataDirectory;
            ModsDirectory = modsDirectory;
            ProfileDirectory = profileDirectory;
            PlayerProfileDirectory = playerProfileDirectory ?? profileDirectory;
        }

        /// <summary>Složka s JSON definicemi obsahu.</summary>
        public string DataDirectory { get; }

        /// <summary>Složka s mody.</summary>
        public string ModsDirectory { get; }

        /// <summary>Kam hra zapisuje: nastavení, savy, crash.log (v editoru mimo skutečný profil).</summary>
        public string ProfileDirectory { get; }

        /// <summary>Skutečný profil hráče (<c>%APPDATA%\CivDle</c>) — v editoru jen ke čtení.</summary>
        public string PlayerProfileDirectory { get; }

        /// <summary>Soubor nastavení.</summary>
        public string SettingsPath => Path.Combine(ProfileDirectory, "settings.json");

        /// <summary>Hlavní slot savu.</summary>
        public string MainSavePath => Path.Combine(ProfileDirectory, "saves", "save.civdle");

        /// <summary>
        /// Dočasný profil pro nástroje (focení do obchodu, trailer): hra v něm
        /// ukládá, odemyká achievementy a zapisuje kroniku podle libosti a profil
        /// hráče zůstane netknutý. Nastavení (jazyk) se z hráčova profilu jen čte.
        /// </summary>
        public ContentPaths ForTool(string name) => new ContentPaths(
            DataDirectory, ModsDirectory,
            Path.Combine(Path.GetTempPath(), $"civdle-{name}-{Guid.NewGuid():N}"),
            PlayerProfileDirectory);

        /// <summary>Rozhodne podle toho, jestli běží editor, nebo hotový build.</summary>
        public static ContentPaths Resolve()
        {
            // Editor: Application.dataPath = <repo>/unity/Assets → kořen repa je o dvě výš.
            // Build:  Application.dataPath = <složka exe>/CivDle_Data → složka exe je o jednu výš.
            string root = Application.isEditor
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."))
                : Path.GetDirectoryName(Application.dataPath) ?? ".";

            string player = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CivDle");
            string profile = Application.isEditor
                ? Path.Combine(root, "dist", "unity", "editor-profile")
                : player;

            return new ContentPaths(Path.Combine(root, "data"), Path.Combine(root, "mods"), profile, player);
        }
    }
}
