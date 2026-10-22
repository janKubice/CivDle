#nullable enable
using System;
using System.IO;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Audio;
using CivDle.Logic.Scene;
using CivDle.World.Audio;
using NUnit.Framework;
using UnityEngine;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Zvuk v Unity (docs/unity/04-roadmapa.md F6): klipy ze syntézy, bazén
    /// hlasů, smyčky kulisy a města, zvonohra a notový editor. Poslouchat se
    /// v testu nedá — ověřuje se, že zvuk se spustí, kdy má, a že hlasitosti
    /// z mixů dojdou na zdroje.
    /// </summary>
    public sealed class AudioTests
    {
        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));

        [Test]
        public void ActionSoundsTakeVoicesFromAFixedPool()
        {
            var audio = new GameAudio();
            try
            {
                Assert.IsNotNull(UnityEngine.Object.FindAnyObjectByType<AudioListener>(), "hra má posluchače");

                // Víc zvuků, než je hlasů: nic se nealokuje, nejstarší se přeruší.
                for (int i = 0; i < GameAudio.VoiceCount + 5; i++)
                {
                    audio.PlayChop();
                }

                audio.PlayPlace();
                audio.PlayChime();
                Assert.AreEqual(GameAudio.VoiceCount + 7, audio.PlayedCount);

                // Zvony až po naladění; pauza (−1) mlčí.
                audio.PlayBell(0);
                Assert.AreEqual(GameAudio.VoiceCount + 7, audio.PlayedCount, "nenaladěná zvonohra mlčí");
                audio.TuneCarillon(new CarillonConfig(0, Array.Empty<int>(), 523.25, 0.45));
                audio.PlayBell(0);
                audio.PlayBell(Carillon.Rest);
                Assert.AreEqual(GameAudio.VoiceCount + 8, audio.PlayedCount);
            }
            finally
            {
                audio.Dispose();
            }

            Assert.IsNull(GameObject.Find("CivDle Audio"), "po hře nezůstane objekt zvuku");
        }

        [Test]
        public void LoopsGoQuietAndComeBack()
        {
            var audio = new GameAudio();
            try
            {
                var loop = audio.CreateLoop("test", SoundSynth.CityLoop(SoundLoop.Mill), SoundSynth.CityGain);
                loop.Set(0.4f, 0.5f);
                Assert.AreEqual(0.4f, loop.Volume, 1e-4f);

                loop.Set(0f, 0f);
                Assert.AreEqual(0f, loop.Volume);
                Assert.IsFalse(loop.IsPlaying);

                audio.SetMusic(true);
                audio.SetMusic(false);
                Assert.IsFalse(audio.IsMusicPlaying);
                loop.Dispose();
            }
            finally
            {
                audio.Dispose();
            }
        }

        [Test]
        public void TheGameIsHeardAroundTheCamera()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            int mill = -1;
            for (int i = 0; i < content.Buildings.Count && mill < 0; i++)
            {
                if (content.Buildings[i].Sound?.Loop == SoundLoop.Mill && content.Buildings[i].Buildable)
                {
                    mill = i;
                }
            }

            Assert.AreEqual(PlacementResult.Ok, sim.TryPlaceBuildingFree(mill, 0, 0));
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(BuildingGeometry.TileSize, BuildingGeometry.TileSize), 2f);

            var audio = new GameAudio();
            var soundscape = new GameSoundscape(audio, sim);
            try
            {
                for (int i = 0; i < 30; i++)
                {
                    soundscape.Update(0.1f, sim, camera);
                }

                // Kulisa podle biomu pod městem naběhla a pila u kamery je slyšet.
                int active = soundscape.Ambience.Active;
                Assert.GreaterOrEqual(active, 0, "louka má kulisu");
                Assert.IsNotNull(soundscape.AmbienceVoice(active));
                Assert.AreEqual(soundscape.Ambience.VolumeOf(active), soundscape.AmbienceVoice(active)!.Volume, 1e-4f);
                Assert.IsNotNull(soundscape.CityVoice(SoundLoop.Mill), "pila zní");
                Assert.Greater(soundscape.CityVoice(SoundLoop.Mill)!.Volume, 0f);
                Assert.IsNull(soundscape.CityVoice(SoundLoop.Forge), "huť, která nestojí, se ani nespočítá");
            }
            finally
            {
                soundscape.Dispose();
                audio.Dispose();
            }
        }
    }
}
