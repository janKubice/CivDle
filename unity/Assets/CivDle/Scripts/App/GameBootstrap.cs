#nullable enable
using System;
using System.IO;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Kompoziční kořen hry (scéna <c>Boot</c>) — obdoba <c>Program.cs</c>
    /// a <c>CivDleGame</c> z MonoGame verze.
    ///
    /// <para><b>Stav F0:</b> umí kontrolu startu (<c>--smoke-boot</c>) a při
    /// běžném startu načte obsah a ohlásí ho do logu. Služby, scény Menu/Game
    /// a svět přibývají od F1 (docs/unity/04-roadmapa.md).</para>
    ///
    /// <para>Herní logika tu není: kořen jen skládá závislosti a předává je dál
    /// (DI bez singletonů, CLAUDE.md).</para>
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour
    {
        private void Start()
        {
            var commandLine = CommandLine.Parse(Environment.GetCommandLineArgs());
            var paths = ContentPaths.Resolve();

            if (commandLine.SmokeBoot)
            {
                int exitCode = SmokeBoot.Run(paths, commandLine.SmokeReport);
                Quit(exitCode);
                return;
            }

            try
            {
                var mods = Edition.IsDemo ? Array.Empty<ModPackage>() : ModCatalog.Discover(paths.ModsDirectory);
                var content = new ContentLoader().LoadFrom(paths.DataDirectory, mods);
                Debug.Log($"CivDle: obsah načten z {paths.DataDirectory} — {content.Buildings.Count} budov, {content.Resources.Count} surovin.");
            }
            catch (Exception error)
            {
                // Chybová obrazovka přijde ve F3; do té doby aspoň crash.log jako v MonoGame verzi.
                Debug.LogException(error);
                WriteCrashLog(paths, error);
            }
        }

        private static void Quit(int exitCode)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit(exitCode);
#endif
        }

        private static void WriteCrashLog(ContentPaths paths, Exception error)
        {
            try
            {
                Directory.CreateDirectory(paths.ProfileDirectory);
                File.WriteAllText(Path.Combine(paths.ProfileDirectory, "crash.log"), error.ToString());
            }
            catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException)
            {
                // Nemožnost zapsat log nesmí přebít hlášení chyby — ta je už v Player.log.
            }
        }
    }
}
