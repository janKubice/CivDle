using CivDle.Logic.Primitives;

namespace CivDle.Art;

/// <summary>
/// Paleta spritů — rampy materiálů (docs/unity/pixel-art.md).
///
/// <para><b>Proč vlastní paleta, ne <see cref="GamePalette"/>:</b> společná
/// paleta má 32 barev a rampy o dvou až pěti stupních (červená jen tři). Na
/// plochou kresbu stačila; stínovaný sprite ale potřebuje u každého materiálu
/// obrys, stín, základ, světlo a odlesk — a když dva sousední stupně padnou
/// při srovnání na tutéž barvu, stínování zmizí. Terén zůstává na
/// <see cref="GamePalette"/> (plynulé přechody, shoda s MonoGame).</para>
///
/// <para><b>Rampy s posunem odstínu:</b> stín není jen tmavší, ale chladnější
/// (k modré a fialové), světlo teplejší (ke žluté). Tak pixel art působí
/// živě — prosté ztmavení dělá kresbu špinavou.</para>
///
/// <para>Rampy jsou pojmenované materiály (<see cref="Materials"/>). Barva
/// z dat (vzhled budovy z JSON, barva zvířete) si najde nejbližší rampu
/// (<see cref="Materials.Nearest"/>) a stínuje se po jejích stupních.</para>
/// </summary>
public static class SpritePalette
{
    private static Rgba[]? _colors;

    /// <summary>Všechny barvy palety (rampy za sebou).</summary>
    public static IReadOnlyList<Rgba> Colors => _colors ??= Build();

    /// <summary>
    /// Nejbližší barva palety. Alfa se nemění (průhlednost je tvar, ne barva).
    /// Vážená vzdálenost jako u <see cref="GamePalette.Snap"/>.
    /// </summary>
    public static Rgba Snap(Rgba color)
    {
        if (color.A == 0)
        {
            return color;
        }

        var colors = Colors;
        int best = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < colors.Count; i++)
        {
            int dr = color.R - colors[i].R;
            int dg = color.G - colors[i].G;
            int db = color.B - colors[i].B;
            int distance = 2 * dr * dr + 4 * dg * dg + 3 * db * db;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        var snapped = colors[best];
        return new Rgba(snapped.R, snapped.G, snapped.B, color.A);
    }

    private static Rgba[] Build()
    {
        var all = new List<Rgba>();
        foreach (var ramp in Materials.All)
        {
            for (int i = 0; i < ramp.Count; i++)
            {
                if (!all.Contains(ramp[i]))
                {
                    all.Add(ramp[i]);
                }
            }
        }

        return all.ToArray();
    }
}

/// <summary>Stupeň rampy materiálu.</summary>
public enum Tone
{
    /// <summary>Nejtmavší — obrys, spáry, hluboký stín.</summary>
    Outline,

    /// <summary>Stinná strana.</summary>
    Shadow,

    /// <summary>Základní barva plochy.</summary>
    Base,

    /// <summary>Osvětlená strana (světlo zleva shora).</summary>
    Light,

    /// <summary>Odlesk — hřeben, hrana, lesk skla.</summary>
    Highlight,
}

/// <summary>
/// Rampa materiálu: odstíny od nejtmavšího po nejsvětlejší. Pět stupňů
/// (<see cref="Tone"/>); kratší rampa vrací pro chybějící stupeň nejbližší.
/// </summary>
public sealed class Ramp
{
    private readonly Rgba[] _shades;

    public Ramp(string name, params Rgba[] shades)
    {
        if (shades.Length < 3)
        {
            throw new ArgumentException("Rampa potřebuje aspoň tři odstíny.", nameof(shades));
        }

        Name = name;
        _shades = shades;
    }

    /// <summary>Jméno materiálu (stylová příručka, testy).</summary>
    public string Name { get; }

    /// <summary>Počet odstínů.</summary>
    public int Count => _shades.Length;

    /// <summary>Odstín podle pořadí (tmavý → světlý), mimo rozsah oříznutý.</summary>
    public Rgba this[int index] => _shades[Math.Clamp(index, 0, _shades.Length - 1)];

    /// <summary>Odstín podle stupně.</summary>
    public Rgba this[Tone tone] => this[IndexOf(tone)];

    public Rgba Outline => this[Tone.Outline];

    public Rgba Shadow => this[Tone.Shadow];

    public Rgba Base => this[Tone.Base];

    public Rgba Light => this[Tone.Light];

    public Rgba Highlight => this[Tone.Highlight];

    /// <summary>
    /// Pořadí odstínu pro stupeň: obrys je nejtmavší, odlesk nejsvětlejší,
    /// základ uprostřed se sklonem ke tmě (šest odstínů → třetí, ne čtvrtý:
    /// světlejší polovina rampy patří světlu a odlesku, ne ploše). Čtyři
    /// odstíny: obrys, stín, základ, světlo = odlesk.
    /// </summary>
    private int IndexOf(Tone tone)
    {
        int last = _shades.Length - 1;
        int middle = _shades.Length == 4 ? 2 : (_shades.Length - 1) / 2;
        return tone switch
        {
            Tone.Outline => 0,
            Tone.Shadow => Math.Max(1, middle - 1),
            Tone.Base => middle,
            Tone.Light => Math.Min(last, middle + 1),
            _ => last,
        };
    }
}

/// <summary>
/// Pojmenované materiály — rampy, ze kterých se kreslí. Stylová příručka
/// (docs/unity/pixel-art.md) říká, co je k čemu.
/// </summary>
public static class Materials
{
    /// <summary>Studená šeď: beton, obrysy, kámen ve stínu.</summary>
    public static readonly Ramp Concrete = new("concrete",
        new Rgba(26, 24, 34), new Rgba(52, 50, 64), new Rgba(86, 84, 100),
        new Rgba(128, 126, 142), new Rgba(176, 174, 188), new Rgba(222, 220, 230));

    /// <summary>
    /// Neutrální šeď: kámen, papír, ikony. Bez ní se světle šedé kresby
    /// srovnávaly na nejbližší barevnou rampu (šedý kosočtverec zfialověl).
    /// </summary>
    public static readonly Ramp Stone = new("stone",
        new Rgba(38, 38, 42), new Rgba(76, 76, 82), new Rgba(116, 116, 122),
        new Rgba(158, 158, 164), new Rgba(200, 200, 204), new Rgba(236, 236, 238));

    /// <summary>Teplý kámen a omítka: zdi chalup, vápenec.</summary>
    public static readonly Ramp Plaster = new("plaster",
        new Rgba(70, 58, 58), new Rgba(112, 96, 88), new Rgba(156, 138, 120),
        new Rgba(196, 180, 154), new Rgba(228, 218, 192));

    /// <summary>Dřevo: trámy, prkna, dveře.</summary>
    public static readonly Ramp Wood = new("wood",
        new Rgba(52, 34, 30), new Rgba(88, 56, 40), new Rgba(128, 86, 54),
        new Rgba(168, 120, 74), new Rgba(208, 162, 106));

    /// <summary>Cihla a terakota.</summary>
    public static readonly Ramp Brick = new("brick",
        new Rgba(72, 30, 32), new Rgba(120, 52, 42), new Rgba(168, 82, 58),
        new Rgba(206, 116, 78), new Rgba(234, 158, 112));

    /// <summary>Pálené tašky — červená střecha.</summary>
    public static readonly Ramp RoofTile = new("roof_tile",
        new Rgba(66, 22, 34), new Rgba(112, 34, 42), new Rgba(160, 52, 50),
        new Rgba(200, 82, 62), new Rgba(234, 124, 88));

    /// <summary>Došky a sláma.</summary>
    public static readonly Ramp Thatch = new("thatch",
        new Rgba(88, 60, 34), new Rgba(134, 94, 44), new Rgba(178, 134, 60),
        new Rgba(214, 176, 88), new Rgba(240, 214, 132));

    /// <summary>Břidlice a modrá: střechy měst, voda v dílech.</summary>
    public static readonly Ramp Slate = new("slate",
        new Rgba(26, 34, 60), new Rgba(40, 58, 92), new Rgba(58, 88, 128),
        new Rgba(84, 126, 166), new Rgba(130, 170, 202));

    /// <summary>Kov a ocel (do modrošeda).</summary>
    public static readonly Ramp Metal = new("metal",
        new Rgba(38, 42, 54), new Rgba(68, 76, 92), new Rgba(106, 116, 132),
        new Rgba(150, 160, 174), new Rgba(198, 206, 216));

    /// <summary>Sklo: okna a skleníky.</summary>
    public static readonly Ramp Glass = new("glass",
        new Rgba(30, 56, 74), new Rgba(52, 96, 118), new Rgba(92, 150, 170),
        new Rgba(152, 202, 214), new Rgba(214, 238, 240));

    /// <summary>Listí a tráva.</summary>
    public static readonly Ramp Foliage = new("foliage",
        new Rgba(20, 42, 38), new Rgba(32, 70, 46), new Rgba(50, 104, 54),
        new Rgba(86, 144, 62), new Rgba(138, 182, 82), new Rgba(188, 212, 118));

    /// <summary>Zlato, světlo, oheň.</summary>
    public static readonly Ramp Gold = new("gold",
        new Rgba(112, 62, 24), new Rgba(178, 110, 34), new Rgba(226, 164, 56),
        new Rgba(246, 210, 104), new Rgba(252, 238, 176));

    /// <summary>Fialová: věda, energie, noc.</summary>
    public static readonly Ramp Arcane = new("arcane",
        new Rgba(42, 28, 64), new Rgba(76, 50, 110), new Rgba(118, 80, 156),
        new Rgba(164, 124, 200), new Rgba(206, 176, 230));

    /// <summary>Písek a pleť.</summary>
    public static readonly Ramp Sand = new("sand",
        new Rgba(118, 86, 62), new Rgba(160, 122, 88), new Rgba(200, 162, 118),
        new Rgba(228, 198, 154), new Rgba(246, 228, 196));

    /// <summary>Zelenomodrá: měď, chemie, moře u břehu.</summary>
    public static readonly Ramp Teal = new("teal",
        new Rgba(20, 50, 52), new Rgba(30, 86, 84), new Rgba(46, 128, 118),
        new Rgba(82, 172, 152), new Rgba(150, 214, 190));

    /// <summary>Sníh a bílá (do modra — čistá bílá vypadá jako díra).</summary>
    public static readonly Ramp Snow = new("snow",
        new Rgba(150, 160, 182), new Rgba(190, 200, 218), new Rgba(222, 230, 242),
        new Rgba(240, 244, 250));

    /// <summary>Všechny materiály (paleta spritů z nich vzniká).</summary>
    public static readonly IReadOnlyList<Ramp> All = new[]
    {
        Concrete, Stone, Plaster, Wood, Brick, RoofTile, Thatch, Slate, Metal, Glass, Foliage, Gold, Arcane, Sand, Teal, Snow,
    };

    /// <summary>
    /// Rampa, jejíž základ je barvě nejblíž — pro barvy z dat (vzhled budovy,
    /// barva zvířete). Porovnává se se všemi stupni a vrátí se rampa
    /// i stupeň, na kterém barva leží, ať se dá stínovat od něj.
    /// </summary>
    public static Ramp Nearest(Rgba color) => Nearest(color, out _);

    /// <inheritdoc cref="Nearest(Rgba)"/>
    public static Ramp Nearest(Rgba color, out int index)
    {
        Ramp best = Concrete;
        index = 2;
        int bestDistance = int.MaxValue;
        foreach (var ramp in All)
        {
            for (int i = 0; i < ramp.Count; i++)
            {
                var c = ramp[i];
                int dr = color.R - c.R;
                int dg = color.G - c.G;
                int db = color.B - c.B;
                int distance = 2 * dr * dr + 4 * dg * dg + 3 * db * db;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = ramp;
                    index = i;
                }
            }
        }

        return best;
    }
}
