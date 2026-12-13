#nullable enable
using System;
using System.Globalization;

namespace CivDle.App
{
    /// <summary>
    /// Přepínače příkazové řádky hry.
    ///
    /// <para>Stejné přepínače jako MonoGame verze (<c>--capture</c>,
    /// <c>--smoke</c>, …) přibývají postupně s fázemi převodu. Teď:</para>
    /// <list type="bullet">
    /// <item><description><c>--smoke-boot [--smoke-report soubor]</c> — načíst
    /// obsah, odtikat, ověřit savy a skončit s návratovým kódem (0 = OK).</description></item>
    /// <item><description><c>--load soubor</c> — rovnou hrát daný save (vývoj,
    /// archiv měst).</description></item>
    /// <item><description><c>--new-game [seed]</c> — rovnou novou hru.</description></item>
    /// <item><description><c>--shot soubor [--shot-frames N]</c> — po N snímcích
    /// (výchozí 90) vyfotí obrazovku do PNG a skončí; vizuální kontrola převodu.</description></item>
    /// <item><description><c>--capture složka [--druha | --promo | --look]</c> — vypěstuje
    /// města, nafotí sadu snímků do obchodu (druhou sadu s <c>--druha</c>,
    /// propagační se světy galaxie s <c>--promo</c>, kontrolní sadu vzhledu
    /// s <c>--look</c>) a skončí.</description></item>
    /// <item><description><c>--capsules složka [--druha]</c> — podklady pro kapsle
    /// obchodu v rozměrech Steamu a skončí.</description></item>
    /// <item><description><c>--smoke [zpráva]</c> — projede nástroje, odbočky,
    /// kartu, video a save v hotové hře a skončí s kódem (0 = OK).</description></item>
    /// <item><description><c>--perf [zpráva]</c> — změří snímek při různém
    /// oddálení a tik simulace nad velkým městem a skončí.</description></item>
    /// <item><description><c>--trailer složka [--nahled]</c> — záběry do traileru
    /// jako sekvence PNG (náhled v polovičním rozlišení) a skončí.</description></item>
    /// <item><description><c>--cinematic složka [--nahled] [--zabery a,b]</c> — filmové
    /// záběry traileru (velká města a světy galaxie, časosběr dne) jako sekvence
    /// PNG; střih a hudbu k nim dělá <c>tools/promo/trailer.py</c>.</description></item>
    /// </list>
    /// </summary>
    public sealed class CommandLine
    {
        private CommandLine(bool smokeBoot, string? smokeReport, string? loadPath, bool newGame, long? seed, string? shotPath, int shotFrames, string? capturePath, bool captureSecond, bool capturePromo, bool captureLook, string? capsulesPath, bool smoke, string? smokeRunReport, bool perf, string? perfReport, string? trailerPath, bool trailerPreview, string? cinematicPath, string? cinematicShots, string? shortsPath)
        {
            ShortsPath = shortsPath;
            CinematicPath = cinematicPath;
            CinematicShots = cinematicShots;
            CapturePromo = capturePromo;
            CaptureLook = captureLook;
            TrailerPath = trailerPath;
            TrailerPreview = trailerPreview;
            Smoke = smoke;
            SmokeRunReport = smokeRunReport;
            Perf = perf;
            PerfReport = perfReport;
            CapsulesPath = capsulesPath;
            CapturePath = capturePath;
            CaptureSecond = captureSecond;
            ShotPath = shotPath;
            ShotFrames = shotFrames;
            SmokeBoot = smokeBoot;
            SmokeReport = smokeReport;
            LoadPath = loadPath;
            NewGame = newGame;
            Seed = seed;
        }

        /// <summary>Spustit kontrolu startu a skončit (build skript, CI).</summary>
        public bool SmokeBoot { get; }

        /// <summary>Kam zapsat zprávu kontroly startu; null = jen do logu.</summary>
        public string? SmokeReport { get; }

        /// <summary>Save, který se má rovnou hrát; null = výchozí (hlavní save, jinak nová hra).</summary>
        public string? LoadPath { get; }

        /// <summary>Rovnou nová hra (i když hlavní save existuje).</summary>
        public bool NewGame { get; }

        /// <summary>Seed nové hry; null = prověřený svět pro rychlý start.</summary>
        public long? Seed { get; }

        /// <summary>Kam uložit kontrolní snímek obrazovky; null = běžná hra.</summary>
        public string? ShotPath { get; }

        /// <summary>Po kolika snímcích fotit (svět se mezitím rozběhne a upeče).</summary>
        public int ShotFrames { get; }

        /// <summary>Kam nafotit snímky do obchodu (<c>--capture</c>); null = běžná hra.</summary>
        public string? CapturePath { get; }

        /// <summary>Kam natočit záběry traileru (<c>--trailer</c>); null = běžná hra.</summary>
        public string? TrailerPath { get; }

        /// <summary>Náhled traileru (<c>--nahled</c>): poloviční rozlišení, každý druhý snímek.</summary>
        public bool TrailerPreview { get; }

        /// <summary>Kam natočit filmové záběry (<c>--cinematic</c>); null = běžná hra.</summary>
        public string? CinematicPath { get; }

        /// <summary>Jen vybrané filmové záběry (<c>--zabery a,b</c>); null = všechny.</summary>
        public string? CinematicShots { get; }

        /// <summary>Kam natočit shorty — svislá videa na sítě (<c>--shorts složka [--zabery 1,2]</c>); null = běžná hra.</summary>
        public string? ShortsPath { get; }

        /// <summary>Průjezd hrou v playeru (<c>--smoke</c>).</summary>
        public bool Smoke { get; }

        /// <summary>Kam zapsat zprávu průjezdu; null = jen do logu.</summary>
        public string? SmokeRunReport { get; }

        /// <summary>Měření výkonu v playeru (<c>--perf</c>).</summary>
        public bool Perf { get; }

        /// <summary>Kam zapsat zprávu o výkonu; null = jen do logu.</summary>
        public string? PerfReport { get; }

        /// <summary>Kam vyrobit podklady kapslí (<c>--capsules</c>); null = běžná hra.</summary>
        public string? CapsulesPath { get; }

        /// <summary>Druhá sada snímků (<c>--druha</c>): co se ve hře dá dělat, ne jak vypadá.</summary>
        public bool CaptureSecond { get; }

        /// <summary>Propagační sada (<c>--promo</c>): Domovina a všech šest světů galaxie, většinou bez HUD.</summary>
        public bool CapturePromo { get; }

        /// <summary>Kontrolní sada vzhledu (<c>--look</c>): šest záběrů z propagační sady na porovnání před a po.</summary>
        public bool CaptureLook { get; }

        /// <summary>Je to automatický běh, při kterém nesmí vyskočit žádné okno?</summary>
        public bool IsAutomated => SmokeBoot || ShotPath != null || CapturePath != null || CapsulesPath != null || Smoke || Perf || TrailerPath != null || CinematicPath != null || ShortsPath != null;

        public static CommandLine Parse(string[] args)
        {
            bool smokeBoot = Array.IndexOf(args, "--smoke-boot") >= 0;
            bool newGame = Array.IndexOf(args, "--new-game") >= 0;
            string? seedText = ValueAfter(args, "--new-game");
            long? seed = seedText != null && long.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
                ? parsed
                : (long?)null;
            string? framesText = ValueAfter(args, "--shot-frames");
            int frames = framesText != null && int.TryParse(framesText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedFrames)
                ? Math.Max(1, parsedFrames)
                : 90;
            return new CommandLine(
                smokeBoot, ValueAfter(args, "--smoke-report"), ValueAfter(args, "--load"), newGame, seed,
                ValueAfter(args, "--shot"), frames, ValueAfter(args, "--capture"), Array.IndexOf(args, "--druha") >= 0, Array.IndexOf(args, "--promo") >= 0, Array.IndexOf(args, "--look") >= 0, ValueAfter(args, "--capsules"),
                Array.IndexOf(args, "--smoke") >= 0, ValueAfter(args, "--smoke"),
                Array.IndexOf(args, "--perf") >= 0, ValueAfter(args, "--perf"),
                ValueAfter(args, "--trailer"), Array.IndexOf(args, "--nahled") >= 0,
                ValueAfter(args, "--cinematic"), ValueAfter(args, "--zabery"), ValueAfter(args, "--shorts"));
        }

        private static string? ValueAfter(string[] args, string flag)
        {
            int index = Array.IndexOf(args, flag);
            return index >= 0 && index + 1 < args.Length && !args[index + 1].StartsWith("-", StringComparison.Ordinal)
                ? args[index + 1]
                : null;
        }
    }
}
