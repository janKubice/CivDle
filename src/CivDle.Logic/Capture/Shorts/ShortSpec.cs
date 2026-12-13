using System.Numerics;
using CivDle.Core.Sim;

namespace CivDle.Logic.Capture.Shorts;

/// <summary>Jak se záběr skládá do svislého videa.</summary>
public enum ShortLayout
{
    /// <summary>Svět nakreslený rovnou na výšku (1080×1920), bez HUD — jako fotorežim.</summary>
    Full,

    /// <summary>
    /// Hra na šířku i s HUD a obrazovkami (1920×1080); skládací skript ji dá
    /// doprostřed svislého videa nad rozmazaný svět („karta").
    /// </summary>
    Card,
}

/// <summary>Připravený svět záběru: simulace a dlaždice, na kterou se kamera dívá.</summary>
public sealed record ShortStage(Simulation Simulation, int FocusX, int FocusY);

/// <summary>Popisek uprostřed videa (sekundy od začátku hotového videa).</summary>
public sealed record ShortCaption(string Text, double Start, double End);

/// <summary>
/// Jeden záběr shortu.
///
/// <para>Svět připraví <see cref="Stage"/> (fixtury z <see cref="ShortScenes"/>),
/// kameru vede <see cref="ShortCamera"/> s náběhem, doběhem a jemným driftem, jako
/// když hráč táhne myší; <see cref="Direct"/> dělá za hráče akce (kurzor, stavba,
/// zóna) a <see cref="Advance"/> může místo prostého tikání hrát za hráče
/// (náhradní hráč při časosběru růstu).</para>
///
/// <para>Bez tilt-shiftu (rozmazaný horní a dolní okraj): na výšku by rozmazal
/// třetinu obrazu a ve hře ho hráč vidí jen ve fotorežimu — shorty mají
/// vypadat jako hraní.</para>
///
/// <para>Simulaci posouvá snímek, ne čas počítače: <see cref="Speed"/> herních sekund
/// na sekundu videa (časosběr = stovky), stejný seed dá vždy stejné video.</para>
/// </summary>
public sealed record ShortSegment(
    double Seconds,
    Func<ShortWorlds, ShortStage> Stage,
    float ZoomFrom,
    float ZoomTo,
    Vector2 PanFrom = default,
    Vector2 PanTo = default,
    double? DayFrom = null,
    double? DayTo = null,
    double Speed = 1.0,
    Func<double, double>? SpeedCurve = null,
    Action<ShortContext>? Direct = null,
    Action<ShortContext, int>? Advance = null,
    ShortLayout Layout = ShortLayout.Full,
    float DriftPixels = 10f,
    int ZoomSteps = 0,
    bool TiltShift = false,
    bool Fog = false,
    string? Screen = null)
{
    /// <summary>Počet snímků záběru při <see cref="VideoTiming.Fps"/>.</summary>
    public int FrameCount => VideoTiming.FrameCount(Seconds);

    /// <summary>Rozměr snímku podle uspořádání.</summary>
    public (int Width, int Height) Size => Layout == ShortLayout.Full ? (1080, 1920) : (1920, 1080);

    /// <summary>Herní sekundy na sekundu videa v daném místě záběru (0–1).</summary>
    public double SpeedAt(double progress) => SpeedCurve?.Invoke(progress) ?? Speed;
}

/// <summary>
/// Jeden short: záběry za sebou (skládací skript je prolne), hudba světa
/// a popisky. Háček na začátku a konec videa bere skript z rozpisu
/// (<c>docs/steam/shorts-plan.csv</c>), ne odsud — texty mají jedno místo.
/// </summary>
public sealed record ShortSpec(
    int Number,
    string Name,
    string? Music,
    IReadOnlyList<ShortSegment> Segments,
    IReadOnlyList<ShortCaption>? Captions = null,
    bool Loop = false,
    double Crossfade = 0.5)
{
    /// <summary>Délka hotového videa bez koncové karty (záběry minus prolnutí).</summary>
    public double Seconds => Segments.Sum(s => s.Seconds) - Crossfade * Math.Max(0, Segments.Count - 1);
}
