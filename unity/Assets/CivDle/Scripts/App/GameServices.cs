#nullable enable
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Save;

namespace CivDle.App
{
    /// <summary>
    /// Sdílené služby hry — obdoba toho, co v MonoGame verzi nesl
    /// <c>ScreenManager</c> (obsah, savy, sprity…).
    ///
    /// <para>Vytvoří je jednou <see cref="GameBootstrap"/> a předá každé scéně
    /// při vstupu (<see cref="IGameSceneEntry"/>). Žádný singleton, žádné
    /// <c>FindObjectOfType</c> — závislosti tečou jedním směrem, jak chce
    /// CLAUDE.md. Služby přibývají s fázemi převodu (lokalizace, audio,
    /// platforma…).</para>
    /// </summary>
    public sealed class GameServices
    {
        public GameServices(ContentPaths paths, CommandLine commandLine, GameContent content, GalaxyContent galaxy, SpriteCatalog sprites)
        {
            Paths = paths;
            CommandLine = commandLine;
            Content = content;
            Galaxy = galaxy;
            Sprites = sprites;
            Saves = new SaveStore(paths.MainSavePath);
        }

        /// <summary>Kde leží data, mody a profil.</summary>
        public ContentPaths Paths { get; }

        /// <summary>Přepínače, se kterými byla hra spuštěná.</summary>
        public CommandLine CommandLine { get; }

        /// <summary>Obsah Domoviny (menu, výzvy, profil).</summary>
        public GameContent Content { get; }

        /// <summary>Obsah všech světů galaxie (kolonie se načítají líně).</summary>
        public GalaxyContent Galaxy { get; }

        /// <summary>Procedurální sprity (kresba bez enginu); Unity z nich skládá atlas.</summary>
        public SpriteCatalog Sprites { get; }

        /// <summary>Hlavní slot savu.</summary>
        public SaveStore Saves { get; }
    }
}
