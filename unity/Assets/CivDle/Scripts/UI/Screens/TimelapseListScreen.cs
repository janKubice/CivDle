#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CivDle.Core;
using CivDle.Core.Save;
using CivDle.Core.World;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Sbírka uložených časosběrů (převod MonoGame <c>TimelapseListScreen</c>):
    /// datum, kam město došlo, přehrát a smazat. Soubory se načtou jednou při
    /// otevření; poškozené se tiše vynechají, ať jeden vadný nezboří seznam.
    /// </summary>
    public sealed class TimelapseListScreen : DialogScreen
    {
        /// <summary>Načtené časosběry (cesta + obsah), nejnovější první.</summary>
        private readonly List<(string Path, SavedTimelapse Timelapse)> _items = new List<(string, SavedTimelapse)>();

        public TimelapseListScreen(UiContext ui)
            : base(ui, 560f)
        {
            foreach (string path in ui.Saves.Timelapses.ListFiles())
            {
                if (ui.Saves.Timelapses.TryLoad(path) is { } timelapse)
                {
                    _items.Add((path, timelapse));
                }
            }

            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            SetTitle(loc["timelapse.collection"]);
            if (_items.Count == 0)
            {
                Line(Body, loc["timelapse.collectionEmpty"], UiPalette.TextDim, center: true);
            }

            var list = RememberScroll(380f);
            foreach (var (path, timelapse) in _items)
            {
                var last = timelapse.History.FrameAt(timelapse.History.Count - 1);
                var card = Card(list);
                Line(card, timelapse.SavedAtUtc.ToLocalTime().ToString("d. M. yyyy H:mm"), UiPalette.TextBright);
                Line(card, loc.Format("timelapse.caption", DurationFormat.Human(last.Seconds), Numbers.Format(last.Population), last.Buildings), LightGray);
                var row = Row(card);
                SmallButton(row, loc["timelapse.play"], () => Play(timelapse)).style.marginRight = 8f;
                string captured = path;
                SmallButton(row, loc["timelapse.delete"], () => Delete(captured));
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>
        /// Terén ze seedu a předvolby, jako při načtení savu. Zaniklou předvolbu
        /// nahradí první z dat — přehrávka nad trochu jiným pozadím je lepší
        /// než žádná.
        /// </summary>
        private void Play(SavedTimelapse timelapse)
        {
            var content = Ui.HomeContent;
            var worldGen = content.WorldGen;
            var preset = worldGen.Presets.FirstOrDefault(p => p.Id == timelapse.PresetId) ?? worldGen.Presets[0];
            var terrain = new ProceduralTerrain(content.Biomes, preset, timelapse.Seed);
            Ui.Screens.Push(new TimelapseScreen(Ui, content, timelapse.History, terrain, timelapse.Seed));
        }

        private void Delete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning($"CivDle: časosběr se nepovedlo smazat ({ex.Message}).");
            }

            _items.RemoveAll(item => item.Path == path);
            Rebuild();
        }
    }
}
