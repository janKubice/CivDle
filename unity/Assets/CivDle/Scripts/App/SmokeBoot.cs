#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using CivDle.Core.Content;
using CivDle.Core.Content.Mods;
using CivDle.Core.Diagnostics;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.App
{
    /// <summary>
    /// Kontrola startu (<c>--smoke-boot</c>) a spiky fáze F0
    /// (docs/unity/04-roadmapa.md): ověří v Unity přesně to, na čem stojí celý
    /// plán převodu.
    ///
    /// <list type="number">
    /// <item><description><b>JSON v Unity:</b> načte obsah Domoviny, všech
    /// světů galaxie, jazyky a mody přes System.Text.Json z NuGetu.</description></item>
    /// <item><description><b>Determinismus:</b> spočítá otisk sondy
    /// <see cref="DeterminismProbe"/> — porovná se s tím, co spočítá CoreCLR
    /// v testech jádra.</description></item>
    /// <item><description><b>Savy:</b> uloží a načte novou hru (do dočasné
    /// složky) a jen <b>přečte</b> hráčův hlavní save, pokud existuje — nikdy
    /// do něj nezapisuje.</description></item>
    /// </list>
    ///
    /// <para>Vrací návratový kód procesu: 0 = vše proběhlo, 1 = chyba (detail
    /// ve zprávě). Rozdíl otisků chybou není (rozhodnutí Q13).</para>
    /// </summary>
    public static class SmokeBoot
    {
        /// <summary>Spustí kontrolu, zapíše zprávu a vrátí návratový kód.</summary>
        /// <param name="reportPath">Soubor se zprávou; vedle něj vznikne i otisk a zkušební save.</param>
        public static int Run(ContentPaths paths, string? reportPath)
        {
            var report = new StringBuilder();
            int exitCode = 0;
            var clock = Stopwatch.StartNew();
            string outputDirectory = reportPath is null
                ? Path.Combine(Path.GetTempPath(), "CivDle-smoke")
                : Path.GetDirectoryName(Path.GetFullPath(reportPath)) ?? ".";
            Directory.CreateDirectory(outputDirectory);

            report.AppendLine("CivDle smoke-boot (Unity)");
            report.AppendLine($"runtime: {Environment.Version} ({System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription})");
            report.AppendLine($"edice: {(Edition.IsDemo ? "demo" : "plná")}");
            report.AppendLine($"data: {paths.DataDirectory}");
            report.AppendLine($"mody: {paths.ModsDirectory}");

            try
            {
                // 1) Obsah — JSON přes System.Text.Json v Mono.
                IReadOnlyList<ModPackage> mods = Edition.IsDemo
                    ? Array.Empty<ModPackage>()
                    : ModCatalog.Discover(paths.ModsDirectory);
                var content = new ContentLoader().LoadFrom(paths.DataDirectory, mods);
                if (Edition.IsDemo)
                {
                    content.EnableDemoEdition();
                }

                report.AppendLine($"obsah: {content.Buildings.Count} budov, {content.Resources.Count} surovin, "
                    + $"{content.Techs.Count} technologií, {content.Languages.Count} jazyků, {mods.Count} modů ({clock.ElapsedMilliseconds} ms)");

                var galaxy = new GalaxyContent(paths.DataDirectory, mods, content);
                foreach (var world in content.Galaxy.Colonies)
                {
                    var colony = galaxy.For(world.Id);
                    report.AppendLine($"  svět {world.Id}: {colony.Buildings.Count} budov, {colony.Resources.Count} surovin, {colony.Techs.Count} technologií");
                }

                // 2) Determinismus — otisk sondy na Duně.
                clock.Restart();
                var fingerprint = DeterminismProbe.Run(galaxy.For(DeterminismProbe.WorldId));
                report.AppendLine($"sonda determinismu ({clock.ElapsedMilliseconds} ms): {fingerprint}");
                File.WriteAllText(Path.Combine(outputDirectory, "determinism-mono.txt"), fingerprint.ToString());

                // 3) Domovina: nová hra, tik, uložit, načíst.
                clock.Restart();
                var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
                long seed = DeterminismProbe.Seed;
                var simulation = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, seed), seed);
                for (int i = 0; i < 1000; i++)
                {
                    simulation.Tick();
                }

                string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
                string savePath = Path.Combine(outputDirectory, "spike-unity.civdle");
                var store = new SaveStore(savePath);
                bool saved = store.TrySave(simulation, new SaveMetadata(seed, sizeId, preset.Id, DateTime.UtcNow));
                var loaded = store.TryLoad(galaxy, out string? loadError);
                if (!saved || loaded is null)
                {
                    report.AppendLine($"CHYBA: uložení/načtení nové hry selhalo (uloženo={saved}, chyba={loadError})");
                    exitCode = 1;
                }
                else
                {
                    var before = SimulationFingerprint.Of(simulation);
                    var after = SimulationFingerprint.Of(loaded.Simulation);
                    report.AppendLine($"save: uloženo a načteno ({clock.ElapsedMilliseconds} ms), {new FileInfo(savePath).Length} B, "
                        + $"stav {(before.Equals(after) ? "shodný" : "SE LIŠÍ")}");
                    report.AppendLine($"  před: {before}");
                    report.AppendLine($"  po:   {after}");
                }

                // 4) Hráčovy savy z MonoGame verze — jen čtení, nikdy zápis.
                //    Save, který nejde načíst, je VAROVÁNÍ, ne chyba buildu: vypovídá
                //    o datech hráče, ne o tom, jestli je build v pořádku (a na cizím
                //    stroji savy vůbec nejsou).
                foreach (string playerSave in PlayerSaves(paths))
                {
                    var player = new SaveStore(playerSave).TryLoad(galaxy, out string? playerError);
                    string name = Path.GetFileName(playerSave);
                    report.AppendLine(player is null
                        ? $"hráčův save {name}: VAROVÁNÍ — nejde načíst ({playerError})"
                        : $"hráčův save {name}: načten (jen čtení) — seed {player.Metadata.Seed}, "
                          + $"{player.Simulation.Buildings.Length} budov, {player.Simulation.Population:0} obyvatel, "
                          + $"galaxie {(player.Galaxy is null ? "ne" : "ano")}");
                }
            }
            catch (Exception error)
            {
                report.AppendLine("CHYBA: " + error);
                exitCode = 1;
            }

            report.AppendLine(exitCode == 0 ? "VÝSLEDEK: OK" : "VÝSLEDEK: CHYBA");
            string text = report.ToString();
            UnityEngine.Debug.Log(text);
            if (reportPath is not null)
            {
                File.WriteAllText(reportPath, text, new UTF8Encoding(false));
            }

            return exitCode;
        }

        /// <summary>Hlavní save, rozehraná výzva a archiv měst — co z toho na stroji je.</summary>
        private static IEnumerable<string> PlayerSaves(ContentPaths paths)
        {
            string saves = Path.GetDirectoryName(paths.MainSavePath) ?? ".";
            foreach (string name in new[] { "save.civdle", "challenge.civdle" })
            {
                string path = Path.Combine(saves, name);
                if (File.Exists(path))
                {
                    yield return path;
                }
            }

            string archive = Path.Combine(saves, "archiv");
            if (Directory.Exists(archive))
            {
                foreach (string path in Directory.GetFiles(archive, "*.civdle"))
                {
                    yield return path;
                }
            }
        }
    }
}
