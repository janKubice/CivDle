using CivDle.Logic.Primitives;

namespace CivDle.Art;

/// <summary>
/// Maličké kreslicí plátno pro procedurální sprity — dokud nejsou skutečné assety,
/// generují se ikonky a objekty přímo v kódu (kód = jak). Alfa se míchá, takže
/// tvary jdou vrstvit. <see cref="ToImage"/> vyrobí hotový <see cref="SpriteImage"/>.
///
/// <para>Přeneseno z MonoGame verze beze změny algoritmů (jen typy barev);
/// výsledek je bit po bitu stejný — hlídá to test shody spritů.</para>
/// </summary>
public sealed class PixelCanvas
{
    private readonly Rgba[] _pixels;

    public PixelCanvas(int width, int height)
    {
        Width = width;
        Height = height;
        _pixels = new Rgba[width * height];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>
    /// Automatické stínování ploch (F4b, docs/unity/pixel-art.md).
    ///
    /// <para><b>Proč:</b> stovky starších malířů kreslí plochými barvami
    /// (<see cref="FillRect"/>, <see cref="FillCircle"/>, <see cref="FillTriangle"/>).
    /// Se zapnutým stínováním dostane plná plocha světlo zleva shora ze
    /// sousedních stupňů své rampy (<see cref="Materials.Nearest(Rgba, out int)"/>):
    /// obdélník světlou horní a levou hranu a stinnou pravou a spodní, kruh
    /// stínování koule, trojúhelník (střecha) světlý levý a stinný pravý svah.
    /// Jedním zásahem se tak celá knihovna posune k jednomu rukopisu; ručně
    /// překreslené sprity používají <see cref="PixelBrush"/> a <see cref="Paint"/>,
    /// na které se stínování nevztahuje.</para>
    ///
    /// <para>Jen neprůhledné barvy a plochy od 3 px — závoje, stíny a čárky
    /// zůstávají, jak je malíř nakreslil.</para>
    /// </summary>
    public bool AutoShade { get; set; }

    /// <summary>
    /// Je kresba <b>plochá</b>, tedy leží na zemi místo aby z ní trčela?
    ///
    /// <para><b>K čemu to je:</b> v zimě se na sprity sype sníh — na horní
    /// třetinu siluety. U domu to obkreslí střechu a vypadá to přesně tak, jak
    /// má. U pole, které vyplňuje celé plátno, z toho ale byla <b>bílá deska</b>
    /// přes horní třetinu lánu: pole nemá střechu, na kterou by se sníh
    /// chytil, a zasněžená zem se stejně kreslí už v terénu.</para>
    ///
    /// <para>Pozná se to bez dat a bez seznamu výjimek: u kresby se najde
    /// nejvyšší neprázdný řádek a zjistí se, kolik ho je. Sedlová střecha má
    /// nahoře hřeben o pár pixelech, plochá střecha skladu většinu šířky, pole
    /// úplně všechno. Prahem projde jen to poslední.</para>
    /// </summary>
    public bool IsFlat
    {
        get
        {
            for (int y = 0; y < Height; y++)
            {
                int covered = 0;
                for (int x = 0; x < Width; x++)
                {
                    if (_pixels[y * Width + x].A > 128)
                    {
                        covered++;
                    }
                }

                if (covered > 0)
                {
                    // Ostrý práh: i plochá střecha skladu má kolem sebe kus
                    // prázdna, pole nemá nic.
                    return covered >= Width - 1;
                }
            }

            return false; // prázdné plátno; sníh nemá na co padat
        }
    }

    /// <summary>
    /// Okna, která sprite kreslí — v jeho vlastních souřadnicích.
    ///
    /// <para><b>Proč to musí být zaznamenané a ne uhodnuté:</b> v noci se okna
    /// rozsvěcí. Dokud se polohy losovaly z hashe, svítilo to kdekoli uvnitř
    /// obdélníku budovy — tedy i uprostřed střechy nebo ve zdi vedle skutečného
    /// okna. Na hotovém spritu je to okamžitě vidět a kazí to jinak pěknou
    /// scénu. Barvu skla přitom nelze poznat automaticky: každý malíř si míchá
    /// vlastní odstín.</para>
    /// </summary>
    public IReadOnlyList<RectI> Windows => _windows;

    private readonly List<RectI> _windows = new();

    /// <summary>
    /// Nakreslí okno a zapamatuje si, kde je. Malíř tím zároveň řekne, co se
    /// má v noci rozsvítit — a nemusí to nikde opisovat podruhé.
    /// </summary>
    public void Window(int x, int y, int w, int h, Rgba glass)
    {
        FlatRect(x, y, w, h, glass);
        if (AutoShade && w >= 2 && h >= 2)
        {
            Paint(x, y, Shifted(glass, 1)); // odlesk nebe v levém horním rohu
        }

        _windows.Add(new RectI(x, y, w, h));
    }

    /// <summary>
    /// Barva pixelu. Mimo plátno vrací průhlednou — čtení za okrajem je
    /// u testů běžné a výjimka by je nutila hlídat meze místo kresby.
    /// </summary>
    public Rgba At(int x, int y) =>
        x < 0 || x >= Width || y < 0 || y >= Height
            ? Rgba.Transparent
            : _pixels[y * Width + x];

    /// <summary>Nakreslí pixel s alfa blendingem přes stávající obsah.</summary>
    public void Blend(int x, int y, Rgba color)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height || color.A == 0)
        {
            return;
        }

        int i = y * Width + x;
        if (color.A == 255)
        {
            _pixels[i] = color;
            return;
        }

        float a = color.A / 255f;
        var dst = _pixels[i];
        float inv = 1f - a;
        _pixels[i] = new Rgba(
            (int)(color.R * a + dst.R * inv),
            (int)(color.G * a + dst.G * inv),
            (int)(color.B * a + dst.B * inv),
            (int)(color.A + dst.A * inv));
    }

    /// <summary>
    /// Zapíše pixel <b>bez míchání</b> s tím, co pod ním je.
    ///
    /// <para>Na co to je: <see cref="Blend"/> počítá s tím, že pod pixelem
    /// něco leží. Nad prázdnem je ale podklad průhledná černá, takže
    /// průsvitná barva se namíchá s <em>černou</em> — křídlo vážky o krytí
    /// 0,5 se uloží s poloviční jasností a pak se ještě jednou prosvítí při
    /// kreslení na mapu. Výsledkem je šedá šmouha místo průsvitného křídla.</para>
    ///
    /// <para>Pro průsvitné <b>světlé</b> kresby na prázdném plátně (křídla,
    /// vodní tříšť, chapadla) je tedy správně zapsat barvu tak, jak je,
    /// a nechat míchání až na kreslení scény. Stín je opačný případ — ten je
    /// černý a přes <see cref="Blend"/> vyjde správně.</para>
    /// </summary>
    public void Paint(int x, int y, Rgba color)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
        {
            return;
        }

        _pixels[y * Width + x] = color;
    }

    /// <summary>Obdélník zapsaný přes <see cref="Paint"/> — bez míchání s podkladem.</summary>
    public void PaintRect(int x, int y, int w, int h, Rgba color)
    {
        for (int yy = y; yy < y + h; yy++)
        {
            for (int xx = x; xx < x + w; xx++)
            {
                Paint(xx, yy, color);
            }
        }
    }

    public void FillRect(int x, int y, int w, int h, Rgba color)
    {
        FlatRect(x, y, w, h, color);
        if (!AutoShade || color.A != 255 || w < 3 || h < 3)
        {
            return;
        }

        // Světlo zleva shora: horní a levá hrana o stupeň světlejší, pravá
        // a spodní o stupeň tmavší.
        var light = Shifted(color, 1);
        var shadow = Shifted(color, -1);
        PaintRect(x, y, w, 1, light);
        PaintRect(x, y, 1, h, light);
        PaintRect(x + w - 1, y + 1, 1, h - 1, shadow);
        PaintRect(x + 1, y + h - 1, w - 1, 1, shadow);
    }

    /// <summary>Obdélník jednou barvou, bez stínování (okna, výplně).</summary>
    private void FlatRect(int x, int y, int w, int h, Rgba color)
    {
        for (int yy = y; yy < y + h; yy++)
        {
            for (int xx = x; xx < x + w; xx++)
            {
                Blend(xx, yy, color);
            }
        }
    }

    /// <summary>
    /// Barva posunutá o <paramref name="steps"/> stupňů po své rampě
    /// (kladně ke světlu, záporně ke stínu).
    /// </summary>
    private static Rgba Shifted(Rgba color, int steps)
    {
        var ramp = Materials.Nearest(color, out int index);
        var shifted = ramp[index + steps];
        return new Rgba(shifted.R, shifted.G, shifted.B, color.A);
    }

    /// <summary>Vyplněný kruh se středem (cx, cy) a poloměrem r.</summary>
    public void FillCircle(float cx, float cy, float r, Rgba color)
    {
        bool shaded = AutoShade && color.A == 255 && r >= 2.5f;
        Rgba highlight = default, light = default, shadow = default, deep = default;
        if (shaded)
        {
            highlight = Shifted(color, 2);
            light = Shifted(color, 1);
            shadow = Shifted(color, -1);
            deep = Shifted(color, -2);
        }

        int minX = (int)MathF.Floor(cx - r), maxX = (int)MathF.Ceiling(cx + r);
        int minY = (int)MathF.Floor(cy - r), maxY = (int)MathF.Ceiling(cy + r);
        float r2 = r * r;
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                if (dx * dx + dy * dy > r2)
                {
                    continue;
                }

                if (!shaded)
                {
                    Blend(x, y, color);
                    continue;
                }

                // Koule ve světle zleva shora (jako PixelBrush.Dome).
                float nx = dx / r, ny = dy / r;
                float nz = MathF.Sqrt(Math.Max(0f, 1f - nx * nx - ny * ny));
                float lit = -0.55f * nx - 0.65f * ny + 0.52f * nz;
                Paint(x, y, lit > 0.9f ? highlight : lit > 0.62f ? light : lit > 0.18f ? color : lit > -0.3f ? shadow : deep);
            }
        }
    }

    /// <summary>Rovnoramenný trojúhelník (např. střecha) mezi vrcholem a základnou.</summary>
    public void FillTriangle(float ax, float ay, float bx, float by, float cx, float cy, Rgba color)
    {
        // Střecha a jiné trojúhelníky: světlá strana vlevo od nejvyššího
        // vrcholu, stinná vpravo, spodní řada (okap) ve stínu.
        float apexX = ay <= by && ay <= cy ? ax : by <= cy ? bx : cx;
        float area = MathF.Abs((bx - ax) * (cy - ay) - (cx - ax) * (by - ay)) * 0.5f;
        bool shaded = AutoShade && color.A == 255 && area >= 12f;
        var light = shaded ? Shifted(color, 1) : color;
        var shadow = shaded ? Shifted(color, -1) : color;
        int bottom = (int)MathF.Ceiling(Math.Max(ay, Math.Max(by, cy))) - 1;

        int minX = (int)MathF.Floor(Math.Min(ax, Math.Min(bx, cx)));
        int maxX = (int)MathF.Ceiling(Math.Max(ax, Math.Max(bx, cx)));
        int minY = (int)MathF.Floor(Math.Min(ay, Math.Min(by, cy)));
        int maxY = (int)MathF.Ceiling(Math.Max(ay, Math.Max(by, cy)));
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                if (SameSide(px, py, ax, ay, bx, by, cx, cy)
                    && SameSide(px, py, bx, by, cx, cy, ax, ay)
                    && SameSide(px, py, cx, cy, ax, ay, bx, by))
                {
                    if (!shaded)
                    {
                        Blend(x, y, color);
                    }
                    else
                    {
                        Paint(x, y, y >= bottom ? shadow : px < apexX ? light : color);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Obtáhne siluetu: krajní pixely kresby ztmaví.
    ///
    /// <para><b>Proč to obrázek potřebuje:</b> budova ležela na terénu bez
    /// hranice. Střecha o podobném jasu jako tráva pod ní splynula a z bloku
    /// domů byla skvrna — oko nemělo za co chytit tvar. Tmavší okraj je
    /// nejstarší trik pixel artu a dělá přesně tohle: odlepí objekt od pozadí,
    /// ať je pozadí jakékoli.</para>
    ///
    /// <para>Ztmavuje se <b>uvnitř</b> siluety, nepřidává se prstenec ven —
    /// obrázek tím nemění velikost ani se nemusí kreslit vícekrát. A dělá se
    /// to při stavbě spritu, takže za běhu nestojí nic; obtahování čtyřmi
    /// kresbami navíc by v husté zástavbě bylo cítit.</para>
    ///
    /// <para>Za okrajem plátna se počítá prázdno, takže lem dostane i kresba,
    /// která plátno vyplní celé — dvě takové budovy vedle sebe by jinak
    /// splynuly v jednu.</para>
    /// </summary>
    /// <param name="strength">Jak moc lem ztmavne (0 = nic, 1 = do černa).</param>
    public void Outline(float strength)
    {
        var source = (Rgba[])_pixels.Clone();
        float keep = 1f - Math.Clamp(strength, 0f, 1f);

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;

                // Průsvitné pixely se neobtahují. Stín pod stromem je taky
                // kresba — obtáhnout ho by znamenalo tmavý prstenec kolem
                // stínu, tedy přesně ten „nálepkový" dojem, proti kterému
                // obrys je.
                if (source[i].A < Solid || !IsOnRim(source, x, y))
                {
                    continue;
                }

                var c = _pixels[i];
                _pixels[i] = new Rgba((int)(c.R * keep), (int)(c.G * keep), (int)(c.B * keep), c.A);
            }
        }
    }

    /// <summary>
    /// Objem pro drobné kresby (zvěř): horní hrana siluety o stupeň světlejší,
    /// spodní a pravá tmavší — světlo zleva shora jako u budov.
    ///
    /// <para>Proč: zvířata se kreslí plnými barvami srsti a na pár pixelech
    /// z nich byly ploché obdélníky („nálepky"). Plný obrys by malé tělo
    /// skoro celé ztmavil, tohle dá tvar a nesebere barvu.</para>
    /// </summary>
    public void ShadeVolume()
    {
        var source = (Rgba[])_pixels.Clone();
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int i = y * Width + x;
                if (source[i].A < Solid)
                {
                    continue;
                }

                bool topOpen = y == 0 || source[i - Width].A < Solid;
                bool bottomOpen = y == Height - 1 || source[i + Width].A < Solid;
                bool rightOpen = x == Width - 1 || source[i + 1].A < Solid;
                float factor = topOpen ? 1.22f : bottomOpen ? 0.68f : rightOpen ? 0.84f : 1f;
                if (factor == 1f)
                {
                    continue;
                }

                var c = source[i];
                _pixels[i] = new Rgba(
                    Math.Min(255, (int)(c.R * factor + (factor > 1f ? 8 : 0))),
                    Math.Min(255, (int)(c.G * factor + (factor > 1f ? 8 : 0))),
                    Math.Min(255, (int)(c.B * factor + (factor > 1f ? 8 : 0))),
                    c.A);
            }
        }
    }

    /// <summary>
    /// Dokončení ikony rozhraní: tmavý obrys kolem siluety (vně kresby, ne přes
    /// ni) a jemný stín o pixel dolů a doprava. Ploché ikony bez obrysu se na
    /// tmavém i světlém panelu rozpíjely; obrys dá tvar čitelný na čemkoli
    /// a stín je „zvedne" nad tlačítko.
    /// </summary>
    /// <param name="ink">Barva obrysu (tmavá modrošedá - ladí s panely).</param>
    public void FinishIcon(Rgba ink)
    {
        var source = (Rgba[])_pixels.Clone();
        var shadow = new Rgba((int)ink.R, ink.G, ink.B, 110);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (source[y * Width + x].A >= Solid)
                {
                    continue;
                }

                bool rim = false, below = false;
                for (int dy = -1; dy <= 1 && !rim; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if ((dx != 0 || dy != 0) && !IsEmpty(source, x + dx, y + dy))
                        {
                            rim = true;
                            break;
                        }
                    }
                }

                // Stín: pixel, nad kterým (o jeden vlevo a nahoru, za obrysem) leží kresba.
                below = !IsEmpty(source, x - 2, y - 2) || !IsEmpty(source, x - 1, y - 2) || !IsEmpty(source, x - 2, y - 1);
                if (rim)
                {
                    _pixels[y * Width + x] = ink;
                }
                else if (below)
                {
                    _pixels[y * Width + x] = shadow;
                }
            }
        }
    }

    /// <summary>Od jaké krytí se pixel počítá za tělo kresby, ne za stín či závoj.</summary>
    private const byte Solid = 200;

    /// <summary>Sousedí pixel s prázdnem, s průsvitem, nebo s okrajem plátna?</summary>
    private bool IsOnRim(Rgba[] source, int x, int y) =>
        IsEmpty(source, x - 1, y) || IsEmpty(source, x + 1, y)
        || IsEmpty(source, x, y - 1) || IsEmpty(source, x, y + 1);

    private bool IsEmpty(Rgba[] source, int x, int y) =>
        x < 0 || x >= Width || y < 0 || y >= Height || source[y * Width + x].A < Solid;

    /// <summary>
    /// Hotový obrázek: kopie pixelů, okna a příznak „leží na zemi". Plátno
    /// se dá kreslit dál, obrázek se tím nezmění.
    /// </summary>
    public SpriteImage ToImage() =>
        new(Width, Height, (Rgba[])_pixels.Clone(), _windows.ToArray(), IsFlat);

    /// <summary>
    /// Srovná hotovou kresbu na společnou paletu hry (<see cref="GamePalette"/>).
    ///
    /// <para>Dělá se to až <b>po</b> kreslení, ne během něj: sprity si můžou
    /// dál míchat barvy a stínovat průhledností, jak potřebují, a teprve
    /// výsledek se srovná. Kdyby se snapovalo při každém <see cref="Blend"/>,
    /// každá poloprůhledná vrstva by kresbu posunula o kus jinam a měkké
    /// přechody by se rozpadly.</para>
    /// </summary>
    public void SnapToPalette()
    {
        for (int i = 0; i < _pixels.Length; i++)
        {
            _pixels[i] = GamePalette.Snap(_pixels[i]);
        }
    }

    private static bool SameSide(float px, float py, float ax, float ay, float bx, float by, float refx, float refy)
    {
        float cross1 = (bx - ax) * (py - ay) - (by - ay) * (px - ax);
        float cross2 = (bx - ax) * (refy - ay) - (by - ay) * (refx - ax);
        return cross1 * cross2 >= 0;
    }
}
