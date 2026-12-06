#nullable enable
using System.Collections;
using System.Linq;
using CivDle.App;
using CivDle.Core.Content;
using CivDle.World.Audio;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Hudba ve skutečném Unity: skladba z data/music.json se načte ze souboru
    /// OGG, hraje v menu, a když hráč přejde jinam, prolne se jiná. Hráč dřív
    /// slyšel jen šum kulis a táhlý akord - hudbu jako takovou hra neměla.
    /// </summary>
    public sealed class MusicPlayerTests
    {
        [UnityTest]
        public IEnumerator TheMenuPlaysItsTrackAndAWorldSwitchesToItsOwn()
        {
            var paths = ContentPaths.Resolve();
            string[] worlds = { "home", "dune", "frost", "archipelago", "forge", "gas_giant", "xeno" };
            var catalog = MusicCatalog.Load(paths.DataDirectory, worlds);
            Assert.That(catalog.Tracks.Select(t => t.Plays), Is.SupersetOf(worlds.Append(MusicCatalog.MenuContext).Append(MusicCatalog.GalaxyContext)),
                "každé místo hry má vlastní skladbu");

            var music = new MusicPlayer(catalog, paths.DataDirectory) { Volume = 0.6f };
            try
            {
                music.SetContext(MusicCatalog.MenuContext);
                yield return WaitUntil(music, () => music.IsPlaying, "menu hraje");
                Assert.AreEqual("menu", music.TrackId);

                music.SetContext("dune");
                Assert.AreEqual("dune", music.TrackId);
                yield return WaitUntil(music, () => music.IsPlaying && Playing("dune"), "Duna hraje svou skladbu");
            }
            finally
            {
                music.Dispose();
            }
        }

        private static bool Playing(string clipName) =>
            Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None)
                .Any(source => source.isPlaying && source.clip != null && source.clip.name == clipName);

        private static IEnumerator WaitUntil(MusicPlayer music, System.Func<bool> condition, string what)
        {
            float waited = 0f;
            while (!condition())
            {
                Assert.Less(waited, 10f, $"čekání na: {what}");
                music.Update(0.05f);
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
        }
    }
}
