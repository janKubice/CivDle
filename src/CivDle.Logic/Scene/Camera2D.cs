using System.Numerics;

namespace CivDle.Logic.Scene;

/// <summary>
/// 2D kamera nad NEKONEČNOU mapou: pozice (střed pohledu ve world pixelech) + zoom.
/// Pan není nijak omezený (svět nemá hranice), zoom má pevné meze. Čistě render
/// vrstva — simulace o kameře neví.
///
/// <para>Přeneseno z MonoGame verze beze změny výpočtů: souřadnice jsou
/// „obrazové" (world pixely, dlaždice = 16, Y roste dolů), obrazovka má počátek
/// vlevo nahoře. Unity strana převádí na svoje jednotky na jednom místě.</para>
/// </summary>
public sealed class Camera2D
{
    private const float MaxZoom = 6f;
    private const float MinZoom = 0.12f;

    private int _viewportWidth = 1;
    private int _viewportHeight = 1;

    /// <summary>Střed pohledu ve world pixelech.</summary>
    public Vector2 Position { get; set; }

    /// <summary>Měřítko: world pixely × zoom = pixely obrazovky.</summary>
    public float Zoom { get; private set; } = 1.6f;

    /// <summary>
    /// Kam se má kamera skutečně dívat: pozice i s otřesem. V MonoGame verzi
    /// byl otřes součástí matice pro SpriteBatch; Unity kamera si bere tenhle
    /// bod (převod na jednotky Unity dělá <c>TileSpace</c>).
    /// </summary>
    public Vector2 ShakenPosition => Position + _shakeOffset;

    /// <summary>Výška viewportu v pixelech obrazovky (z ní Unity počítá ortografickou velikost).</summary>
    public int ViewportHeight => _viewportHeight;

    /// <summary>Šířka viewportu v pixelech obrazovky.</summary>
    public int ViewportWidth => _viewportWidth;

    // ----- otřes -----

    /// <summary>Jak rychle otřes odezní (podíl za sekundu). Krátký úlek, ne houpačka.</summary>
    private const float ShakeDecayPerSecond = 6f;

    /// <summary>Nejsilnější povolený otřes ve world pixelech — nad tím už jde obraz nečitelně.</summary>
    private const float MaxShake = 26f;

    private readonly Random _shakeNoise = new(0x5EED);
    private Vector2 _shakeOffset;
    private float _shakeStrength;

    /// <summary>
    /// Zatřese pohledem. Používá se u ran, které mají být cítit — dopad
    /// meteoritu bez otřesu vypadal jako ohňostroj, ne jako katastrofa.
    /// </summary>
    /// <param name="strength">Výchylka ve world pixelech.</param>
    public void Shake(float strength) => _shakeStrength = Math.Clamp(
        Math.Max(_shakeStrength, strength), 0f, MaxShake);

    /// <summary>Posune otřes v čase; volá se každý snímek z herní obrazovky.</summary>
    public void UpdateShake(float deltaSeconds)
    {
        if (_shakeStrength <= 0.01f)
        {
            _shakeStrength = 0f;
            _shakeOffset = Vector2.Zero;
            return;
        }

        // Otřes je čistě kosmetika renderu, takže nepotřebuje deterministický
        // generátor jako simulace — stačí, aby se dvě sousední snímky lišily.
        _shakeOffset = new Vector2(
            (float)(_shakeNoise.NextDouble() * 2 - 1) * _shakeStrength,
            (float)(_shakeNoise.NextDouble() * 2 - 1) * _shakeStrength);

        _shakeStrength = Math.Max(0f, _shakeStrength - ShakeDecayPerSecond * _shakeStrength * deltaSeconds);
    }

    /// <summary>
    /// Nastaví měřítko napřímo. Existuje kvůli offscreen kreslení (sdílitelná
    /// karta, kapsle), kde není obrazovka, ke které by šlo přibližovat.
    /// </summary>
    public void SetZoom(float zoom) => Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);

    /// <summary>
    /// Nastaví měřítko <b>bez horní meze</b>. Jen pro kreslení mimo obrazovku.
    ///
    /// <para>Horní mez existuje proto, aby si hráč nepřiblížil scénu do kaše.
    /// Při focení do vyššího rozlišení ale zoom neznamená „přiblížit se" —
    /// znamená „nakreslit tentýž výřez do víc pixelů", a tam by mez usekla
    /// přesně to, kvůli čemu se fotí ve 4K. Na obrazovku se tahle metoda
    /// nepoužívá.</para>
    /// </summary>
    public void SetCaptureZoom(float zoom) => Zoom = Math.Max(MinZoom, zoom);

    /// <summary>Aktualizuje rozměry viewportu — volat každý snímek (okno jde zvětšovat).</summary>
    public void SetViewport(int width, int height)
    {
        _viewportWidth = Math.Max(1, width);
        _viewportHeight = Math.Max(1, height);
    }

    /// <summary>Vycentruje pohled na daný bod ve world pixelech se zvoleným zoomem.</summary>
    public void CenterOn(Vector2 worldPosition, float zoom)
    {
        Position = worldPosition;
        Zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
    }

    /// <summary>Převod bodu obrazovky na world souřadnice.</summary>
    public Vector2 ScreenToWorld(Vector2 screen)
    {
        var center = new Vector2(_viewportWidth * 0.5f, _viewportHeight * 0.5f);
        return (screen - center) / Zoom + Position;
    }

    /// <summary>Převod world souřadnic na bod obrazovky (screen-space popupy).</summary>
    public Vector2 WorldToScreen(Vector2 world)
    {
        var center = new Vector2(_viewportWidth * 0.5f, _viewportHeight * 0.5f);
        return (world - Position) * Zoom + center;
    }

    /// <summary>Viditelný výřez světa (pro culling — kreslí se jen, co je vidět).</summary>
    public (Vector2 Min, Vector2 Max) VisibleWorldBounds()
    {
        var min = ScreenToWorld(Vector2.Zero);
        var max = ScreenToWorld(new Vector2(_viewportWidth, _viewportHeight));
        return (min, max);
    }

    /// <summary>Pan tažením myši: svět se drží pod kurzorem, proto se pozice posouvá proti deltě.</summary>
    public void Pan(Vector2 screenDelta) => Position -= screenDelta / Zoom;

    /// <summary>Pan o world delta (klávesy).</summary>
    public void PanWorld(Vector2 worldDelta) => Position += worldDelta;

    /// <summary>Přiblíží/oddálí tak, aby bod pod kurzorem zůstal na místě.</summary>
    public void ZoomAt(Vector2 screenPoint, float factor)
    {
        var worldUnderCursor = ScreenToWorld(screenPoint);
        Zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);

        var center = new Vector2(_viewportWidth * 0.5f, _viewportHeight * 0.5f);
        Position = worldUnderCursor - (screenPoint - center) / Zoom;
    }
}
