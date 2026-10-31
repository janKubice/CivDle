#nullable enable
using System.Collections.Generic;
using CivDle.Art.Steam;
using CivDle.Core.Sim;
using CivDle.Logic.Ui;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Achievementy (převod MonoGame <c>AchievementsScreen</c>): odemčené
    /// zeleně s popisem, zamčené šedě, skryté a dosud zamčené jen „???".
    /// Účet-wide — přetrvávají napříč hrami. Simulace mezitím stojí.
    ///
    /// <para>U každého je týž odznak jako na Steamu (<see cref="AchievementBadge"/>),
    /// jen kreslený rovnou v 64 px; zamčený odbarvený. Spoiler bez odemčení
    /// odznak nemá — prozradil by, o co jde.</para>
    /// </summary>
    public sealed class AchievementsScreen : DialogScreen
    {
        private const int IconSize = 64;

        private readonly Simulation _simulation;
        private readonly AchievementBadge _badge;
        private readonly Dictionary<(int Index, bool Locked), Texture2D> _icons = new Dictionary<(int, bool), Texture2D>();

        public AchievementsScreen(UiContext ui, Simulation simulation)
            : base(ui, 560f)
        {
            _simulation = simulation;
            _badge = new AchievementBadge(simulation.Content, ui.Sprites, IconSize);
            Rebuild();
        }

        public override void Dispose()
        {
            foreach (var texture in _icons.Values)
            {
                World.UnityObjects.Release(texture);
            }

            _icons.Clear();
            base.Dispose();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var achievements = _simulation.Content.Achievements;
            int unlocked = 0;
            for (int i = 0; i < achievements.Count; i++)
            {
                unlocked += _simulation.IsAchievementUnlocked(i) ? 1 : 0;
            }

            SetTitle(loc["hud.achievements"], loc.Format("achievement.unlockedCount", unlocked, achievements.Count));
            var list = RememberScroll(420f);
            for (int i = 0; i < achievements.Count; i++)
            {
                AddRow(list, i);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        private void AddRow(VisualElement list, int index)
        {
            var loc = Ui.Loc;
            var achievement = _simulation.Content.Achievements[index];
            bool unlocked = _simulation.IsAchievementUnlocked(index);

            // Splněný a nesplněný úspěch se musí lišit na první pohled —
            // vitrína, ve které je všechno stejné, nic neříká.
            var card = Card(list, unlocked ? UiPalette.PanelGood : UiPalette.PanelDeep);
            var row = Row(card);
            var text = new VisualElement();
            text.style.flexGrow = 1f;
            text.style.flexShrink = 1f;
            if (!unlocked && achievement.Hidden)
            {
                row.Add(text);
                Line(text, loc["achievement.hidden"], UiPalette.TextDim);
                return;
            }

            var icon = new Image { image = Icon(index, locked: !unlocked), pickingMode = PickingMode.Ignore };
            icon.style.width = IconSize;
            icon.style.height = IconSize;
            icon.style.flexShrink = 0f;
            icon.style.marginRight = 12f;
            row.Add(icon);
            row.Add(text);
            Line(text, loc[achievement.NameKey], unlocked ? UiPalette.TextBright : UiPalette.TextDim);
            Line(text, loc[achievement.DescriptionKey], UiPalette.Text);
            Line(text, unlocked ? loc["quest.done"] : loc["achievement.locked"], unlocked ? UiPalette.Good : UiPalette.TextDim);
        }

        /// <summary>Odznak jako textura (jednou za otevření obrazovky; řádky Unity jdou zdola).</summary>
        private Texture2D Icon(int index, bool locked)
        {
            if (_icons.TryGetValue((index, locked), out var cached))
            {
                return cached;
            }

            var pixels = _badge.Paint(_simulation.Content.Achievements[index], locked);
            var colors = new Color32[IconSize * IconSize];
            for (int y = 0; y < IconSize; y++)
            {
                for (int x = 0; x < IconSize; x++)
                {
                    var p = pixels[y * IconSize + x];
                    colors[(IconSize - 1 - y) * IconSize + x] = new Color32(p.R, p.G, p.B, p.A);
                }
            }

            var texture = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, mipChain: false)
            {
                name = "Achievement badge",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels32(colors);
            texture.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            _icons[(index, locked)] = texture;
            return texture;
        }
    }
}
