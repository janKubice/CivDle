#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Core.Galaxy;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Core.World;

namespace CivDle.App
{
    /// <summary>
    /// Co se má hrát: simulace, kterou herní scéna převezme, údaje o světě
    /// pro save (seed, velikost, předvolba — obdoba <c>WorldInfo</c>),
    /// galaktická session a souhrn toho, co se stalo offline.
    ///
    /// <para>Session se zakládá i pro novou hru, stejně jako v MonoGame
    /// <c>GameplayScreen</c> — galaxie se otevře Hvězdnou bránou kdykoli
    /// později a save ji pak musí umět nést.</para>
    /// </summary>
    public sealed class GameLaunch
    {
        public GameLaunch(Simulation simulation, SaveMetadata metadata, string description, GalaxySession? session = null, OfflineSummary? offline = null)
        {
            Simulation = simulation;
            Metadata = metadata;
            Description = description;
            Session = session;
            Offline = offline;
        }

        public Simulation Simulation { get; }

        public SaveMetadata Metadata { get; }

        /// <summary>Odkud hra je (do logu): „save …", „nová hra …".</summary>
        public string Description { get; }

        /// <summary>Galaxie (hodiny, ostatní světy, loď); <c>null</c> bez galaxie (testy, výzvy).</summary>
        public GalaxySession? Session { get; }

        /// <summary>Souhrn dohnaného offline postupu; <c>null</c>, když se nic nedohánělo.</summary>
        public OfflineSummary? Offline { get; }

        /// <summary>Tatáž hra se souhrnem offline postupu (po načítací obrazovce).</summary>
        public GameLaunch WithOffline(OfflineSummary? offline) => new GameLaunch(Simulation, Metadata, Description, Session, offline);

        /// <summary>Načtená hra ze savu; s <paramref name="galaxy"/> i s galaxií ze savu.</summary>
        public static GameLaunch FromSave(LoadedSave loaded, string path, GalaxyContent? galaxy = null) =>
            new GameLaunch(loaded.Simulation, loaded.Metadata, $"save {path}",
                galaxy != null && !loaded.Simulation.InScenario ? GalaxySession.Resume(galaxy, loaded) : null);

        /// <summary>
        /// Nová hra na výchozí předvolbě — obdoba „Hrát" z MonoGame menu
        /// (<c>WorldLauncher.QuickStart</c>): seed z prověřených světů, které
        /// spolehlivě vyrostou, jinak náhodný.
        /// </summary>
        public static GameLaunch NewGame(GameContent content, long? seed = null, GalaxyContent? galaxy = null)
        {
            var seeds = content.Gameplay.Onboarding.QuickStartSeeds;
            long chosen = seed ?? (seeds.Count > 0 ? seeds[0] : Core.WorldGen.SeedUtil.NewRandom());
            return NewWorld(content, chosen, content.WorldGen.DefaultPresetIndex, sandbox: false, frontier: false, galaxy);
        }

        /// <summary>
        /// Nový svět s volbami (MonoGame <c>WorldLauncher.Start</c>): nekonečný
        /// terén se nepočítá dopředu, velikost se do savu ukládá jen kvůli
        /// zpětné kompatibilitě.
        /// </summary>
        public static GameLaunch NewWorld(GameContent content, long seed, int presetIndex, bool sandbox, bool frontier, GalaxyContent? galaxy = null)
        {
            var preset = content.WorldGen.Presets[presetIndex];
            var simulation = new Simulation(content, new ProceduralTerrain(content.Biomes, preset, seed), seed);
            if (sandbox)
            {
                simulation.MarkAsSandbox(); // volí se jen tady — rozehraná hra režim nemění
            }

            if (frontier && !Edition.IsDemo)
            {
                simulation.EnableFrontierDefense();
            }

            string sizeId = content.WorldGen.Sizes[content.WorldGen.DefaultSizeIndex].Id;
            var metadata = new SaveMetadata(seed, sizeId, preset.Id, DateTime.UtcNow);
            var session = galaxy != null ? GalaxySession.Resume(galaxy, new LoadedSave(simulation, metadata, null)) : null;
            return new GameLaunch(simulation, metadata, $"nová hra (seed {seed}, {preset.Id})", session);
        }
    }
}
