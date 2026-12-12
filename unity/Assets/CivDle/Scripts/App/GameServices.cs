#nullable enable
using System.Linq;
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Platform;
using CivDle.Core.Save;
using CivDle.Logic.Life;
using CivDle.UI;
using CivDle.World;
using CivDle.World.Audio;
using CivDle.World.Meshes;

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
    public sealed class GameServices : System.IDisposable
    {
        /// <param name="platform">Steam, když běží, jinak lokální platforma v profilu (<see cref="CreateLocalPlatform"/>).</param>
        /// <param name="friends">Kamarádi ze Steamu pro karavany; <c>null</c> = nikdo.</param>
        public GameServices(
            ContentPaths paths, CommandLine commandLine, GameContent content, GalaxyContent galaxy, SpriteCatalog sprites,
            IPlatformServices? platform = null, FriendRoster? friends = null)
        {
            Paths = paths;
            CommandLine = commandLine;
            Content = content;
            Galaxy = galaxy;
            Sprites = sprites;
            Atlas = new RuntimeSpriteAtlas(sprites);
            Materials = new WorldMaterials();
            Slots = new SaveSlots(paths.MainSavePath);
            Settings = new SettingsService(paths, content);
            Loc = new Localization(content.Languages, Settings.Current.Language);
            Profile = new ProfileService(paths);
            Slots.Select(Profile.Current.ActiveSaveSlot);
            Platform = platform ?? CreateLocalPlatform(paths);
            Friends = friends ?? FriendRoster.Empty;
            Audio = new GameAudio();
            Music = new MusicPlayer(
                MusicCatalog.Load(paths.DataDirectory, galaxy.Catalog.Worlds.Select(world => world.Id)),
                paths.DataDirectory)
            {
                Volume = Settings.Current.SafeMusicVolume,
            };
            Settings.Changed += settings => Music.Volume = settings.SafeMusicVolume;
            Flow = new GameFlow(this);
        }

        /// <summary>
        /// Platforma bez Steamu: achievementy, statistiky a žebříčky v souboru
        /// <c>saves/platform.json</c> profilu hry. Steam se k ní přidává jako obálka.
        /// </summary>
        public static LocalPlatformServices CreateLocalPlatform(ContentPaths paths) =>
            new LocalPlatformServices(System.IO.Path.Combine(paths.ProfileDirectory, "saves", "platform.json"))
            {
                PlayerName = System.Environment.UserName,
            };

        /// <summary>
        /// Hru řídí nástroj focení (obchod, trailer): bez zpráv, oslav a uvítacích
        /// oken — na snímku má být město, ne „sklad je plný".
        /// </summary>
        public bool CaptureMode { get; set; }

        /// <summary>
        /// Ukázat úvod (logo studia, znak hry) při prvním vstupu do menu. Nastaví
        /// ho jen běžný start hry; testy a nástroje jdou rovnou na věc.
        /// </summary>
        public bool ShowSplash { get; set; }

        /// <summary>Zvuk hry (zvuky akcí, zvonohra, hudba, smyčky kulis) — jeden posluchač na celou hru.</summary>
        public GameAudio Audio { get; }

        /// <summary>Hudba (skladby z data/music.json) - jiná v menu, v galaxii a na každém světě.</summary>
        public MusicPlayer Music { get; }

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

        /// <summary>
        /// Sprity knihovny složené do textur Unity. Jeden na celou hru: stránky
        /// mají po 16 MB a skládat je při každém vstupu do scény by zdrželo.
        /// Po doplnění knihovny (obsah kolonie) se volá <see cref="RuntimeSpriteAtlas.Sync"/>.
        /// </summary>
        public RuntimeSpriteAtlas Atlas { get; }

        /// <summary>Materiály sítí světa (jeden na stránku atlasu, záře).</summary>
        public WorldMaterials Materials { get; }

        /// <summary>Tři sloty uložených her; ukládá se do aktivního.</summary>
        public SaveSlots Slots { get; }

        /// <summary>Úložiště aktivního slotu (autosave, Pokračovat, Nová hra+).</summary>
        public SaveStore Saves => Slots.Active;

        /// <summary>Nastavení hráče (jazyk, okno, detail, ovládání…).</summary>
        public SettingsService Settings { get; }

        /// <summary>Texty v jazyce hráče (z jádra, stejné klíče jako MonoGame verze).</summary>
        public Localization Loc { get; }

        /// <summary>Profil hráče napříč hrami (achievementy, rekordy, přemapování kláves).</summary>
        public ProfileService Profile { get; }

        /// <summary>
        /// Platforma: Steam (obálka nad lokální, <see cref="CivDle.App.Platform.SteamPlatformServices"/>),
        /// když běží, jinak lokální soubor v profilu.
        /// </summary>
        public IPlatformServices Platform { get; }

        /// <summary>Kamarádi ze Steamu, kteří vozí karavany; bez Steamu nikdo.</summary>
        public FriendRoster Friends { get; }

        /// <summary>
        /// Steam overlay se otevřel (true) nebo zavřel — herní scéna hru
        /// pozastaví. Bez Steamu nepřijde nikdy.
        /// </summary>
        public event System.Action<bool>? OverlayChanged;

        /// <summary>Ohlásí změnu overlaye (volá kořen z události Steamu).</summary>
        public void NotifyOverlay(bool active) => OverlayChanged?.Invoke(active);

        /// <summary>Co hráč dělá, pro přátele na Steamu (bez Steamu nic).</summary>
        public void ShowPresence(PresenceState state) => (Platform as IRichPresence)?.SetPresence(state);

        /// <summary>Vstup za snímek (klávesnice, myš) — obnovuje ho kompoziční kořen na začátku snímku.</summary>
        public InputService Input { get; } = new InputService();

        /// <summary>Vrstvy UI (UI Toolkit); <c>null</c>, dokud je nepřipojí Boot (testy bez UI).</summary>
        public UiHost? Ui { get; private set; }

        /// <summary>Kontext obrazovek UI (zásobník, tooltipy, tok hry); <c>null</c> bez UI.</summary>
        public UiContext? UiContext { get; private set; }

        /// <summary>Tok hry: menu, načítání, hra, ukládání.</summary>
        public GameFlow Flow { get; }

        /// <summary>Připojí UI — volá kompoziční kořen, jakmile má panel a katalog šablon.</summary>
        public void AttachUi(UiHost ui, UiCatalog catalog)
        {
            Ui = ui;
            UiContext = new UiContext(
                catalog, Content, Galaxy, Loc, Settings, Profile, Slots, Sprites, Atlas, Input, Flow,
                ui.Hud, ui.Screens, ui.Popups, Edition.IsDemo, Platform)
            {
                DataDirectory = Paths.DataDirectory,
                Sounds = Audio,
                Images = new PanelImageExporter(ui),
            };
            Flow.Attach(UiContext);
        }

        /// <summary>Uvolní textury atlasu (konec hry, konec testu).</summary>
        public void Dispose()
        {
            Ui?.Dispose();
            Music.Dispose();
            Audio.Dispose();
            Materials.Dispose();
            Atlas.Dispose();
        }
    }
}
