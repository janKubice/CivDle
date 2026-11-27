#nullable enable
using CivDle.App;
using NUnit.Framework;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Přepínače příkazové řádky automatických nástrojů: filmové záběry
    /// traileru (<c>--cinematic</c>) a kontrolní sada vzhledu (<c>--look</c>).
    /// Nástroje běží bez okna — špatně přečtený přepínač by místo nich spustil
    /// hru, která se v dávkovém režimu nikdy neukončí.
    /// </summary>
    public sealed class CommandLineTests
    {
        [Test]
        public void CinematicTakesAFolderAPreviewAndAShotList()
        {
            var line = CommandLine.Parse(new[] { "-batchmode", "--cinematic", "promo/raw/trailer", "--nahled", "--zabery", "04-svetla,06-duna" });

            Assert.AreEqual("promo/raw/trailer", line.CinematicPath);
            Assert.IsTrue(line.TrailerPreview);
            Assert.AreEqual("04-svetla,06-duna", line.CinematicShots);
            Assert.IsTrue(line.IsAutomated, "natáčení nesmí otevřít okno ani menu");
        }

        [Test]
        public void WithoutCinematicNothingIsFilmed()
        {
            var line = CommandLine.Parse(new[] { "--capture", "shots", "--look" });

            Assert.IsNull(line.CinematicPath);
            Assert.IsNull(line.CinematicShots);
            Assert.IsTrue(line.CaptureLook);
            Assert.AreEqual("shots", line.CapturePath);
        }
    }
}
