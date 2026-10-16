#nullable enable
using System;
using System.Collections;
using System.IO;
using System.Linq;
using CivDle.App;
using CivDle.Core.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Fotorežim (docs/unity/04-roadmapa.md, F4 bod 8): s tilt-shiftem jsou
    /// horní a dolní okraj snímku rozostřené, pruh uprostřed zůstane ostrý;
    /// mimo fotorežim se průchod vůbec nekreslí. Snímek jde do
    /// <c>dist/unity/logs/photo-mode.png</c>.
    /// </summary>
    public sealed class PhotoModeTests
    {
        private const int Width = 960;
        private const int Height = 540;

        [UnityTest]
        public IEnumerator TiltShiftBlursTheEdgesAndKeepsTheMiddleSharp()
        {
            var services = GameBootstrap.CreateServices(ContentPaths.Resolve(), CommandLine.Parse(Array.Empty<string>()));
            return TestRig.Run(Body(services), () => Cleanup(services));
        }

        private static IEnumerator Cleanup(GameServices services)
        {
            yield return TestRig.UnloadGameScenes();
            services.Dispose();
        }

        private static IEnumerator Body(GameServices services)
        {
            var launch = GameLaunch.NewGame(services.Content);
            var simulation = launch.Simulation;
            simulation.SkipTutorial();
            simulation.DebugFillStorages();
            int house = simulation.Content.Buildings.IndexOf("house");
            for (int i = 0; i < 60; i++)
            {
                simulation.DebugBuildNearCity(house);
            }

            simulation.DebugCompleteConstruction();
            simulation.DebugSetTimeOfDay(0.5);

            yield return SceneManager.LoadSceneAsync("Game");
            var scene = SceneManager.GetActiveScene().GetRootGameObjects()
                .Select(root => root.GetComponent<GameScene>())
                .First(found => found != null);
            scene.Enter(services, launch);
            while (!scene.Speed.IsPaused)
            {
                scene.Speed.Next();
            }

            var center = new System.Numerics.Vector2((simulation.CityCenterX + 0.5f) * 16f, (simulation.CityCenterY + 0.5f) * 16f);
            scene.ViewCamera.CenterOn(center, 2f);
            for (int i = 0; i < 30; i++)
            {
                yield return null;
            }

            var plain = Shoot(scene, photo: false, file: null);
            var photo = Shoot(scene, photo: true, file: "photo-mode.png");
            scene.SetPhotoMode(false);

            float plainEdge = Sharpness(plain, 0.02f, 0.14f);
            float photoEdge = Sharpness(photo, 0.02f, 0.14f);
            float plainMiddle = Sharpness(plain, 0.48f, 0.62f);
            float photoMiddle = Sharpness(photo, 0.48f, 0.62f);
            Debug.Log($"CivDle: ostrost okraje {plainEdge:0.0} → {photoEdge:0.0}, středu {plainMiddle:0.0} → {photoMiddle:0.0}");
            Assert.That(photoEdge, Is.LessThan(plainEdge * 0.8f), "okraj je ve fotorežimu rozostřený");
            Assert.That(photoMiddle, Is.GreaterThan(plainMiddle * 0.8f), "pruh uprostřed zůstal ostrý");
        }

        /// <summary>Snímek kamery; volitelně do PNG.</summary>
        private static Color32[] Shoot(GameScene scene, bool photo, string? file)
        {
            scene.SetPhotoMode(photo);
            var target = new RenderTexture(Width, Height, 24);
            try
            {
                scene.RenderTo(target);
                RenderTexture.active = target;
                var image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                if (file != null)
                {
                    string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "dist", "unity", "logs"));
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, file), image.EncodeToPNG());
                }

                UnityEngine.Object.Destroy(image);
                return pixels;
            }
            finally
            {
                RenderTexture.active = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
            }
        }

        /// <summary>
        /// Průměrný rozdíl jasu sousedních pixelů v pruhu výšky (0 = nahoře) —
        /// rozostření ho srazí. Řádky textury jdou zdola, proto převrácení.
        /// </summary>
        private static float Sharpness(Color32[] pixels, float from, float to)
        {
            int rowFrom = (int)((1f - to) * Height);
            int rowTo = (int)((1f - from) * Height);
            double sum = 0;
            int count = 0;
            for (int y = rowFrom; y < rowTo; y++)
            {
                for (int x = 0; x < Width - 1; x++)
                {
                    sum += Math.Abs(Luma(pixels[y * Width + x]) - Luma(pixels[y * Width + x + 1]));
                    count++;
                }
            }

            return count == 0 ? 0f : (float)(sum / count);
        }

        private static float Luma(Color32 c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;
    }
}
