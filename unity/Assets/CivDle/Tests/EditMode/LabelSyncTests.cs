#nullable enable
using System.IO;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Core.World;
using CivDle.Logic.Scene;
using CivDle.World;
using CivDle.World.Labels;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Popisky světa (F2 bod 4): jména sídel s hodností a čtvrti, pool prvků,
    /// z výšky číslo populace.
    /// </summary>
    public sealed class LabelSyncTests
    {
        [Test]
        public void ASettlementGetsItsNameAndRankAndADistrictItsLabel()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = Town(content);
            var atlas = new RuntimeSpriteAtlas(new SpriteCatalog(content.Fauna, content.Buildings.All));
            var layer = new VisualElement();
            var loc = new Localization(content.Languages, "cs");
            var labels = new LabelSync(content, loc, atlas, layer);
            try
            {
                var camera = Camera(sim, zoom: 1.6f);
                labels.Present(sim, camera, uiScale: 1f);

                Assert.That(labels.VisibleLabels, Is.GreaterThanOrEqualTo(2), "sídlo i čtvrť");
                var settlement = sim.Settlements[0];
                string name = content.SettlementNames[settlement.NameIndex];
                bool found = false;
                for (int i = 0; i < labels.VisibleLabels; i++)
                {
                    found |= labels.TextAt(i).StartsWith(name);
                }

                Assert.IsTrue(found, $"popisek sídla {name}");

                // Týž snímek znovu nepřidá prvky — jen je přesune.
                int children = layer.childCount;
                labels.Present(sim, camera, uiScale: 1f);
                Assert.AreEqual(children, layer.childCount);
            }
            finally
            {
                labels.Dispose();
                atlas.Dispose();
            }
        }

        [Test]
        public void FromAfarThePopulationShows()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = Town(content);
            var atlas = new RuntimeSpriteAtlas(new SpriteCatalog(content.Fauna, content.Buildings.All));
            var layer = new VisualElement();
            var labels = new LabelSync(content, new Localization(content.Languages, "cs"), atlas, layer);
            try
            {
                labels.Present(sim, Camera(sim, WorldLod.AggregateZoom * 0.5f), uiScale: 1f);
                var population = layer.Q<Label>("population");
                Assert.AreEqual(DisplayStyle.Flex, population.style.display.value);
                Assert.AreEqual(CivDle.Core.Numbers.Format(sim.Population), population.text);

                labels.Present(sim, Camera(sim, 1.6f), uiScale: 1f);
                Assert.AreEqual(DisplayStyle.None, population.style.display.value, "zblízka populace nepatří do obrazu");
            }
            finally
            {
                labels.Dispose();
                atlas.Dispose();
            }
        }

        /// <summary>
        /// Pod panel HUD se jméno nekreslí (F8): poloprůhledným pozadím by
        /// prosvítalo mezi čísly surovin. Mimo panel zůstane.
        /// </summary>
        [Test]
        public void ANameDoesNotGoUnderAHudPanel()
        {
            var content = new ContentLoader().LoadFrom(DataDirectory);
            var sim = Town(content);
            var atlas = new RuntimeSpriteAtlas(new SpriteCatalog(content.Fauna, content.Buildings.All));
            var layer = new VisualElement();
            var labels = new LabelSync(content, new Localization(content.Languages, "cs"), atlas, layer);
            try
            {
                var camera = Camera(sim, zoom: 1.6f);
                var settlement = sim.Settlements[0];
                string name = content.SettlementNames[settlement.NameIndex];
                var at = camera.WorldToScreen(new System.Numerics.Vector2(settlement.CenterX * 16f, settlement.CenterY * 16f));

                labels.Blocked.Add(new Rect(at.X - 40f, at.Y - 40f, 80f, 80f));
                labels.Present(sim, camera, uiScale: 1f);
                Assert.IsFalse(Shows(labels, name), "jméno pod panelem se nekreslí");

                labels.Blocked.Clear();
                labels.Blocked.Add(new Rect(0f, 0f, 60f, 60f)); // panel v rohu, daleko od města
                labels.Present(sim, camera, uiScale: 1f);
                Assert.IsTrue(Shows(labels, name), "mimo panel zůstane");
            }
            finally
            {
                labels.Dispose();
                atlas.Dispose();
            }
        }

        private static bool Shows(LabelSync labels, string name)
        {
            for (int i = 0; i < labels.VisibleLabels; i++)
            {
                if (labels.TextAt(i).StartsWith(name))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Blok domů — po odtikání najde systém sídlo i čtvrť.</summary>
        private static Simulation Town(GameContent content)
        {
            var sim = new Simulation(content, new UniformTerrain(content.Biomes.IndexOf("grassland")));
            sim.SkipTutorial();
            int house = content.Buildings.IndexOf("house");
            for (int y = 1; y < 6; y++)
            {
                for (int x = 1; x < 6; x++)
                {
                    sim.TryPlaceBuildingFree(house, x, y);
                }
            }

            for (int i = 0; i < 200; i++)
            {
                sim.Tick();
            }

            Assert.IsNotEmpty(sim.Settlements, "blok domů musí být sídlo");
            return sim;
        }

        private static Camera2D Camera(Simulation sim, float zoom)
        {
            var camera = new Camera2D();
            camera.SetViewport(1280, 720);
            camera.CenterOn(new System.Numerics.Vector2(3.5f * 16f, 3.5f * 16f), zoom);
            return camera;
        }

        private static string DataDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data"));
    }
}
