#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using CivDle.UI;
using CivDle.UI.Screens;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Režim „nafoť obchod" (<c>--capture složka [--druha]</c>, převod MonoGame
    /// <c>CaptureDirector</c>): hra si pro každý záběr vypěstuje město
    /// (<see cref="StoreShots"/>), vejde do něj stejnou cestou jako hráč, položí
    /// kameru, otevře panel záběru a uloží snímek s HUD. Pak skončí.
    ///
    /// <para>Snímky musí projít <b>skutečným</b> renderem — stejnými sprity,
    /// stejným HUD a efekty, jaké uvidí hráč. Svět se kreslí do textury
    /// v rozlišení obchodu, UI hry do druhé a složí se přes sebe.</para>
    ///
    /// <para>Běží v dočasném profilu (<see cref="ContentPaths.ForTool"/>) —
    /// vypěstovaná města odemykají achievementy a ukládají se, hráčův profil
    /// to nesmí poznat. Bez LOD: v obchodě nikdo nikam nespěchá a chybějící
    /// detail je jediná věc, které si zákazník všimne.</para>
    /// </summary>
    public static class StoreCapture
    {
        /// <summary>Kolik snímků se nechá proběhnout, než se ten ostrý uloží (rozvržení UI, efekty).</summary>
        public const int WarmupFrames = 12;


        /// <summary>Sada podle přepínačů: <c>--promo</c>, <c>--druha</c>, jinak základní.</summary>
        public static IReadOnlyList<StoreShot> SetFor(CommandLine commandLine) =>
            commandLine.CaptureLook ? StoreShots.Look
            : commandLine.CapturePromo ? StoreShots.Promo
            : commandLine.CaptureSecond ? StoreShots.Second
            : StoreShots.Default;

        /// <summary>
        /// Nafotí dané záběry do složky. <paramref name="finished"/> dostane
        /// návratový kód: 0 = všechny snímky, 1 = něco chybí (log řekne co).
        /// </summary>
        public static IEnumerator Run(GameServices services, string directory, IReadOnlyList<StoreShot> shots, Action<int> finished)
        {
            services.CaptureMode = true;
            var worldTarget = FrameImage.NewTarget(StoreShots.Width, StoreShots.Height);
            var uiTarget = FrameImage.NewTarget(StoreShots.Width, StoreShots.Height, depth: false);
            services.Ui?.RenderInto(uiTarget);
            int saved = 0;
            var detail = DetailLevel.FullDetail();
            try
            {
                foreach (var shot in shots)
                {
                    // Kolonie (záběr se světem) přistane a vystaví ji guvernér —
                    // simulace nese obsah svého světa, scéna podle něj vybere
                    // atmosféru, oblaka, lávu i flóru sama.
                    var (simulation, focusX, focusY) = StoreShots.Prepare(services.Galaxy, shot);
                    var content = simulation.Content;
                    int preset = shot.World == null ? content.WorldGen.DefaultPresetIndex : content.World.PresetIndex;
                    var metadata = new SaveMetadata(shot.Seed, content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id,
                        content.WorldGen.Presets[preset].Id, DateTime.UtcNow);
                    GameScene? scene = null;
                    yield return CaptureScenes.Enter(services, new GameLaunch(simulation, metadata, $"focení {shot.FileName}"), found => scene = found);
                    if (scene == null)
                    {
                        Debug.LogError($"CivDle: záběr {shot.FileName} — scéna se nenačetla.");
                        continue;
                    }

                    float tile = BuildingGeometry.TileSize;
                    scene.FocusForCapture(new System.Numerics.Vector2((focusX + 0.5f) * tile, (focusY + 0.5f) * tile), shot.Zoom);

                    // Bez HUD = fotorežim jako F11: jemný tilt-shift a jen svět.
                    scene.SetPhotoMode(!shot.Hud);

                    // Překryv má pod sebou město: panel se položí na rozehranou hru.
                    if (shot.Hud && services.UiContext is { } ui && PanelFor(shot.Subject, ui, simulation) is { } panel)
                    {
                        ui.Screens.Push(panel);
                    }

                    for (int frame = 0; frame < WarmupFrames; frame++)
                    {
                        yield return null;
                    }

                    scene.RenderTo(worldTarget);
                    var world = FrameImage.Read(worldTarget);
                    var overlay = shot.Hud && services.Ui != null ? FrameImage.Read(uiTarget) : null;
                    var image = FrameImage.Compose(world, StoreShots.Width, StoreShots.Height, overlay, StoreShots.Height);
                    string path = Path.Combine(directory, shot.FileName + ".png");
                    try
                    {
                        FrameImage.SavePng(image, StoreShots.Width, StoreShots.Height, path);
                        saved++;
                        Debug.Log($"CivDle: snímek {path} ({StoreShots.Width}×{StoreShots.Height})");
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                    {
                        Debug.LogError($"CivDle: snímek {path} se neuložil: {error.Message}");
                    }
                }
            }
            finally
            {
                detail.Dispose();
                services.Ui?.RenderInto(null);
                FrameImage.Release(uiTarget);
                FrameImage.Release(worldTarget);
            }

            finished(saved == shots.Count ? 0 : 1);
        }


        /// <summary>Obrazovka, kterou záběr ukazuje nad městem; <c>null</c> = jen město.</summary>
        private static IUiScreen? PanelFor(ShotSubject subject, UiContext ui, Simulation simulation) => subject switch
        {
            ShotSubject.Tech => new TechScreen(ui, simulation),
            ShotSubject.Achievements => new AchievementsScreen(ui, simulation),
            ShotSubject.Orbit => new OrbitScreen(ui, simulation),
            ShotSubject.Chains => new ChainsScreen(ui, simulation),
            ShotSubject.Ascension => new AscensionScreen(ui, simulation),
            ShotSubject.Frontier => new FrontierScreen(ui, simulation),
            ShotSubject.Chronicle => new ChronicleScreen(ui),
            ShotSubject.Stats => new StatsScreen(ui, simulation.History),
            _ => null,
        };
    }
}
