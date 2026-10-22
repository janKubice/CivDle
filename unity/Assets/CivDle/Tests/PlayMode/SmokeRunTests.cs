#nullable enable
using System.Collections;
using System.IO;
using CivDle.App;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Průjezd hrou (F7, <c>--smoke</c>) a měření výkonu (<c>--perf</c>) jako
    /// PlayMode testy: totéž, co v hotovém playeru, na menším městě a v profilu
    /// testu. Smoke selže na první výjimce nebo chybě v logu.
    /// </summary>
    public sealed class SmokeRunTests
    {
        [UnityTest]
        public IEnumerator TheSmokeTourPasses()
        {
            var rig = UiRig.Create("civdle-smoke");
            return TestRig.Run(SmokeBody(rig), rig.Cleanup);
        }

        [UnityTest]
        public IEnumerator ThePerfRunWritesAReport()
        {
            var rig = UiRig.Create("civdle-perf");
            return TestRig.Run(PerfBody(rig), rig.Cleanup);
        }

        private static IEnumerator SmokeBody(UiRig rig)
        {
            string report = Path.Combine(rig.Paths.ProfileDirectory, "smoke.txt");
            int code = -1;
            yield return SmokeRun.Run(rig.Services, report, result => code = result, minutes: 2);

            string text = File.Exists(report) ? File.ReadAllText(report) : "(bez zprávy)";
            Assert.AreEqual(0, code, text);
            StringAssert.StartsWith("smoke OK", text);
        }

        private static IEnumerator PerfBody(UiRig rig)
        {
            string report = Path.Combine(rig.Paths.ProfileDirectory, "perf.txt");
            int code = -1;
            yield return PerfRun.Run(rig.Services, report, result => code = result, minutes: 1);

            Assert.AreEqual(0, code);
            string text = File.ReadAllText(report);
            StringAssert.Contains("výkon vykreslování", text);
            StringAssert.Contains("tik simulace", text);
            UnityEngine.Debug.Log("CivDle: perf v testu\n" + text);
        }
    }
}
