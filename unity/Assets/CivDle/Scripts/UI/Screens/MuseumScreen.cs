#nullable enable
using System.Collections.Generic;
using System.Linq;
using CivDle.Core;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Logic.Ui;
using UnityEngine.UIElements;

namespace CivDle.UI.Screens
{
    /// <summary>
    /// Muzeum světů (svety-design.md 2.6; převod MonoGame <c>MuseumScreen</c>):
    /// galaktická sbírka hráče — za každý svět hvězdy, viděná zvěř, rekord
    /// populace a divy. Hvězda jinak zmizí v součtu; Muzeum z nich dělá
    /// sbírku, kterou jde doplňovat i po letech.
    ///
    /// <para>Čte jen profil (<see cref="PlayerProfile.Galaxy"/>) a data světů;
    /// obsah kolonie se načte, až když ho hráč navštívil — nenavštívený svět
    /// je jen silueta.</para>
    /// </summary>
    public sealed class MuseumScreen : DialogScreen
    {
        public MuseumScreen(UiContext ui)
            : base(ui, 560f)
        {
            Rebuild();
        }

        protected override void Build()
        {
            var loc = Ui.Loc;
            var galaxy = Ui.Profile.Current.Galaxy;
            var worlds = Ui.Galaxy.Catalog.Worlds;
            int stars = galaxy.Values.Sum(w => w.Stars.Count);
            int species = galaxy.Values.Sum(w => w.Fauna.Count);
            SetTitle(loc["museum.title"]);
            var list = RememberScroll(460f);
            Line(list, loc.Format("museum.summary", galaxy.Count, worlds.Count, stars, species), UiPalette.TextBright);
            foreach (var world in worlds)
            {
                Header(list, loc[world.NameKey]);
                if (!galaxy.TryGetValue(world.Id, out var collection))
                {
                    Line(list, loc["museum.unvisited"], UiPalette.TextDim);
                    continue;
                }

                WorldCard(list, Ui.Galaxy.For(world.Id), collection);
            }

            Body.Add(list);
            AddButton(loc["panel.close"], Close);
        }

        /// <summary>Jeden svět: hvězdy (splněné jasně, chybějící tlumeně), rekord, divy a zvěř.</summary>
        private void WorldCard(VisualElement list, GameContent content, WorldCollection collection)
        {
            var loc = Ui.Loc;
            foreach (var quest in content.Quests.All)
            {
                if (quest.Group is QuestGroup.Star or QuestGroup.StarMaster)
                {
                    Line(list, loc[quest.NameKey], collection.Stars.Contains(quest.Id) ? UiPalette.Text : UiPalette.TextFaint);
                }
            }

            Line(list, loc.Format("museum.peak", Numbers.Format(collection.PeakPopulation)), UiPalette.Text);
            if (collection.Wonders > 0)
            {
                Line(list, loc.Format("museum.wonders", Numbers.Format(collection.Wonders)), UiPalette.Text);
            }

            // Zvěř: viděné druhy jménem, chybějící jen jako počet — sbírka má
            // lákat k návratu, ne prozradit, co přesně hledat.
            var fauna = content.Fauna;
            var seen = new List<string>();
            for (int i = 0; i < fauna.Count; i++)
            {
                if (collection.Fauna.Contains(fauna[i].Id))
                {
                    seen.Add(loc[$"fauna.{fauna[i].Id}"]);
                }
            }

            Line(list, loc.Format("museum.fauna", seen.Count, fauna.Count), UiPalette.Text);
            if (seen.Count > 0)
            {
                Line(list, string.Join(", ", seen), UiPalette.TextDim);
            }
        }
    }
}
