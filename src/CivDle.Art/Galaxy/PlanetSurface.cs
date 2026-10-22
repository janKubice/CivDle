using CivDle.Core.Content;
using CivDle.Core.World;
using CivDle.Logic.Primitives;

namespace CivDle.Art.Galaxy;

/// <summary>
/// Povrch planety jako mapa v zeměpisných souřadnicích (svety-design.md 5.4;
/// převod MonoGame <c>PlanetSurface</c>): <b>planeta je doopravdy tvoje
/// mapa</b> — biomy z generátoru světa se jednou upečou do malé mapy a ta se
/// pak promítá na kouli (<see cref="PlanetDiskPainter"/>). K tomu mapa
/// nočních světel (kde žije město).
///
/// <para>Čistá data (pole barev), žádná grafická karta — upéct se dá
/// v testu a bez okna. Peče se jednou na svět a otevření mapy galaxie.</para>
/// </summary>
public sealed class PlanetSurface
{
    /// <summary>Šířka mapy (délka); výška je poloviční (šířka).</summary>
    public const int Width = 128;

    /// <summary>Výška mapy.</summary>
    public const int Height = 64;

    /// <summary>Kolik dlaždic světa připadá na jeden pixel mapy.</summary>
    public const int TilesPerPixel = 10;

    private PlanetSurface(Rgba[] colors, float[] lights)
    {
        Colors = colors;
        Lights = lights;
    }

    /// <summary>Barvy povrchu, řádek po řádku (Width × Height).</summary>
    public Rgba[] Colors { get; }

    /// <summary>Jas nočních světel 0–1 (Width × Height).</summary>
    public float[] Lights { get; }

    /// <summary>
    /// Povrch z terénu světa: kolem místa, kde stojí město, se čtou biomy
    /// a jejich barvy z dat. Póly dostanou čepičky, když je planeta má.
    /// </summary>
    /// <param name="content">Obsah světa (barvy biomů).</param>
    /// <param name="terrain">Terén světa.</param>
    /// <param name="look">Vzhled planety z dat.</param>
    /// <param name="centerX">Kam se dívá střed mapy (město).</param>
    /// <param name="centerY">Kam se dívá střed mapy (město).</param>
    /// <param name="population">Kolik lidí žije ve městě (velikost záře na noční straně).</param>
    public static PlanetSurface FromTerrain(
        GameContent content, ITerrain terrain, PlanetLook look, int centerX, int centerY, double population)
    {
        var colors = new Rgba[Width * Height];
        for (int v = 0; v < Height; v++)
        {
            for (int u = 0; u < Width; u++)
            {
                int x = centerX + (u - Width / 2) * TilesPerPixel;
                int y = centerY + (v - Height / 2) * TilesPerPixel;
                var biome = content.Biomes[terrain.BiomeAt(x, y)];
                colors[v * Width + u] = Caps(new Rgba(biome.MapColor.R, biome.MapColor.G, biome.MapColor.B), look, v);
            }
        }

        return new PlanetSurface(colors, CityLights(population));
    }

    /// <summary>
    /// Povrch planety, kterou hráč ještě nezaložil: z barev v datech —
    /// pásy plynného obra, nebo pevniny a moře z jednoduchého šumu.
    /// </summary>
    public static PlanetSurface FromLook(PlanetLook look, long seed)
    {
        var surface = new Rgba(look.Surface.R, look.Surface.G, look.Surface.B);
        var accent = new Rgba(look.Accent.R, look.Accent.G, look.Accent.B);
        var colors = new Rgba[Width * Height];
        for (int v = 0; v < Height; v++)
        {
            for (int u = 0; u < Width; u++)
            {
                Rgba color;
                if (look.Bands)
                {
                    // Pásy se lehce vlní — rovné pruhy vypadají jako vlajka, ne jako obr.
                    double wave = Math.Sin(u * 0.15 + seed % 7) * 1.5;
                    color = ((int)((v + wave) / 5) % 2 == 0) ? surface : accent;
                    color = Rgba.Lerp(color, Rgba.White, (float)(Noise(u, v, seed) * 0.12));
                }
                else
                {
                    double n = Noise(u / 2, v, seed) * 0.6 + Noise(u / 5, v / 3, seed + 11) * 0.4;
                    color = n > 0.52 ? surface : accent;
                }

                colors[v * Width + u] = Caps(color, look, v);
            }
        }

        return new PlanetSurface(colors, new float[Width * Height]);
    }

    /// <summary>Záře města: kolem středu mapy, širší s každým řádem obyvatel.</summary>
    private static float[] CityLights(double population)
    {
        var lights = new float[Width * Height];
        if (population < 1)
        {
            return lights;
        }

        double radius = 1.5 + Math.Log10(population + 1) * 1.6; // vesnice pár pixelů, megapole půl kontinentu
        for (int v = 0; v < Height; v++)
        {
            for (int u = 0; u < Width; u++)
            {
                double du = u - Width / 2;
                double dv = (v - Height / 2) * 1.6;
                double d = Math.Sqrt(du * du + dv * dv);
                if (d > radius)
                {
                    continue;
                }

                // Zrnitá, ne hladká: město jsou tečky světel, ne skvrna.
                double grain = Noise(u, v, 77) > 0.35 ? 1 : 0.3;
                lights[v * Width + u] = (float)((1 - d / radius) * grain);
            }
        }

        return lights;
    }

    private static Rgba Caps(Rgba color, PlanetLook look, int v)
    {
        if (!look.IceCaps)
        {
            return color;
        }

        int edge = Math.Min(v, Height - 1 - v);
        return edge < 6 ? Rgba.Lerp(color, Rgba.White, 0.85f) : color;
    }

    /// <summary>Hodnotový šum 0–1 z hashe — deterministický, bez knihovny.</summary>
    private static double Noise(int u, int v, long seed)
    {
        ulong h = (ulong)(u * 73856093) ^ (ulong)(v * 19349663) ^ (ulong)seed * 83492791UL;
        h ^= h >> 13;
        h *= 0x5bd1e995UL;
        h ^= h >> 15;
        return (h % 1000) / 1000.0;
    }
}
