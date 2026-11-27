#nullable enable
using System.Collections;
using System.IO;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.World.Lighting;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Denní světlo opravdu tónuje scénu jako MonoGame: globální světlo 2D
    /// obarví sprite s výchozím materiálem a noc ztmaví bílou na barvu světla
    /// z <c>DayNightCycle</c> (gama násobení, ne slabší lineární).
    /// </summary>
    public sealed class LightingProbeTests
    {
        [UnityTest]
        public IEnumerator AGlobalLightTintsADefaultSprite()
        {
            var probe = Probe.Create();
            var light = new GameObject("Probe light").AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.color = Color.red;
            yield return null;

            var center = probe.Render();
            yield return probe.Dispose();

            Assert.Greater(center.r, 200, "červená složka zůstane");
            Assert.Less(center.g, 60, "zelenou červené světlo pohltí");
        }

        [UnityTest]
        public IEnumerator NightDarkensWhiteToTheLightColourLikeMonoGame()
        {
            var probe = Probe.Create();
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var simulation = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
            simulation.DebugSetTimeOfDay(0.95);
            var lighting = new LightingController(probe.Root.transform, probe.Camera);
            Assert.IsTrue(lighting.Grading, "barevné ladění je ve hře zapnuté");
            lighting.Grading = false; // měří se jen světlo dne, ne „film" přes něj
            lighting.Present(simulation, content, simulation.TimeOfDay01);
            yield return null;

            var center = probe.Render();
            var expected = lighting.LightColor;
            lighting.Dispose();
            yield return probe.Dispose();

            // Bílá krát barva světla v gama prostoru (jako MonoGame), s tolerancí na zaokrouhlení.
            Assert.That(center.r, Is.InRange(expected.r - 10, expected.r + 10), $"noc: {center} proti světlu {expected}");
            Assert.That(center.b, Is.InRange(expected.b - 10, expected.b + 10), $"noc: {center} proti světlu {expected}");
            Assert.Less(center.g, 200, "noc musí být znát");
        }

        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));

        /// <summary>Scéna s kamerou a bílým spritem přes celý záběr.</summary>
        private sealed class Probe
        {
            private Scene _scene;
            private Texture2D? _texture;

            public GameObject Root { get; private set; } = null!;

            public Camera Camera { get; private set; } = null!;

            public static Probe Create()
            {
                var probe = new Probe { _scene = SceneManager.CreateScene("Lighting probe") };
                SceneManager.SetActiveScene(probe._scene);
                probe.Root = new GameObject("Probe");
                probe.Camera = new GameObject("Probe camera").AddComponent<Camera>();
                probe.Camera.orthographic = true;
                probe.Camera.orthographicSize = 2f;
                probe.Camera.transform.position = new Vector3(0f, 0f, -10f);
                probe.Camera.clearFlags = CameraClearFlags.SolidColor;
                probe.Camera.backgroundColor = Color.black;

                probe._texture = new Texture2D(4, 4);
                var pixels = new Color32[16];
                for (int i = 0; i < pixels.Length; i++)
                {
                    pixels[i] = new Color32(255, 255, 255, 255);
                }

                probe._texture.SetPixels32(pixels);
                probe._texture.Apply();
                var sprite = new GameObject("Probe sprite").AddComponent<SpriteRenderer>();
                sprite.sprite = Sprite.Create(probe._texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 1f);
                sprite.transform.localScale = new Vector3(4f, 4f, 1f);
                return probe;
            }

            /// <summary>Vyrenderuje záběr a vrátí barvu středu.</summary>
            public Color32 Render()
            {
                var target = new RenderTexture(64, 64, 24);
                Camera.targetTexture = target;
                Camera.Render();
                RenderTexture.active = target;
                var read = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0, 0, 64, 64), 0, 0);
                read.Apply();
                RenderTexture.active = null;
                var center = (Color32)read.GetPixel(32, 32);
                Camera.targetTexture = null;
                target.Release();
                Object.Destroy(read);
                Object.Destroy(target);
                return center;
            }

            public IEnumerator Dispose()
            {
                Object.Destroy(_texture);
                yield return SceneManager.UnloadSceneAsync(_scene);
            }
        }
    }
}
