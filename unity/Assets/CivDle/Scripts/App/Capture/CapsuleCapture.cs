#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Podklady pro kapsle do obchodu (<c>--capsules složka [--druha]</c>,
    /// převod MonoGame <c>CapsuleDirector</c>): skutečná herní scéna — stejný
    /// terén, sprity, silnice — bez HUD, v přesném rozměru každé kapsle
    /// (<see cref="CapsuleSpec.All"/>), s jemně ztmaveným okrajem nahoře a dole.
    ///
    /// <para><b>Hra kreslí jen scénu, ne logo.</b> Nápis přidává
    /// <c>tools/make_store_assets.py</c> — písmo hry je stavěné na HUD, ne na obal.</para>
    /// </summary>
    public static class CapsuleCapture
    {
        /// <summary>Barva ztmavení okrajů (MonoGame <c>DrawEdgeShade</c>).</summary>
        private static readonly Color32 Shade = new Color32(8, 12, 18, 255);

        /// <summary>Vyfotí všechny kapsle; <paramref name="finished"/> dostane návratový kód.</summary>
        public static IEnumerator Run(GameServices services, string directory, bool second, Action<int> finished) =>
            Run(services, directory, StoreShots.PrepareCapsuleCity(services.Content, second), CapsuleSpec.All, finished);

        /// <summary>Vyfotí dané kapsle nad daným městem (testy si berou malé město).</summary>
        public static IEnumerator Run(
            GameServices services, string directory, Simulation city, IReadOnlyList<CapsuleSpec> specs, Action<int> finished)
        {
            services.CaptureMode = true;
            var content = services.Content;
            var metadata = new SaveMetadata(city.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex].Id, DateTime.UtcNow);
            GameScene? scene = null;
            yield return CaptureScenes.Enter(services, new GameLaunch(city, metadata, "kapsle"), found => scene = found);
            if (scene == null)
            {
                Debug.LogError("CivDle: kapsle — scéna se nenačetla.");
                finished(1);
                yield break;
            }

            for (int frame = 0; frame < StoreCapture.WarmupFrames; frame++)
            {
                yield return null;
            }

            int saved = 0;
            float tile = BuildingGeometry.TileSize;
            var center = new System.Numerics.Vector2((city.CityCenterX + 0.5f) * tile, (city.CityCenterY + 0.5f) * tile);
            foreach (var spec in specs)
            {
                var target = FrameImage.NewTarget(spec.Width, spec.Height);
                try
                {
                    var camera = new Camera2D();
                    camera.SetViewport(spec.Width, spec.Height);
                    camera.CenterOn(center, spec.Zoom);
                    scene.RenderTo(target, camera, fullDetail: true, tiltShift: null);
                    var pixels = FrameImage.Read(target);
                    ShadeEdges(pixels, spec);
                    string path = Path.Combine(directory, spec.FileName + ".png");
                    FrameImage.SavePng(pixels, spec.Width, spec.Height, path);
                    saved++;
                    Debug.Log($"CivDle: podklad {path} ({spec.Width}×{spec.Height})");
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    Debug.LogError($"CivDle: podklad {spec.FileName} se neuložil: {error.Message}");
                }
                finally
                {
                    FrameImage.Release(target);
                }
            }

            finished(saved == specs.Count ? 0 : 1);
        }

        /// <summary>Ztmaví řádky u horního a dolního okraje (řádek 0 pixelů je spodní).</summary>
        public static void ShadeEdges(Color32[] pixels, CapsuleSpec spec)
        {
            for (int y = 0; y < spec.Height; y++)
            {
                float shade = spec.EdgeShade(spec.Height - 1 - y);
                if (shade <= 0f)
                {
                    continue;
                }

                float keep = 1f - shade;
                int row = y * spec.Width;
                for (int x = 0; x < spec.Width; x++)
                {
                    var pixel = pixels[row + x];
                    pixels[row + x] = new Color32(
                        (byte)(pixel.r * keep + Shade.r * shade),
                        (byte)(pixel.g * keep + Shade.g * shade),
                        (byte)(pixel.b * keep + Shade.b * shade),
                        255);
                }
            }
        }
    }

    /// <summary>Vstup nástrojů do herní scény: tok hry ji načte, nástroj počká, až hraje jeho svět.</summary>
    public static class CaptureScenes
    {
        /// <summary>Jak dlouho se čeká na scénu (snímky), než se to vzdá.</summary>
        public const int TimeoutFrames = 1200;

        /// <summary>Vejde do hry a předá scénu, která hraje svět spuštění (<c>null</c> po vypršení).</summary>
        public static IEnumerator Enter(GameServices services, GameLaunch launch, Action<GameScene?> found)
        {
            services.Flow.EnterGame(launch);
            for (int frame = 0; frame < TimeoutFrames; frame++)
            {
                yield return null;
                if (SceneOf(launch.Simulation) is { } scene)
                {
                    found(scene);
                    yield break;
                }
            }

            found(null);
        }

        /// <summary>Scéna, která už hraje daný svět.</summary>
        public static GameScene? SceneOf(Simulation simulation)
        {
            foreach (var scene in UnityEngine.Object.FindObjectsByType<GameScene>(FindObjectsSortMode.None))
            {
                if (ReferenceEquals(scene.Simulation, simulation))
                {
                    return scene;
                }
            }

            return null;
        }
    }
}
