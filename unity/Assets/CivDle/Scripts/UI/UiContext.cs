#nullable enable
using CivDle.Art;
using CivDle.Core.Content;
using CivDle.Core.Platform;
using CivDle.Core.Save;
using CivDle.Logic.Input;
using CivDle.UI.Controls;
using CivDle.World;
using UnityEngine.UIElements;

namespace CivDle.UI
{
    /// <summary>
    /// Všechno, co obrazovky a HUD potřebují — obdoba MonoGame
    /// <c>ScreenManager</c> bez kreslení: obsah, texty, nastavení, profil,
    /// savy, sprity, vstup, tok hry a vrstvy panelu.
    ///
    /// <para>Skládá ho kompoziční kořen (App) a předává dál; obrazovky si nic
    /// nehledají samy (DI, žádný singleton — CLAUDE.md).</para>
    /// </summary>
    public sealed class UiContext
    {
        private GameContent? _worldContent;

        public UiContext(
            UiCatalog catalog,
            GameContent homeContent,
            GalaxyContent galaxy,
            Localization loc,
            ISettingsAccess settings,
            IProfileAccess profile,
            SaveStore saves,
            SpriteCatalog sprites,
            RuntimeSpriteAtlas atlas,
            IKeyboardInput keyboard,
            IGameFlow flow,
            VisualElement hudLayer,
            VisualElement screenLayer,
            VisualElement popupLayer,
            bool isDemo,
            IPlatformServices? platform = null)
        {
            // Bez platformy (testy): lokální rekordy v dočasném souboru —
            // obrazovka žebříčků se tak dá sestavit i bez profilu.
            Platform = platform ?? new LocalPlatformServices(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "civdle-ui-platform.json"));
            Catalog = catalog;
            HomeContent = homeContent;
            Galaxy = galaxy;
            Loc = loc;
            Settings = settings;
            Profile = profile;
            Saves = saves;
            Sprites = sprites;
            Atlas = atlas;
            Keyboard = keyboard;
            Flow = flow;
            HudLayer = hudLayer;
            ScreenLayer = screenLayer;
            PopupLayer = popupLayer;
            IsDemo = isDemo;
            Tooltips = new Tooltips(popupLayer);
            Screens = new ScreenStack(this);
        }

        public UiCatalog Catalog { get; }

        /// <summary>
        /// Složka s daty hry (kontrola modů jde tímtéž loaderem jako start hry).
        /// Nastaví kompoziční kořen; výchozí je <c>data</c> vedle hry.
        /// </summary>
        public string DataDirectory { get; set; } = System.IO.Path.Combine(System.AppContext.BaseDirectory, "data");

        /// <summary>Složka s mody — tam, kde je hledá i loader při startu. Nastaví kompoziční kořen.</summary>
        public string ModsDirectory { get; set; } = System.IO.Path.Combine(System.AppContext.BaseDirectory, "mods");

        /// <summary>
        /// Zvuky akcí (cinknutí výzkumu, tóny zvonohry). Nastaví kompoziční
        /// kořen; výchozí je ticho (testy UI bez zvuku).
        /// </summary>
        public Logic.Audio.IGameSounds Sounds { get; set; } = Logic.Audio.SilentSounds.Instance;

        /// <summary>
        /// Obrázky z UI do PNG (stránka kroniky). Nastaví kompoziční kořen;
        /// <c>null</c> = obrázky se nenabízejí (testy UI bez panelu do textury).
        /// </summary>
        public Capture.IImageExporter? Images { get; set; }

        /// <summary>
        /// Založí nahrávání modu do Workshopu. Nastaví kompoziční kořen, jen když
        /// běží Steam; <c>null</c> = publikovat se nedá a správce modů tlačítko
        /// neukáže.
        /// </summary>
        public System.Func<IWorkshopUpload>? Workshop { get; set; }

        /// <summary>
        /// Platforma: achievementy, statistiky, žebříčky, mody z Workshopu —
        /// Steam, když běží, jinak lokální soubor v profilu hry (v editoru
        /// <c>editor-profile</c>).
        /// </summary>
        public IPlatformServices Platform { get; }

        /// <summary>Obsah Domoviny (menu, profil, výzvy).</summary>
        public GameContent HomeContent { get; }

        /// <summary>Obsah světa, který se právě hraje (kolonie má vlastní), jinak Domovina.</summary>
        public GameContent Content => _worldContent ?? HomeContent;

        public GalaxyContent Galaxy { get; }

        public Localization Loc { get; }

        public ISettingsAccess Settings { get; }

        public IProfileAccess Profile { get; }

        /// <summary>Hlavní slot savu.</summary>
        public SaveStore Saves { get; }

        /// <summary>Knihovna kresby (rozměry, okna spritů).</summary>
        public SpriteCatalog Sprites { get; }

        /// <summary>Sprity v texturách — ikony do UI.</summary>
        public RuntimeSpriteAtlas Atlas { get; }

        /// <summary>Klávesnice za snímek (Escape, zkratky panelů).</summary>
        public IKeyboardInput Keyboard { get; }

        public IGameFlow Flow { get; }

        public VisualElement HudLayer { get; }

        public VisualElement ScreenLayer { get; }

        public VisualElement PopupLayer { get; }

        public Tooltips Tooltips { get; }

        public ScreenStack Screens { get; }

        /// <summary>Hraje se demo (zamčené položky, odznak edice).</summary>
        public bool IsDemo { get; }

        /// <summary>Hraje se svět s vlastním obsahem (kolonie); <c>null</c> = Domovina.</summary>
        public void UseWorldContent(GameContent? content) =>
            _worldContent = content is { World: { IsHome: false } } ? content : null;

        /// <summary>Ikona ze spritu knihovny (<c>icon.wood</c>, <c>ui.logo</c>…); <c>null</c>, když chybí.</summary>
        public UnityEngine.Sprite? Icon(string id) => Atlas.Get(id);

        /// <summary>
        /// Píše hráč do textového pole (hledání, semínko)? Klávesy pak patří
        /// jemu — „t" v hledání nesmí otevřít výzkum ani posunout kameru.
        /// </summary>
        public bool IsTyping()
        {
            var focused = ScreenLayer.panel?.focusController?.focusedElement as VisualElement;
            for (var element = focused; element != null; element = element.parent)
            {
                if (element is TextField)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
