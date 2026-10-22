#nullable enable
using CivDle.Core.Sim;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using CivDle.Logic.Ui;
using CivDle.World.Overlays;

namespace CivDle.UI.Hud
{
    /// <summary>
    /// Co HUD potřebuje z rozehrané hry: simulaci, nástroje mapy, kameru,
    /// překryvy, rychlost času, průvodce a vstup. Skládá ho herní scéna (App);
    /// HUD si nic nehledá sám (DI, CLAUDE.md).
    /// </summary>
    public sealed class HudContext
    {
        public HudContext(
            UiContext ui,
            Simulation simulation,
            MapTools tools,
            Camera2D camera,
            WorldOverlays overlays,
            GameSpeed speed,
            OnboardingGuide guide,
            IPointerInput pointer,
            IHudHost host,
            Core.Galaxy.GalaxySession? session = null)
        {
            Session = session;
            Ui = ui;
            Simulation = simulation;
            Tools = tools;
            Camera = camera;
            Overlays = overlays;
            Speed = speed;
            Guide = guide;
            Pointer = pointer;
            Host = host;
        }

        public UiContext Ui { get; }

        public Simulation Simulation { get; }

        /// <summary>Nástroje mapy (stavba, silnice, sázení…) i s duchy.</summary>
        public MapTools Tools { get; }

        /// <summary>Logická kamera scény (centrování, výřez minimapy).</summary>
        public Camera2D Camera { get; }

        /// <summary>Které překryvy světa jsou zapnuté (hrdla, sítě, podmoří).</summary>
        public WorldOverlays Overlays { get; }

        /// <summary>Pauza / 1× / 2× / 3×.</summary>
        public GameSpeed Speed { get; }

        /// <summary>Průvodce prvními minutami (kam ukázat, tichý start).</summary>
        public OnboardingGuide Guide { get; }

        /// <summary>Myš (bublina dlaždice pod kurzorem).</summary>
        public IPointerInput Pointer { get; }

        /// <summary>Akce, které umí jen herní scéna.</summary>
        public IHudHost Host { get; }

        /// <summary>Galaxie hry (mapa galaxie, přepínač světů); <c>null</c> ve výzvě.</summary>
        public Core.Galaxy.GalaxySession? Session { get; }

        /// <summary>
        /// Modlitba čekající na cíl na mapě: obrazovka modliteb ji založí,
        /// klik do mapy (<c>WorldInteraction</c>) ji pronese.
        /// </summary>
        public PrayerTargeting Prayer { get; } = new PrayerTargeting();
    }

    /// <summary>
    /// Akce HUD, které patří herní scéně — vlastní kameru a ví, co se právě
    /// hraje. HUD jen řekne, co hráč chce.
    /// </summary>
    public interface IHudHost
    {
        /// <summary>Zamkne fotorežim (F11): HUD zmizí, hra běží dál.</summary>
        bool PhotoMode { get; }

        /// <summary>Hra jen pro ukázku do obchodu — bez toastů a průvodce.</summary>
        bool CaptureMode { get; }

        /// <summary>Je kurzor nad prvkem UI, který chytá myš? (Bublina dlaždice pak mlčí.)</summary>
        bool PointerOverUi { get; }
    }
}
