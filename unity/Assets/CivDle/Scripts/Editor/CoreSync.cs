#nullable enable
using System.Diagnostics;
using System.IO;
using UnityEditor;

namespace CivDle.Editor
{
    /// <summary>
    /// Menu <c>CivDle ▸ Přeložit jádro</c> (docs/unity/05-build.md §6): přeloží
    /// jádro, logiku a kresbu pro Unity stejným skriptem jako build
    /// (<c>tools/build/sync-unity-plugins.ps1</c>) a nechá Unity DLL znovu
    /// načíst. Jedna cesta pro editor i příkazovou řádku — žádné dvě různé
    /// verze jádra.
    /// </summary>
    public static class CoreSync
    {
        [MenuItem("CivDle/Přeložit jádro")]
        public static void SyncFromMenu()
        {
            string script = Path.Combine(BuildScript.RepositoryRoot, "tools", "build", "sync-unity-plugins.ps1");
            var start = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            EditorUtility.DisplayProgressBar("CivDle", "Překládám jádro (dotnet publish)…", 0.5f);
            try
            {
                using var process = Process.Start(start)!;
                string output = process.StandardOutput.ReadToEnd();
                string errors = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    UnityEngine.Debug.LogError($"CivDle: jádro se nepřeložilo (kód {process.ExitCode}).\n{output}\n{errors}");
                    return;
                }

                UnityEngine.Debug.Log("CivDle: jádro přeloženo.\n" + output);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            AssetDatabase.Refresh();
        }
    }
}
