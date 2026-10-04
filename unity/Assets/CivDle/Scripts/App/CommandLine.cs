#nullable enable
using System;

namespace CivDle.App
{
    /// <summary>
    /// Přepínače příkazové řádky hry.
    ///
    /// <para>Stejné přepínače jako MonoGame verze (<c>--capture</c>,
    /// <c>--smoke</c>, …) přibývají postupně s fázemi převodu; teď je tu
    /// <c>--smoke-boot</c> z F0: načíst obsah, odtikat, ověřit savy a skončit
    /// s návratovým kódem (0 = v pořádku).</para>
    /// </summary>
    public sealed class CommandLine
    {
        private CommandLine(bool smokeBoot, string? smokeReport)
        {
            SmokeBoot = smokeBoot;
            SmokeReport = smokeReport;
        }

        /// <summary>Spustit kontrolu startu a skončit (build skript, CI).</summary>
        public bool SmokeBoot { get; }

        /// <summary>Kam zapsat zprávu kontroly startu; null = jen do logu.</summary>
        public string? SmokeReport { get; }

        /// <summary>Je to automatický běh, při kterém nesmí vyskočit žádné okno?</summary>
        public bool IsAutomated => SmokeBoot;

        public static CommandLine Parse(string[] args)
        {
            bool smokeBoot = Array.IndexOf(args, "--smoke-boot") >= 0;
            return new CommandLine(smokeBoot, ValueAfter(args, "--smoke-report"));
        }

        private static string? ValueAfter(string[] args, string flag)
        {
            int index = Array.IndexOf(args, flag);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
