using CivDle.Audio;
using CivDle.Capture;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Platform;
using CivDle.Core.Save;
using CivDle.Core.Sim;
using CivDle.Rendering;
using CivDle.Rendering.Sprites;
using CivDle.Screens;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Myra;

namespace CivDle;

/// <summary>
/// Kompoziční kořen hry: okno, herní smyčka MonoGame, uživatelská nastavení
/// (grafika se aplikuje na GraphicsDeviceManager) a start aplikace. Při startu
/// načte herní obsah (fail-fast) a předá řízení zásobníku obrazovek — sám
/// žádnou herní logiku nedrží.
/// </summary>
public sealed class CivDleGame : Game
{
    private static readonly Color BackgroundColor = new(24, 26, 32);

    /// <summary>Rozlišení snímků do obchodu — Steam chce 1920×1080.</summary>
    private const int CaptureWidth = 1920;
    private const int CaptureHeight = 1080;

    private readonly GraphicsDeviceManager _graphics;
    private readonly SettingsStore _settingsStore;
    private readonly ProfileStore _profileStore;
    private readonly CaptureDirector? _capture;
    private readonly string? _capsuleDirectory;
    private readonly string? _lookDirectory;

    /// <summary>Natáčí se druhá sada podkladů a snímků?</summary>
    private readonly bool _secondSet;

    /// <summary>Kam zapsat otisky spritů (<c>--dump-sprites</c>); null = běžná hra.</summary>
    private readonly string? _spriteDump;
    private readonly TrailerDirector? _trailer;
    private readonly GameContent _content;

    /// <summary>Obsah světů galaxie (kolonie se načítají líně).</summary>
    private readonly GalaxyContent _galaxy;
    private readonly bool _smoke;
    private readonly bool _perf;
    private PerfRun? _perfRun;
    private SmokeRun? _smokeRun;
    private GameplayScreen? _smokeScreen;
    private Simulation? _smokeSimulation;
    private ScreenManager? _screens;

    /// <summary>
    /// Steam, pokud běží. Drží ho hra, protože ho musí každý snímek nechat
    /// zpracovat, co mu přišlo — a to rozhraní <c>IPlatformServices</c>
    /// schválně neumí, aby o Steamu nemuselo vědět jádro.
    /// </summary>
    private Platform.SteamPlatformServices? _steam;

    /// <param name="captureDirectory">
    /// Není-li null, hra se místo menu spustí v režimu focení do obchodu: sama si
    /// vypěstuje město, uloží sadu snímků do téhle složky a skončí.
    /// </param>
    /// <param name="capsuleDirectory">
    /// Není-li null, hra místo menu vyrobí obrázky do obchodu (header, library,
    /// ikonu) a skončí.
    /// </param>
    /// <param name="trailerDirectory">
    /// Není-li null, hra místo menu natočí záběry do traileru (přehlídku spritů
    /// a přelety nad městečky) do téhle složky a skončí.
    /// </param>
    /// <param name="trailerPreview">
    /// Natáčet jen náhled (půlka rozlišení, dvě města) — na posouzení kompozice
    /// to stačí a je to za zlomek času.
    /// </param>
    /// <param name="smoke">
    /// Projet všechny nástroje herní obrazovky a skončit. Chytá pády, které se
    /// projeví až po kliknutí na nástroj — testy simulace na ně nedosáhnou.
    /// </param>
    /// <param name="perf">Změřit dobu vykreslení snímku při různém přiblížení a skončit.</param>
    /// <param name="galaxy">Obsah světů galaxie; null = jen Domovina (bez kolonií).</param>
    /// <param name="secondSet">Natáčet druhou sadu podkladů a snímků do obchodu (<c>--druha</c>).</param>
    /// <param name="content">
    /// Předem načtený herní obsah.
    ///
    /// <para>Načítá se <b>před</b> vytvořením okna schválně. Když se dělalo až
    /// v <c>LoadContent</c>, chyba v datech vybuchla ve chvíli, kdy už okno
    /// existovalo — chybové okno mu vzalo fokus a MonoGame spadl podruhé
    /// v <c>OnDeactivate</c>. Hráč pak místo srozumitelné hlášky dostal
    /// ještě ošklivější .NET dialog.</para>
    /// </param>
    public CivDleGame(
        GameContent content,
        string? captureDirectory = null,
        string? capsuleDirectory = null,
        string? trailerDirectory = null,
        bool trailerPreview = false,
        bool smoke = false,
        bool perf = false,
        GalaxyContent? galaxy = null,
        bool secondSet = false,
        string? spriteDump = null,
        string? lookDirectory = null)
    {
        _lookDirectory = lookDirectory;
        _secondSet = secondSet;
        _spriteDump = spriteDump;
        _content = content;
        _galaxy = galaxy ?? GalaxyContent.HomeOnly(content);
        _smoke = smoke;
        _perf = perf;
        _capture = captureDirectory is null ? null : new CaptureDirector(captureDirectory, secondSet);
        _capsuleDirectory = capsuleDirectory;
        _trailer = trailerDirectory is null
            ? null
            : new TrailerDirector(
                trailerDirectory, trailerPreview ? TrailerPreset.Preview : TrailerPreset.Full);
        _settingsStore = new SettingsStore(GetSettingsPath());
        Settings = _settingsStore.Load();

        // První spuštění: jazyk podle systému, ne jazyk vývojáře. Hráč, který
        // první obrazovce nerozumí, hru zavře dřív, než najde nastavení.
        if (!_settingsStore.Exists)
        {
            var languages = content.Languages.All.Select(l => l.Id).ToList();
            Settings = Settings with
            {
                Language = LanguagePicker.Pick(languages, System.Globalization.CultureInfo.CurrentUICulture),
            };
            _settingsStore.Save(Settings);
        }
        _profileStore = new ProfileStore(GetProfilePath());
        Profile = _profileStore.Load();

        _graphics = new GraphicsDeviceManager(this);
        ApplyGraphicsToManager(Settings);

        // Prahy detailu musí platit od prvního snímku, ne až po prvním otevření
        // nastavení — jinak by hráč se slabým strojem viděl trhaný start.
        DetailLevel.Apply(Settings.Detail);
        Window.Title = "CivDle";
        Window.AllowUserResizing = true;
        IsMouseVisible = true;
    }

    /// <summary>Sdílený SpriteBatch pro všechny obrazovky.</summary>
    public SpriteBatch SpriteBatch { get; private set; } = null!;

    /// <summary>Sdílená 1×1 bílá textura na kreslení obdélníků (budovy, overlay…).</summary>
    public Texture2D WhitePixel { get; private set; } = null!;

    /// <summary>
    /// Měkká skvrna na stíny. Sdílená stejně jako bílý pixel — je to drobný
    /// render zdroj, který potřebuje víc vrstev a nemá smysl ho mít pětkrát.
    /// </summary>
    public SoftShadow SoftShadow { get; private set; } = null!;

    /// <summary>Procedurální sprity a ikony (suroviny, budovy, objekty, agenti).</summary>
    public SpriteLibrary Sprites { get; private set; } = null!;

    /// <summary>
    /// Sdílené zvuky akcí. Bydlí tady, ne v herní obrazovce: cinknout si potřebuje
    /// i strom výzkumu, a druhá kopie by znovu generovala tytéž vzorky.
    /// </summary>
    public GameSounds Sounds { get; private set; } = null!;

    /// <summary>Aktuální uživatelská nastavení.</summary>
    public GameSettings Settings { get; private set; }

    /// <summary>Účet-wide profil hráče (odemčené achievementy).</summary>
    public PlayerProfile Profile { get; }

    /// <summary>Uloží profil (odemčené achievementy) na disk.</summary>
    public void SaveProfile() => _profileStore.Save(Profile);

    /// <summary>Uloží nová nastavení a hned aplikuje grafiku (jazyk řeší Localization).</summary>
    public void ApplySettings(GameSettings settings)
    {
        Settings = settings;
        _settingsStore.Save(settings);
        ApplyGraphicsToManager(settings);
        DetailLevel.Apply(settings.Detail);
        SceneLight.Apply(settings.Shadows);
        _graphics.ApplyChanges();
    }

    protected override void LoadContent()
    {
        SpriteBatch = new SpriteBatch(GraphicsDevice);
        WhitePixel = new Texture2D(GraphicsDevice, 1, 1);
        WhitePixel.SetData(new[] { Color.White });
        SoftShadow = new SoftShadow(GraphicsDevice);
        var dump = _spriteDump is null ? null : new SpriteDump();
        SpriteLibrary.Recorder = dump is null ? null : dump.Record;
        Sprites = new SpriteLibrary(GraphicsDevice, _content.Fauna, _content.Buildings.All);
        if (dump is not null)
        {
            // Totéž, co hra dokreslí za běhu: obsah všech kolonií a ikony planet.
            foreach (var world in _content.Galaxy.Colonies)
            {
                Sprites.EnsureContent(_galaxy.For(world.Id));
            }

            Sprites.EnsurePlanets(_galaxy.Catalog);
            SpriteLibrary.Recorder = null;
            dump.Write(_spriteDump!);
            Exit();
            return;
        }

        // Obrázky z modů přebijí procedurální modely — bez toho by kreslítko
        // v tvůrci obsahu vyrábělo soubory, které nikdo nikdy neuvidí.
        if (!Edition.IsDemo)
        {
            Sprites.LoadModSprites(GraphicsDevice, Path.Combine(AppContext.BaseDirectory, "mods"));
        }
        Sounds = new GameSounds();

        // Zvonohra se ladí z dat (základní tón, délka tónu), takže se musí
        // naladit až po načtení obsahu — a stačí jednou za běh.
        Sounds.TuneCarillon(_content.Carillon);
        MyraEnvironment.Game = this;

        // Tooltipy Myry se kreslí u kurzoru — hráč nemusí očima skákat na spodní
        // lištu, aby se dozvěděl, co tlačítko dělá. Krátká prodleva, ať se bublina
        // neplete při rychlém přejetí lišty.
        MyraEnvironment.TooltipDelayInMs = 260;
        MyraEnvironment.TooltipOffset = new Point(16, 18);

        // Bublina si sama obarví řádky podle toho, o jaký druh údaje jde.
        // Myra jinak umí jen jeden řetězec jednou barvou a popisek budovy má
        // osm druhů řádků — bez barvy je z toho stejnošedý blok, ve kterém
        // hráč pokaždé hledá znovu.
        Screens.RichTooltip.Install();

        // Obsah je načtený už z Program.cs, ještě před vznikem okna — viz
        // dokumentace konstruktoru.
        var content = _content;

        // Obchod je anglicky: snímky do Steamu musí být v jazyce, kterému rozumí
        // každý, kdo si stránku otevře — ne v tom, který má vývojář nastavený.
        bool storeMode = _capture is not null || _capsuleDirectory is not null
            || _trailer is not null || _smoke || _perf || _lookDirectory is not null;
        var localization = new Localization(content.Languages, storeMode ? "en" : Settings.Language);
        var saves = new SaveStore(Path.Combine(GetProfileDirectory(), "saves", "save.civdle"));

        // Platforma: bez Steamu lokální soubor vedle savu. Achievementy a
        // rekordy tak fungují i mimo Steam — hráč o postup nepřijde jen proto,
        // že hru spustil napřímo. Steam se přidá jako druhá implementace.
        var local = new LocalPlatformServices(
            Path.Combine(GetProfileDirectory(), "saves", "platform.json"))
        {
            PlayerName = Environment.UserName,
        };

        // Steam jako obálka nad lokální implementací. Zapisuje se do obojího,
        // takže hráč o postup nepřijde, když si hru jednou spustí bez Steamu —
        // a když Steam neběží vůbec, zůstane všechno jak bylo.
        //
        // V režimech pro nástroje (snímky, trailer, smoke) se Steam nezapíná:
        // je to práce navíc a při natáčení by mohl vyskočit jeho overlay.
        _steam = storeMode ? null : Platform.SteamPlatformServices.TryCreate(local);
        IPlatformServices platform = (IPlatformServices?)_steam ?? local;

        var screens = new ScreenManager(this, content, localization, saves, platform) { IsToolRun = storeMode, Galaxy = _galaxy };
        Sprites.EnsurePlanets(_galaxy.Catalog);

        // Kamarádi se načtou jednou při startu, ne při každé karavaně. Bez
        // Steamu se nenačte nikdo a karavany jezdí dál — jen bez jmen.
        if (_steam is not null)
        {
            screens.Friends.LoadOnce(new Platform.SteamFriendsSource(platform), GraphicsDevice);
        }

        if (_lookDirectory is not null)
        {
            // Záběry kontrolního bodu vzhledu: tytéž scény jako Unity test
            // (LookCheckpointBTests), aby šly položit vedle sebe.
            new LookCheckpointDirector(_lookDirectory).RenderAll(screens, content, _galaxy);
            Exit();
            return;
        }

        if (_capsuleDirectory is not null)
        {
            // Druhá verze má jiné město i jinou hodinu: nízké slunce dává
            // budovám dlouhé stíny a vodě odlesk, kdežto v poledne je scéna
            // plochá. Základní zůstává na poledni, aby šly obě porovnat.
            // Totéž semínko jako základní verze: je prověřené a staví HUSTÉ
            // město. Vlastní semínko mi vyrostlo řídce a na kapsli z něj byla
            // z půlky prázdná mřížka silnic.
            var scene = CityFixture.Grow(content, seed: 20260728, minutes: 14);

            if (_secondSet)
            {
                // Pozdní odpoledne, ne hluboká zlatá hodina: při 0,78 bylo
                // světlo tak nízké, že z města zbyla tmavá kaše. Tady je slunce
                // ještě nad obzorem, ale stíny už jsou dlouhé.
                CityFixture.TickUntilTimeOfDay(scene, from: 0.66, to: 0.70);
            }
            else
            {
                CityFixture.TickUntilPostcardMoment(scene, content, from: 0.40, to: 0.58);
            }

            new CapsuleDirector(_capsuleDirectory, _secondSet).RenderAll(screens, scene);
            Exit();
            return; // _screens zůstává null — Update ani Draw už nemají co dělat
        }

        if (_trailer is not null)
        {
            _trailer.RenderAll(screens);
            Exit();
            return;
        }

        _screens = screens;
        if (_smoke || _perf)
        {
            _smokeSimulation = _perf ? PerfRun.BuildScene(screens) : SmokeRun.BuildScene(screens);
            _smokeScreen = new GameplayScreen(screens, _smokeSimulation, new WorldInfo(20260728, "medium", "continents"));
            _smokeScreen.FocusForCapture(
                new Vector2(
                    (_smokeSimulation.CityCenterX + 0.5f) * Rendering.TerrainRenderer.TileSize,
                    (_smokeSimulation.CityCenterY + 0.5f) * Rendering.TerrainRenderer.TileSize),
                zoom: 2.5f);
            _screens.ReplaceAll(_smokeScreen);
            if (_perf)
            {
                _perfRun = new PerfRun();
            }
            else
            {
                _smokeRun = new SmokeRun();
            }

            return;
        }

        if (_capture is not null)
        {
            _capture.PrepareNextShot(_screens);
            return;
        }

        _screens.ReplaceAll(new MainMenuScreen(_screens));
    }

    protected override void UnloadContent()
    {
        WhitePixel.Dispose();
        Sprites.Dispose();
        Sounds?.Dispose(); // v režimu --dump-sprites se zvuky nezakládají
        _screens?.Friends.Dispose();
        _steam?.Dispose(); // Steamu se sluší říct, že končíme
        base.UnloadContent();
    }

    protected override void Update(GameTime gameTime)
    {
        // Steam musí dostat slovo každý snímek, jinak se nedoručí žádná
        // odpověď a po chvíli se tváří, že hra zamrzla.
        _steam?.Pump();

        if (_perfRun is not null)
        {
            var perfRun = _perfRun;
            _perfRun = null;
            perfRun.Run(_smokeScreen!, _smokeSimulation!, gameTime);
            Exit();
            return;
        }

        if (_smokeRun is not null)
        {
            var run = _smokeRun;
            _smokeRun = null; // jen jednou; případná výjimka probublá do crash.log
            run.Run(_screens!, _smokeScreen!, _smokeSimulation!, gameTime);
            Exit();
            return;
        }

        if (_screens is null)
        {
            return; // režim kapslí/traileru: hotovo v LoadContent, hra se zavírá
        }

        _screens.Update(gameTime);
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(BackgroundColor);
        if (_screens is null)
        {
            return;
        }

        _screens.Draw(gameTime);
        base.Draw(gameTime);

        if (_capture is null)
        {
            return;
        }

        // Snímek se čte až po vykreslení celého rámce — jinak by v něm chyběl HUD.
        if (_capture.AfterDraw(GraphicsDevice))
        {
            if (_capture.Finished)
            {
                Exit();
                return;
            }

            _capture.PrepareNextShot(_screens);
        }
    }

    private void ApplyGraphicsToManager(GameSettings settings)
    {
        // Focení do obchodu má pevné rozlišení: Steam chce 1920×1080 a snímky
        // nesmí záviset na tom, jak měl kdo naposled nastavené okno.
        bool capturing = _capture is not null || _capsuleDirectory is not null
            || _trailer is not null || _smoke || _perf;
        _graphics.PreferredBackBufferWidth = capturing ? CaptureWidth : settings.ResolutionWidth;
        _graphics.PreferredBackBufferHeight = capturing ? CaptureHeight : settings.ResolutionHeight;
        _graphics.SynchronizeWithVerticalRetrace = settings.VSync;
        // Borderless = fullscreen bez přepnutí režimu monitoru (rychlé Alt-Tab).
        _graphics.HardwareModeSwitch = settings.WindowMode == WindowMode.Fullscreen;
        _graphics.IsFullScreen = !capturing && settings.WindowMode != WindowMode.Windowed;
        // Hlasitost je globální přes MonoGame — jeden zdroj pravdy pro všechny zvuky.
        SoundEffect.MasterVolume = settings.MasterVolume;
    }

    /// <summary>Nastavení patří do profilu uživatele — vedle exe nemusí být právo zápisu.</summary>
    private static string GetSettingsPath() => Path.Combine(GetProfileDirectory(), "settings.json");

    /// <summary>Profil (achievementy) patří do profilu uživatele, mimo per-hra save.</summary>
    private static string GetProfilePath() => Path.Combine(GetProfileDirectory(), "profile.json");

    /// <summary>
    /// Složka profilu hry (nastavení, savy). Internal, protože sem míří i
    /// crash.log — vedle exe nemusí být právo zápisu, ve Steamu obzvlášť.
    ///
    /// <para>Proměnná <see cref="ProfileOverrideVariable"/> ji přesměruje:
    /// nástrojové běhy (srovnávací záběry) tak nikdy nezapíšou do profilu
    /// hráče — ani nastavení, ani achievement, ani crash.log.</para>
    /// </summary>
    internal static string GetProfileDirectory() =>
        Environment.GetEnvironmentVariable(ProfileOverrideVariable) is { Length: > 0 } custom
            ? custom
            : PlayerProfileDirectory();

    /// <summary>Proměnná prostředí se složkou profilu místo skutečného profilu hráče.</summary>
    internal const string ProfileOverrideVariable = "CIVDLE_PROFILE_DIR";

    /// <summary>Skutečný profil hráče (<c>%APPDATA%\CivDle</c>) bez ohledu na přesměrování.</summary>
    internal static string PlayerProfileDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "CivDle");
}
