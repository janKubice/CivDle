using System.Numerics;
using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Capture.Shorts;

/// <summary>
/// Stav jednoho snímku záběru, který čte renderer a mění režie záběru
/// (<see cref="ShortSegment.Direct"/>): kde je kurzor, kdy se kliklo, kam se
/// dívá kamera, jaký náhled zóny je vidět a jaká obrazovka hry je otevřená.
///
/// <para>Vrstva: čistá logika nad simulací. Nic nekreslí — kurzor, náhled zóny
/// a obrazovky dokreslí Unity podle těchhle hodnot.</para>
/// </summary>
public sealed class ShortContext
{
    public ShortContext(ShortStage stage, ShortSegment segment)
    {
        Simulation = stage.Simulation;
        Segment = segment;
        FocusX = stage.FocusX;
        FocusY = stage.FocusY;
        FrameCount = segment.FrameCount;
    }

    public Simulation Simulation { get; }

    public GameContent Content => Simulation.Content;

    public ShortSegment Segment { get; }

    /// <summary>Dlaždice, kolem které se kamera točí (výchozí z přípravy).</summary>
    public int FocusX { get; set; }

    public int FocusY { get; set; }

    public int Frame { get; set; }

    public int FrameCount { get; }

    /// <summary>Sekundy od začátku záběru.</summary>
    public double Seconds => Frame / (double)VideoTiming.Fps;

    /// <summary>Postup záběru 0–1.</summary>
    public double Progress => FrameCount <= 1 ? 1 : Math.Clamp(Frame / (double)(FrameCount - 1), 0, 1);

    /// <summary>Volná paměť režie (stav mezi snímky, náhradní hráč…).</summary>
    public Dictionary<string, object> State { get; } = new();

    // --- kurzor --------------------------------------------------------------

    /// <summary>Je kurzor vidět?</summary>
    public bool CursorVisible { get; set; }

    /// <summary>Hrot kurzoru v dlaždicích (desetinně — kurzor jezdí plynule).</summary>
    public Vector2 CursorTile { get; set; }

    /// <summary>Hrot kurzoru v pixelech karty (jen <see cref="ShortLayout.Card"/>; má přednost před dlaždicí).</summary>
    public Vector2? CursorScreen { get; set; }

    /// <summary>Drží se tlačítko (tažení zóny, silnice)?</summary>
    public bool CursorDown { get; set; }

    /// <summary>Kdy se naposledy kliklo (sekundy záběru) — kroužek kliku.</summary>
    public double LastClick { get; private set; } = -100;

    /// <summary>Jak dávno se kliklo (s).</summary>
    public double SinceClick => Seconds - LastClick;

    public void Click() => LastClick = Seconds;

    // --- kamera a obraz --------------------------------------------------------

    /// <summary>Přepíše střed kamery (dlaždice); null = podle záběru.</summary>
    public Vector2? CameraTile { get; set; }

    /// <summary>Přepíše přiblížení; null = podle záběru.</summary>
    public float? Zoom { get; set; }

    /// <summary>Náhled zóny při tažení: typ a obdélník (dlaždice); null = žádný.</summary>
    public (int Type, int X, int Y, int Width, int Height)? ZonePreview { get; set; }

    /// <summary>Obrazovka hry otevřená na kartě (klíč pro Unity); null = žádná.</summary>
    public string? Screen { get; set; }

    /// <summary>Přepíše rychlost simulace (herní s na s videa); null = podle záběru.</summary>
    public double? Speed { get; set; }

    /// <summary>Čas dne, který má záběr ukázat (0–1); null = jak jde simulace.</summary>
    public double? TimeOfDay { get; set; }

    /// <summary>
    /// Modlitba pronesená v tomhle snímku (efekt z dat, výsledek, dlaždice kliku).
    /// Podívanou (záblesk, ohnivá koule, otřes) hra kreslí jen po kliku hráče,
    /// ne ze simulace — renderer ji podle tohohle přidá sám a hodnotu vynuluje.
    /// </summary>
    public (string Effect, PrayerOutcome Outcome, Vector2 Tile)? Prayer { get; set; }

    /// <summary>
    /// Plynulý přesun mezi dvěma body v čase <paramref name="from"/>–<paramref name="to"/>
    /// (sekundy záběru): náběh a doběh jako ruka s myší, uprostřed lehký oblouk.
    /// </summary>
    public static Vector2 Glide(Vector2 a, Vector2 b, double from, double to, double now, float arc = 0.12f)
    {
        float t = (float)Math.Clamp((now - from) / Math.Max(0.001, to - from), 0, 1);
        float eased = t * t * (3f - 2f * t);
        var straight = Vector2.Lerp(a, b, eased);
        var direction = b - a;
        var normal = new Vector2(-direction.Y, direction.X) * arc;
        return straight + normal * (4f * eased * (1f - eased));
    }
}

/// <summary>
/// Sklad světů pro záběry: obsah galaxie a poslední připravený svět (záběr
/// může navázat na předchozí — stejné město v jiném ročním období).
/// </summary>
public sealed class ShortWorlds
{
    public ShortWorlds(GalaxyContent galaxy) => Galaxy = galaxy;

    public GalaxyContent Galaxy { get; }

    public GameContent Home => Galaxy.Home;

    /// <summary>Svět předchozího záběru téhož shortu (null u prvního).</summary>
    public ShortStage? Previous { get; set; }

    /// <summary>Svět připravený dřív pod klíčem — kulisa se nestaví dvakrát.</summary>
    public Dictionary<string, ShortStage> Cache { get; } = new();

    public void Remember(ShortStage stage) => Previous = stage;
}
