#nullable enable
using System;
using System.Collections;
using System.IO;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using CivDle.Logic.Scene;
using CivDle.UI.Capture;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Sdílecí karta (F12, převod MonoGame <c>ShareCard</c>): obrázek města
    /// s proužkem čísel dole — přesně to, co jde hodit kamarádovi nebo na
    /// fórum. Hráčův systémový screenshot má i HUD a rozdělané menu; karta
    /// dává smysl i tomu, kdo hru nezná.
    ///
    /// <para>Svět se kreslí vlastní kamerou do textury v rozlišení karty
    /// (<see cref="GameScene.RenderTo(RenderTexture, Camera2D?, bool, TiltShiftOptions?)"/>):
    /// stejný záběr jako na obrazovce, jen víc pixelů. Proužek nakreslí panel
    /// UI do textury (snímek se počká) a složí se přes scénu.</para>
    /// </summary>
    public static class ShareCardWriter
    {
        /// <summary>
        /// Vyrobí kartu a uloží ji do složky. Výsledek předá <paramref name="done"/>:
        /// cesta k souboru, nebo chyba (plný disk ani zamčená složka nemají
        /// shodit rozehranou hru).
        /// </summary>
        public static IEnumerator Save(
            GameScene scene, UiHost? ui, Simulation simulation, Localization loc,
            ShareCardOptions options, string directory, Action<string?, Exception?> done)
        {
            var sceneTarget = FrameImage.NewTarget(options.Width, options.SceneHeight);
            RenderTexture? cardTarget = null;
            OffscreenPanel? panel = null;
            try
            {
                scene.RenderTo(sceneTarget, scene.CaptureCamera(options), options.FullDetail,
                    options.TiltShift ? TiltShiftOptions.Default : null);
                var pixels = FrameImage.Read(sceneTarget);

                Color32[]? overlay = null;
                if (options.WithStrip && ui != null)
                {
                    cardTarget = FrameImage.NewTarget(options.Width, options.Height, depth: false);
                    panel = ui.CreateOffscreen(cardTarget, options.Scale);
                    panel.Root.Add(ShareCardStrip.Build(ShareCardText.Headline(simulation, loc), ShareCardText.Numbers(simulation, loc)));

                    // Panel se do textury kreslí v herní smyčce (na konci snímku) —
                    // po dvou snímcích je hotový. WaitForEndOfFrame by v dávkovém
                    // režimu (nástroje, testy) nepřišel nikdy.
                    yield return null;
                    yield return null;
                    overlay = FrameImage.Read(cardTarget);
                }

                var card = FrameImage.Compose(pixels, options.Width, options.SceneHeight, overlay, options.Height);
                string? path = null;
                Exception? failure = null;
                try
                {
                    path = FrameImage.SavePng(card, options.Width, options.Height, Path.Combine(directory, ShareCardText.FileName(DateTime.Now)));
                }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    failure = error;
                }

                done(path, failure);
            }
            finally
            {
                panel?.Dispose();
                FrameImage.Release(cardTarget);
                FrameImage.Release(sceneTarget);
            }
        }
    }
}
