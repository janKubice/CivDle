#nullable enable
using CivDle.Core.Content;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.App
{
    /// <summary>
    /// Co se má hrát: simulace, kterou herní scéna převezme, a údaje o světě
    /// pro save (seed, velikost, předvolba) — obdoba <c>WorldInfo</c>.
    /// </summary>
    public sealed class GameLaunch
    {
        public GameLaunch(Simulation simulation, SaveMetadata metadata, string description)
        {
            Simulation = simulation;
            Metadata = metadata;
            Description = description;
        }

        public Simulation Simulation { get; }

        public SaveMetadata Metadata { get; }

        /// <summary>Odkud hra je (do logu): „save …", „nová hra …".</summary>
        public string Description { get; }

        /// <summary>Načtená hra ze savu.</summary>
        public static GameLaunch FromSave(LoadedSave loaded, string path) =>
            new GameLaunch(loaded.Simulation, loaded.Metadata, $"save {path}");

        /// <summary>
        /// Nová hra na výchozí předvolbě — obdoba „Hrát" z MonoGame menu
        /// (<c>WorldLauncher.QuickStart</c>): seed z prověřených světů, které
        /// spolehlivě vyrostou, jinak náhodný.
        /// </summary>
        public static GameLaunch NewGame(GameContent content, long? seed = null)
        {
            var seeds = content.Gameplay.Onboarding.QuickStartSeeds;
            long chosen = seed ?? (seeds.Count > 0 ? seeds[0] : Core.WorldGen.SeedUtil.NewRandom());
            var preset = content.WorldGen.Presets[content.WorldGen.DefaultPresetIndex];
            var simulation = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, chosen), chosen);
            string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
            var metadata = new SaveMetadata(chosen, sizeId, preset.Id, System.DateTime.UtcNow);
            return new GameLaunch(simulation, metadata, $"nová hra (seed {chosen}, {preset.Id})");
        }
    }
}
