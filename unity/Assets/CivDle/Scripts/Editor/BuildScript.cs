#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CivDle.Editor
{
    /// <summary>
    /// Build hry pro Windows x64 — jediná cesta k buildu pro příkazovou řádku
    /// (<c>tools/build/build.ps1</c>) i pro menu editoru (docs/unity/05-build.md).
    /// </summary>
    public static class BuildScript
    {
        /// <summary>
        /// Build, který právě běží. Čte ho <see cref="CopyGameData"/>, aby věděl
        /// edici a verzi; build spuštěný jinudy (File ▸ Build) se bere jako plná hra.
        /// </summary>
        internal static BuildRequest? Current { get; private set; }

        [MenuItem("CivDle/Build/Plná hra")]
        public static void BuildFullFromMenu() => BuildFromMenu(BuildEdition.Full);

        [MenuItem("CivDle/Build/Demo")]
        public static void BuildDemoFromMenu() => BuildFromMenu(BuildEdition.Demo);

        [MenuItem("CivDle/Build/Otevřít složku buildu")]
        public static void OpenOutputFolder()
        {
            string folder = Path.Combine(RepositoryRoot, "dist", "unity");
            Directory.CreateDirectory(folder);
            EditorUtility.RevealInFinder(folder);
        }

        /// <summary>
        /// Vstup pro <c>-executeMethod</c>. Parametry: <c>-civdleEdition full|demo</c>,
        /// <c>-civdleConfiguration Release|Development</c>, <c>-civdleVersion</c>,
        /// <c>-civdleCommit</c>, <c>-civdleOut &lt;složka&gt;</c>. Ukončí editor
        /// kódem 0 (hotovo) nebo 1 (chyba — detail v logu).
        /// </summary>
        public static void BuildFromCommandLine()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                var edition = ParseEdition(Arg(args, "-civdleEdition") ?? "full");
                bool development = string.Equals(Arg(args, "-civdleConfiguration"), "Development", StringComparison.OrdinalIgnoreCase);
                string version = Arg(args, "-civdleVersion") ?? "0.0.0-dev";
                string commit = Arg(args, "-civdleCommit") ?? string.Empty;
                string output = Arg(args, "-civdleOut") ?? DefaultOutput(edition);

                bool ok = Build(new BuildRequest(edition, development, version, commit, output));
                EditorApplication.Exit(ok ? 0 : 1);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Postaví hru; vrací true, když build prošel.</summary>
        public static bool Build(BuildRequest request)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("CivDle build: v Build Settings nejsou scény — spusť CivDle ▸ Nastavit projekt.");
                return false;
            }

            Directory.CreateDirectory(request.OutputDirectory);
            PlayerSettings.bundleVersion = request.Version;

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(request.OutputDirectory, "CivDle.exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = request.Development ? BuildOptions.Development : BuildOptions.None,
                extraScriptingDefines = request.Edition == BuildEdition.Demo ? new[] { "DEMO" } : Array.Empty<string>(),
            };

            Current = request;
            try
            {
                Debug.Log($"CivDle build: {request.Edition}, {(request.Development ? "Development" : "Release")}, verze {request.Version} → {request.OutputDirectory}");
                BuildReport report = BuildPipeline.BuildPlayer(options);
                LogSummary(report);
                return report.summary.result == BuildResult.Succeeded;
            }
            finally
            {
                Current = null;
            }
        }

        internal static string RepositoryRoot =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        private static void BuildFromMenu(BuildEdition edition)
        {
            var request = new BuildRequest(edition, development: false, "0.0.0-editor", string.Empty, DefaultOutput(edition));
            if (Build(request))
            {
                EditorUtility.RevealInFinder(Path.Combine(request.OutputDirectory, "CivDle.exe"));
            }
        }

        private static string DefaultOutput(BuildEdition edition) =>
            Path.Combine(RepositoryRoot, "dist", "unity", edition == BuildEdition.Demo ? "win64-demo" : "win64");

        private static BuildEdition ParseEdition(string text) => text.ToLowerInvariant() switch
        {
            "full" => BuildEdition.Full,
            "demo" => BuildEdition.Demo,
            _ => throw new ArgumentException($"Neznámá edice '{text}'. Povolené: full, demo."),
        };

        private static string? Arg(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }

        private static void LogSummary(BuildReport report)
        {
            var summary = report.summary;
            var text = new StringBuilder();
            text.AppendLine($"CivDle build: {summary.result}, {summary.totalErrors} chyb, {summary.totalWarnings} varování, "
                + $"{summary.totalSize / (1024 * 1024)} MB, {summary.totalTime.TotalSeconds:0} s");

            foreach (var step in report.steps)
            {
                foreach (var message in step.messages)
                {
                    if (message.type == LogType.Error || message.type == LogType.Exception)
                    {
                        text.AppendLine($"  [{step.name}] {message.content}");
                    }
                }
            }

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log(text.ToString());
            }
            else
            {
                Debug.LogError(text.ToString());
            }
        }
    }

    /// <summary>Edice hry (docs/unity/02-architektura.md §11).</summary>
    public enum BuildEdition
    {
        Full,
        Demo,
    }

    /// <summary>Co se má postavit.</summary>
    public sealed class BuildRequest
    {
        public BuildRequest(BuildEdition edition, bool development, string version, string commit, string outputDirectory)
        {
            Edition = edition;
            Development = development;
            Version = version;
            Commit = commit;
            OutputDirectory = Path.GetFullPath(outputDirectory);
        }

        public BuildEdition Edition { get; }

        public bool Development { get; }

        public string Version { get; }

        public string Commit { get; }

        public string OutputDirectory { get; }
    }
}
