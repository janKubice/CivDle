using System.Numerics;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Galaxy;

/// <summary>
/// Planeta jako otáčející se koule (převod malování MonoGame <c>PlanetDisk</c>):
/// povrch se promítá na kotouč, strana od slunce tmavne do terminátoru a na
/// noční straně svítí město.
///
/// <para><b>Levně:</b> pro každý pixel kotouče se jednou spočítá zeměpisná
/// šířka, výchozí délka a osvětlení (tabulka pro danou velikost); rotace je
/// pak jen posun v délce. Engine kotouč překresluje pár desítekkrát za
/// sekundu do vlastní textury; tahle třída jen plní pole pixelů — bez
/// alokací při malování.</para>
/// </summary>
public sealed class PlanetDiskPainter
{
    private static readonly Rgba Night = new(10, 14, 30);
    private static readonly Rgba CityGlow = new(255, 214, 140);

    private readonly PlanetSurface _surface;
    private readonly float[] _lon;
    private readonly int[] _row;
    private readonly float[] _light;
    private readonly bool[] _inside;
    private readonly float[] _rim;
    private readonly Rgba _atmosphere;

    /// <param name="surface">Upečený povrch.</param>
    /// <param name="diameter">Průměr kotouče v pixelech.</param>
    /// <param name="atmosphere">Barva atmosféry na okraji.</param>
    public PlanetDiskPainter(PlanetSurface surface, int diameter, Rgba atmosphere)
    {
        _surface = surface;
        _atmosphere = atmosphere;
        Diameter = Math.Max(8, diameter);
        int count = Diameter * Diameter;
        _lon = new float[count];
        _row = new int[count];
        _light = new float[count];
        _inside = new bool[count];
        _rim = new float[count];

        // Slunce zleva shora a trochu zepředu: terminátor přes pravou třetinu.
        var sun = Vector3.Normalize(new Vector3(-0.75f, -0.35f, 0.55f));
        float radius = Diameter / 2f;
        for (int y = 0; y < Diameter; y++)
        {
            for (int x = 0; x < Diameter; x++)
            {
                int i = y * Diameter + x;
                float nx = (x + 0.5f - radius) / radius;
                float ny = (y + 0.5f - radius) / radius;
                float d2 = nx * nx + ny * ny;
                if (d2 > 1f)
                {
                    continue;
                }

                float nz = MathF.Sqrt(1f - d2);
                _inside[i] = true;
                _lon[i] = MathF.Atan2(nx, nz) / (2f * MathF.PI) * PlanetSurface.Width;
                float lat = MathF.Asin(Math.Clamp(ny, -1f, 1f));
                _row[i] = Math.Clamp((int)((lat / MathF.PI + 0.5f) * PlanetSurface.Height), 0, PlanetSurface.Height - 1);
                _light[i] = Vector3.Dot(new Vector3(nx, ny, nz), sun);
                _rim[i] = MathF.Pow(1f - nz, 3f);
            }
        }
    }

    /// <summary>Průměr kotouče v pixelech.</summary>
    public int Diameter { get; }

    /// <summary>Otočení planety (podíl otáčky, 0–1).</summary>
    public float Rotation { get; private set; }

    /// <summary>Posune otáčení (sekundy, otáčky za sekundu).</summary>
    public void Turn(float dt, float turnsPerSecond) => Rotation = (Rotation + dt * turnsPerSecond) % 1f;

    /// <summary>
    /// Nakreslí kotouč do pole pixelů (Diameter × Diameter, řádky shora dolů).
    /// Mimo kotouč průhledná.
    /// </summary>
    public void Paint(Rgba[] pixels)
    {
        if (pixels.Length < Diameter * Diameter)
        {
            throw new ArgumentException($"Pole pixelů má mít aspoň {Diameter * Diameter} prvků.", nameof(pixels));
        }

        var colors = _surface.Colors;
        var lights = _surface.Lights;
        float shift = Rotation * PlanetSurface.Width;
        int count = Diameter * Diameter;
        for (int i = 0; i < count; i++)
        {
            if (!_inside[i])
            {
                pixels[i] = Rgba.Transparent;
                continue;
            }

            int u = (int)(_lon[i] + shift + PlanetSurface.Width * 2) % PlanetSurface.Width;
            int index = _row[i] * PlanetSurface.Width + u;
            var ground = colors[index];

            // Den plně, terminátor měkce, noc tmavě modře — ale ne černě,
            // ať je tvar planety čitelný i ze stínu.
            float day = Math.Clamp(_light[i] * 1.6f + 0.25f, 0f, 1f);
            var color = Rgba.Lerp(Night, ground, 0.15f + day * 0.85f);

            // Světla města jen na noční straně: na denní je přesvítí slunce.
            float glow = lights[index] * (1f - day);
            if (glow > 0.02f)
            {
                color = Rgba.Lerp(color, CityGlow, Math.Min(1f, glow * 1.4f));
            }

            pixels[i] = Rgba.Lerp(color, _atmosphere, _rim[i] * 0.8f);
        }
    }
}
