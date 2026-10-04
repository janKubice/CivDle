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
    /// </summary>
    public sealed class ContentPaths
    {
        public ContentPaths(string dataDirectory, string modsDirectory, string profileDirectory)
        {
            DataDirectory = dataDirectory;
            ModsDirectory = modsDirectory;
            ProfileDirectory = profileDirectory;
        }

        /// <summary>Složka s JSON definicemi obsahu.</summary>
        public string DataDirectory { get; }

        /// <summary>Složka s mody.</summary>
        public string ModsDirectory { get; }

        /// <summary>Profil hráče: nastavení, savy, crash.log.</summary>
        public string ProfileDirectory { get; }

        /// <summary>Hlavní slot savu.</summary>
        public string MainSavePath => Path.Combine(ProfileDirectory, "saves", "save.civdle");

        /// <summary>Rozhodne podle toho, jestli běží editor, nebo hotový build.</summary>
        public static ContentPaths Resolve()
        {
            // Editor: Application.dataPath = <repo>/unity/Assets → kořen repa je o dvě výš.
            // Build:  Application.dataPath = <složka exe>/CivDle_Data → složka exe je o jednu výš.
            string root = Application.isEditor
                ? Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."))
                : Path.GetDirectoryName(Application.dataPath) ?? ".";

            string profile = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CivDle");

            return new ContentPaths(Path.Combine(root, "data"), Path.Combine(root, "mods"), profile);
        }
    }
}
