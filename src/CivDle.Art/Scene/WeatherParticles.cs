using CivDle.Core.Content;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Počasí přes scénu (převod MonoGame <c>WeatherRenderer</c>, living-map.md
/// §7 — „počasí je levné, jen musí být cílené"): barevný závoj podle jevu
/// a srážky — déšť, sníh, písek. Co a jak husté, je v datech
/// (<see cref="WeatherDef"/>); tady je jen pohyb.
///
/// <para><b>Srážky žijí na obrazovce</b>, ne ve světě: padají mezi kamerou
/// a městem, takže se s posunem mapy nehýbou. Malíř je jen přepočte do
/// světa podle výřezu. Pevný bazén, žádné alokace za snímek.</para>
///
/// <para><b>Nástup a odeznění:</b> nový jev nenastoupí, dokud starý
/// neodezní (<see cref="FadeSeconds"/>) — déšť a sníh přes sebe by byl
/// nesmysl a skok z ničeho na plnou sílu vypadal jako přepnutý vypínač.</para>
///
/// <para><b>Oproti MonoGame:</b> náhoda je ze seedu (MonoGame bral sdílenou
/// <c>Random.Shared</c>) — stejné počasí se rozsype stejně, testy jsou
/// opakovatelné.</para>
/// </summary>
public sealed class WeatherParticles
{
    /// <summary>Nejvíc částic naráz.</summary>
    public const int MaxParticles = 320;

    /// <summary>Jak dlouho trvá, než počasí naplno nastoupí nebo odezní (s).</summary>
    public const float FadeSeconds = 3.5f;

    private readonly GameContent _content;
    private readonly Random _random;
    private readonly float[] _x = new float[MaxParticles];
    private readonly float[] _y = new float[MaxParticles];
    private readonly float[] _velocityX = new float[MaxParticles];
    private readonly float[] _velocityY = new float[MaxParticles];
    private int _activeWeather = -1;
    private int _fadingOut = -1;

    public WeatherParticles(GameContent content, long seed)
    {
        _content = content;
        _random = new Random((int)(seed & 0x7FFFFFFF) ^ 0x3EA7);
    }

    /// <summary>Kolik částic je v provozu.</summary>
    public int ActiveCount { get; private set; }

    /// <summary>Nakolik je jev naplno (0–1).</summary>
    public float Strength { get; private set; }

    /// <summary>Který jev se právě kreslí (i doznívající); −1 = žádný.</summary>
    public int Shown => _fadingOut >= 0 ? _fadingOut : _activeWeather;

    /// <summary>Vzhled srážek podle druhu: velikost v pixelech obrazovky a barva při plné síle.</summary>
    public static (int Width, int Height, Rgba Color) Look(string particle) => particle switch
    {
        "rain" => (1, 14, new Rgba(180, 205, 235) * 0.5f),
        "snow" => (3, 3, Rgba.White * 0.85f),
        "sand" => (4, 2, new Rgba(214, 180, 120) * 0.7f),
        _ => (0, 0, Rgba.Transparent),
    };

    /// <summary>Hustota a rychlost (pixely obrazovky za s) podle druhu — déšť padá rychle a šikmo, sníh se snáší.</summary>
    public static (int Count, float VelocityX, float VelocityY) Motion(WeatherDef weather) => weather.Particle switch
    {
        "rain" => (weather.Extreme ? MaxParticles : 160, -90f, 900f),
        "snow" => (weather.Extreme ? MaxParticles : 120, -30f, 120f),
        "sand" => (MaxParticles, -520f, 90f),
        _ => (0, 0f, 0f),
    };

    /// <summary>Posune částice; při změně jevu nechá starý odeznít a rozsype nový.</summary>
    /// <param name="weatherIndex">Běžící jev (<c>Simulation.CurrentWeatherIndex</c>), −1 = žádný.</param>
    /// <param name="screenWidth">Šířka obrazovky v pixelech.</param>
    /// <param name="screenHeight">Výška obrazovky v pixelech.</param>
    public void Update(float dt, int weatherIndex, float screenWidth, float screenHeight)
    {
        if (weatherIndex != _activeWeather)
        {
            if (Strength > 0f && _fadingOut < 0)
            {
                _fadingOut = _activeWeather;
            }

            Strength -= dt / FadeSeconds;
            if (Strength <= 0f)
            {
                Strength = 0f;
                _fadingOut = -1;
                _activeWeather = weatherIndex;
                Reset(weatherIndex, screenWidth, screenHeight);
            }
        }
        else if (Strength < 1f)
        {
            Strength = Math.Min(1f, Strength + dt / FadeSeconds);
        }

        for (int i = 0; i < ActiveCount; i++)
        {
            _x[i] += _velocityX[i] * dt;
            _y[i] += _velocityY[i] * dt;

            // Co vypadne dole nebo po straně, se vrátí nahoru.
            if (_y[i] > screenHeight || _x[i] > screenWidth || _x[i] < -20)
            {
                _x[i] = _random.Next(-40, (int)screenWidth + 40);
                _y[i] = -10;
            }
        }
    }

    /// <summary>Závoj a srážky přes výřez.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="zoom">Přiblížení (pixely obrazovky na pixel světa).</param>
    public void Paint(RectI view, float zoom, IQuadSink sink)
    {
        int shown = Shown;
        if (shown < 0 || Strength <= 0f || zoom <= 0f)
        {
            return;
        }

        var def = _content.Weather[shown];
        if (def.TintAlpha > 0)
        {
            sink.Fill(view, def.TintColor.ToRgba() * ((float)def.TintAlpha * Strength));
        }

        var (width, height, color) = Look(def.Particle);
        if (width == 0)
        {
            return;
        }

        float toWorld = 1f / zoom;
        var tint = color * Strength;

        // Kapka je měkká čárka (přechod paprsku: průhledné konce), ne plný
        // obdélníček — ostré čárky na snímku vypadaly jako škrábance přes obraz.
        string image = def.Particle == "rain" ? FxImages.BeamId : FxImages.PixelId;
        for (int i = 0; i < ActiveCount; i++)
        {
            sink.Sprite(
                image,
                view.X + (int)_x[i] * toWorld, view.Y + (int)_y[i] * toWorld,
                width * toWorld, height * toWorld, tint);
        }
    }

    private void Reset(int weatherIndex, float screenWidth, float screenHeight)
    {
        if (weatherIndex < 0 || weatherIndex >= _content.Weather.Count)
        {
            ActiveCount = 0;
            return;
        }

        var (count, velocityX, velocityY) = Motion(_content.Weather[weatherIndex]);
        ActiveCount = count;
        for (int i = 0; i < ActiveCount; i++)
        {
            _x[i] = _random.Next(-40, (int)screenWidth + 40);
            _y[i] = _random.Next(-(int)screenHeight, (int)screenHeight);
            float jitter = 0.75f + (float)_random.NextDouble() * 0.5f;
            _velocityX[i] = velocityX * jitter;
            _velocityY[i] = velocityY * jitter;
        }
    }
}
