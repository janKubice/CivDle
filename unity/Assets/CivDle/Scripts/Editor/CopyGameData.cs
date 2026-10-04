#nullable enable
using System;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CivDle.Editor
{
    /// <summary>
    /// Po buildu přidá vedle <c>CivDle.exe</c> to, co hra čte z disku:
    /// <c>data/</c> (obsah), v plné hře <c>mods/</c>, <c>build-info.json</c>
    /// a v Development buildu <c>steam_appid.txt</c>.
    ///
    /// <para>Stejné rozložení jako MonoGame distribuce — data zůstávají
    /// viditelná a editovatelná (modování, ladění balancu), návody pro moddery
    /// platí dál (docs/unity/02-architektura.md §10). Demo mody nepřibaluje:
    /// ukázka má ukazovat hru tak, jak ji autor postavil.</para>
    /// </summary>
    public sealed class CopyGameData : IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPostprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneWindows64)
            {
                return;
            }

            string exeDirectory = Path.GetDirectoryName(report.summary.outputPath) ?? ".";
            string root = BuildScript.RepositoryRoot;
            var request = BuildScript.Current;
            bool demo = request?.Edition == BuildEdition.Demo;
            bool development = (report.summary.options & BuildOptions.Development) != 0;

            CopyDirectory(Path.Combine(root, "data"), Path.Combine(exeDirectory, "data"));
            if (!demo)
            {
                CopyDirectory(Path.Combine(root, "mods"), Path.Combine(exeDirectory, "mods"));
            }

            // Steam App ID jen pro vývoj: v distribuci ho Steam zná z toho, jak hru
            // spustil, a přibalený soubor by šel přepsat na cizí ID.
            string appIdFile = Path.Combine(exeDirectory, "steam_appid.txt");
            if (development)
            {
                File.WriteAllText(appIdFile, demo ? "5262680" : "5045220");
            }
            else if (File.Exists(appIdFile))
            {
                File.Delete(appIdFile);
            }

            string burstDebug = Path.Combine(exeDirectory, "CivDle_BurstDebugInformation_DoNotShip");
            if (Directory.Exists(burstDebug))
            {
                Directory.Delete(burstDebug, recursive: true);
            }

            var info = new BuildInfo
            {
                version = request?.Version ?? PlayerSettings.bundleVersion,
                commit = request?.Commit ?? string.Empty,
                edition = demo ? "demo" : "full",
                configuration = development ? "Development" : "Release",
                platform = "win64",
                unity = Application.unityVersion,
                builtAtUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
            };
            File.WriteAllText(Path.Combine(exeDirectory, "build-info.json"), JsonUtility.ToJson(info, prettyPrint: true));
        }

        private static void CopyDirectory(string source, string destination)
        {
            if (!Directory.Exists(source))
            {
                throw new BuildFailedException($"Chybí složka '{source}' — build by neměl obsah.");
            }

            if (Directory.Exists(destination))
            {
                Directory.Delete(destination, recursive: true);
            }

            foreach (string directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                Directory.CreateDirectory(directory.Replace(source, destination));
            }

            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                File.Copy(file, file.Replace(source, destination), overwrite: true);
            }
        }

        /// <summary>Obsah <c>build-info.json</c> (pole malými písmeny kvůli JsonUtility a čitelnosti).</summary>
        [Serializable]
        private sealed class BuildInfo
        {
            public string version = string.Empty;
            public string commit = string.Empty;
            public string edition = string.Empty;
            public string configuration = string.Empty;
            public string platform = string.Empty;
            public string unity = string.Empty;
            public string builtAtUtc = string.Empty;
        }
    }
}
