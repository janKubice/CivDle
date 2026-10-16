using CivDle.Logic.Primitives;

namespace CivDle.Art;

/// <summary>
/// Společné nástroje malířů spritů (docs/unity/pixel-art.md): stínované
/// plochy, textury materiálů, střechy, okna, dveře a obrys.
///
/// <para><b>Proč:</b> sprity se kreslily plochými barvami — dům byl obdélník,
/// trojúhelník a dvě okna. Každý malíř si stínování (pokud vůbec) dělal po
/// svém. Tady je jeden rukopis: světlo zleva shora, stín vpravo dole, rampy
/// materiálů (<see cref="Materials"/>) místo jedné barvy se ztmavením,
/// spáry a tašky v odstínech téže rampy. Malíř řekne „cihlová zeď, tašková
/// střecha, dvě okna" a vzhled drží pohromadě napříč sto budovami.</para>
///
/// <para>Souřadnice jsou pixely plátna, Y dolů. Všechno je deterministické
/// (textury z polohy, ne z náhody) — stejný sprite vyjde pokaždé stejně.</para>
/// </summary>
public static class PixelBrush
{
    /// <summary>Textura zdi.</summary>
    public enum Texture
    {
        /// <summary>Hladká plocha (jen světlo a stín).</summary>
        Plain,

        /// <summary>Omítka: řídké skvrny o stupeň světlejší a tmavší.</summary>
        Plaster,

        /// <summary>Cihly: vodorovné spáry po 3 px, svislé střídavě posunuté.</summary>
        Brick,

        /// <summary>Kvádry: větší kameny s tmavou spárou.</summary>
        Stone,

        /// <summary>Svislá prkna.</summary>
        Planks,

        /// <summary>Vodorovné trámy (srub).</summary>
        Logs,

        /// <summary>Plechové panely se švy.</summary>
        Panels,
    }

    /// <summary>
    /// Zeď s texturou a světlem zleva shora: levý sloupec světlejší, pravý
    /// tmavší, spodní řádek ve stínu (pata u země).
    /// </summary>
    public static void Wall(this PixelCanvas c, int x, int y, int w, int h, Ramp ramp, Texture texture = Texture.Plain)
    {
        if (w <= 0 || h <= 0)
        {
            return;
        }

        c.PaintRect(x, y, w, h, ramp.Base);
        switch (texture)
        {
            case Texture.Plaster:
                for (int yy = y; yy < y + h; yy++)
                {
                    for (int xx = x; xx < x + w; xx++)
                    {
                        uint n = Noise(xx, yy);
                        if (n % 19 == 0)
                        {
                            c.Paint(xx, yy, ramp.Light);
                        }
                        else if (n % 23 == 0)
                        {
                            c.Paint(xx, yy, ramp.Shadow);
                        }
                    }
                }

                break;

            case Texture.Brick:
                for (int yy = y; yy < y + h; yy++)
                {
                    int row = (yy - y) / 3;
                    bool joint = (yy - y) % 3 == 2;
                    for (int xx = x; xx < x + w; xx++)
                    {
                        bool vertical = ((xx - x) + (row % 2 == 0 ? 0 : 2)) % 4 == 3;
                        if (joint || vertical)
                        {
                            c.Paint(xx, yy, ramp.Shadow);
                        }
                        else if ((xx - x + row) % 4 == 0 && Noise(xx, yy) % 3 == 0)
                        {
                            c.Paint(xx, yy, ramp.Light); // cihla o tón jinak — zeď není tapeta
                        }
                    }
                }

                break;

            case Texture.Stone:
                for (int yy = y; yy < y + h; yy++)
                {
                    int row = (yy - y) / 4;
                    bool joint = (yy - y) % 4 == 3;
                    for (int xx = x; xx < x + w; xx++)
                    {
                        int shift = (int)(Noise(row, 7) % 4);
                        bool vertical = (xx - x + shift) % 6 == 5;
                        if (joint || vertical)
                        {
                            c.Paint(xx, yy, ramp.Shadow);
                        }
                        else if ((yy - y) % 4 == 0)
                        {
                            c.Paint(xx, yy, ramp.Light); // horní hrana kvádru chytá světlo
                        }
                    }
                }

                break;

            case Texture.Planks:
                for (int xx = x; xx < x + w; xx++)
                {
                    if ((xx - x) % 3 == 2)
                    {
                        for (int yy = y; yy < y + h; yy++)
                        {
                            c.Paint(xx, yy, ramp.Shadow);
                        }
                    }
                }

                break;

            case Texture.Logs:
                for (int yy = y; yy < y + h; yy++)
                {
                    int phase = (yy - y) % 3;
                    if (phase == 0)
                    {
                        c.PaintRect(x, yy, w, 1, ramp.Light);
                    }
                    else if (phase == 2)
                    {
                        c.PaintRect(x, yy, w, 1, ramp.Shadow);
                    }
                }

                break;

            case Texture.Panels:
                for (int yy = y; yy < y + h; yy++)
                {
                    for (int xx = x; xx < x + w; xx++)
                    {
                        if ((xx - x) % 5 == 4 || (yy - y) % 6 == 5)
                        {
                            c.Paint(xx, yy, ramp.Shadow);
                        }
                    }
                }

                break;
        }

        // Světlo zleva shora: levá hrana svítí, pravá a pata ve stínu.
        c.PaintRect(x, y, 1, h, ramp.Light);
        if (w > 2)
        {
            c.PaintRect(x + w - 1, y, 1, h, ramp.Shadow);
        }

        c.PaintRect(x, y + h - 1, w, 1, ramp.Shadow);
    }

    /// <summary>
    /// Sedlová střecha (štít čelem): levý svah na světle, pravý ve stínu,
    /// řady tašek, světlý hřeben a tmavá okapová hrana. Pod okap vrhne stín na
    /// zeď (<paramref name="wallBelow"/>), ať střecha nesedí na domě jako víčko.
    /// </summary>
    /// <param name="left">Levý okraj okapu (pixel).</param>
    /// <param name="right">Pravý okraj okapu (pixel, včetně).</param>
    /// <param name="eaveY">Řádek okapu.</param>
    /// <param name="apexY">Řádek hřebene.</param>
    /// <param name="tiles">Kreslit řady tašek (došky a plech je nemají).</param>
    public static void GableRoof(
        this PixelCanvas c, int left, int right, int eaveY, int apexY, Ramp ramp, Ramp? wallBelow = null, bool tiles = true)
    {
        float apexX = (left + right) / 2f;
        float halfWidth = (right - left + 1) / 2f;
        int height = Math.Max(1, eaveY - apexY);
        for (int yy = apexY; yy <= eaveY; yy++)
        {
            float t = (yy - apexY) / (float)height; // 0 u hřebene, 1 u okapu
            float half = Math.Max(0.5f, halfWidth * t);
            int from = (int)MathF.Round(apexX - half);
            int to = (int)MathF.Round(apexX + half) - 1;
            for (int xx = from; xx <= to; xx++)
            {
                bool lit = xx + 0.5f < apexX;
                var color = lit ? ramp.Light : ramp.Base;
                int fromEave = eaveY - yy;
                if (tiles && fromEave % 2 == 1)
                {
                    color = lit ? ramp.Base : ramp.Shadow; // řada tašek
                }

                if (xx == from || xx == to)
                {
                    color = lit ? ramp.Base : ramp.Shadow; // štítová hrana
                }

                c.Paint(xx, yy, color);
            }
        }

        // Hřeben chytá nejvíc světla, okap je nejtmavší.
        c.Paint((int)MathF.Floor(apexX - 0.5f), apexY, ramp.Highlight);
        int eaveFrom = (int)MathF.Round(apexX - halfWidth);
        int eaveTo = (int)MathF.Round(apexX + halfWidth) - 1;
        for (int xx = eaveFrom; xx <= eaveTo; xx++)
        {
            c.Paint(xx, eaveY, ramp.Shadow);
        }

        if (wallBelow is { } wall)
        {
            for (int xx = eaveFrom + 1; xx < eaveTo; xx++)
            {
                if (c.At(xx, eaveY + 1).A > 0)
                {
                    c.Paint(xx, eaveY + 1, wall.Shadow);
                }
            }
        }
    }

    /// <summary>Plochá střecha s atikou: světlá horní hrana, tmavá spodní.</summary>
    public static void FlatRoof(this PixelCanvas c, int x, int y, int w, int h, Ramp ramp)
    {
        c.PaintRect(x, y, w, h, ramp.Base);
        c.PaintRect(x, y, w, 1, ramp.Highlight);
        c.PaintRect(x, y + h - 1, w, 1, ramp.Outline);
    }

    /// <summary>
    /// Okno s rámem, sklem, odleskem a parapetem. Sklo se zapíše přes
    /// <see cref="PixelCanvas.Window"/>, takže v noci svítí přesně ono.
    /// </summary>
    /// <param name="frame">Rampa rámu (obvykle dřevo nebo stín zdi).</param>
    public static void FramedWindow(this PixelCanvas c, int x, int y, int w, int h, Ramp frame)
    {
        if (w < 3 || h < 3)
        {
            c.Window(x, y, w, h, Materials.Glass.Base);
            return;
        }

        c.PaintRect(x, y, w, h, frame.Outline);
        var glass = Materials.Glass;
        c.Window(x + 1, y + 1, w - 2, h - 2, glass.Shadow);
        c.PaintRect(x + 1, y + 1, w - 2, 1, glass.Base);
        c.Paint(x + 1, y + 1, glass.Highlight); // odlesk vlevo nahoře
        if (w >= 5 && h >= 5)
        {
            // Příčle: okno o čtyřech tabulkách se čte jako okno, ne jako díra.
            int midX = x + w / 2;
            int midY = y + h / 2;
            c.PaintRect(midX, y + 1, 1, h - 2, frame.Shadow);
            c.PaintRect(x + 1, midY, w - 2, 1, frame.Shadow);
        }

        c.PaintRect(x, y + h, w, 1, frame.Light); // parapet
    }

    /// <summary>Dveře: tmavý rám, výplň, svislý dělicí pruh a klika.</summary>
    public static void Door(this PixelCanvas c, int x, int y, int w, int h, Ramp ramp)
    {
        c.PaintRect(x, y, w, h, ramp.Outline);
        if (w >= 3 && h >= 3)
        {
            c.PaintRect(x + 1, y + 1, w - 2, h - 1, ramp.Base);
            c.PaintRect(x + 1, y + 1, 1, h - 1, ramp.Light);
            if (w >= 4)
            {
                c.Paint(x + w - 2, y + h / 2 + 1, Materials.Gold.Light); // klika
            }
        }
    }

    /// <summary>Komín: zděný sloupek s tmavou hlavou.</summary>
    public static void Chimney(this PixelCanvas c, int x, int y, int w, int h, Ramp ramp)
    {
        c.PaintRect(x, y, w, h, ramp.Base);
        c.PaintRect(x, y, 1, h, ramp.Light);
        c.PaintRect(x + w - 1, y, 1, h, ramp.Shadow);
        c.PaintRect(x - 1, y, w + 2, 1, ramp.Outline);
    }

    /// <summary>
    /// Stínovaný válec (nádrž, věž, kmen): svislé pruhy od světla vlevo ke
    /// stínu vpravo, odlesk v levé třetině.
    /// </summary>
    public static void Cylinder(this PixelCanvas c, int x, int y, int w, int h, Ramp ramp)
    {
        for (int xx = x; xx < x + w; xx++)
        {
            float t = (xx - x + 0.5f) / w; // 0 vlevo, 1 vpravo
            var color = t < 0.15f ? ramp.Light
                : t < 0.35f ? ramp.Highlight
                : t < 0.65f ? ramp.Base
                : t < 0.88f ? ramp.Shadow
                : ramp.Outline;
            c.PaintRect(xx, y, 1, h, color);
        }
    }

    /// <summary>Kopule: kruh stínovaný podle směru světla zleva shora, s odleskem.</summary>
    public static void Dome(this PixelCanvas c, float cx, float cy, float r, Ramp ramp)
    {
        int minX = (int)MathF.Floor(cx - r), maxX = (int)MathF.Ceiling(cx + r);
        int minY = (int)MathF.Floor(cy - r), maxY = (int)MathF.Ceiling(cy + r);
        for (int yy = minY; yy <= maxY; yy++)
        {
            for (int xx = minX; xx <= maxX; xx++)
            {
                float dx = (xx + 0.5f - cx) / r;
                float dy = (yy + 0.5f - cy) / r;
                float d2 = dx * dx + dy * dy;
                if (d2 > 1f)
                {
                    continue;
                }

                // Světlo zleva shora: skalární součin normály s (−0,6; −0,8).
                float dz = MathF.Sqrt(1f - d2);
                float light = -0.55f * dx - 0.65f * dy + 0.52f * dz;
                var color = light > 0.88f ? ramp.Highlight
                    : light > 0.62f ? ramp.Light
                    : light > 0.18f ? ramp.Base
                    : light > -0.3f ? ramp.Shadow
                    : ramp.Outline;
                c.Paint(xx, yy, color);
            }
        }
    }

    /// <summary>
    /// Selektivní obrys a pata: krajní pixely kresby ztmaví — dole a vpravo
    /// víc (odvrácená strana), nahoře a vlevo méně (strana ke světlu). Spodní
    /// řada nad zemí ztmavne (pata, kontakt se zemí). Barva obrysu je tmavší
    /// odstín výplně, ne černá; srovnání na paletu z ní udělá stupeň rampy.
    /// </summary>
    public static void ShadeRim(this PixelCanvas c, float lit = 0.18f, float shaded = 0.42f)
    {
        var source = new Rgba[c.Width * c.Height];
        for (int yy = 0; yy < c.Height; yy++)
        {
            for (int xx = 0; xx < c.Width; xx++)
            {
                source[yy * c.Width + xx] = c.At(xx, yy);
            }
        }

        bool Empty(int xx, int yy) =>
            xx < 0 || xx >= c.Width || yy < 0 || yy >= c.Height || source[yy * c.Width + xx].A < SolidAlpha;

        for (int yy = 0; yy < c.Height; yy++)
        {
            for (int xx = 0; xx < c.Width; xx++)
            {
                var color = source[yy * c.Width + xx];
                if (color.A < SolidAlpha)
                {
                    continue;
                }

                bool far = Empty(xx + 1, yy) || Empty(xx, yy + 1);
                bool near = Empty(xx - 1, yy) || Empty(xx, yy - 1);
                if (!far && !near)
                {
                    continue;
                }

                float keep = 1f - (far ? shaded : lit);
                c.Paint(xx, yy, new Rgba((int)(color.R * keep), (int)(color.G * keep), (int)(color.B * keep), color.A));
            }
        }
    }

    /// <summary>
    /// Srovná hotovou kresbu na rampy materiálů (<see cref="SpritePalette"/>).
    /// Dělá se až po kreslení — měkké přechody a průhledné vrstvy si malíř
    /// míchá po svém, srovná se jen výsledek.
    /// </summary>
    public static void SnapToSpritePalette(this PixelCanvas c)
    {
        for (int yy = 0; yy < c.Height; yy++)
        {
            for (int xx = 0; xx < c.Width; xx++)
            {
                var color = c.At(xx, yy);
                if (color.A > 0)
                {
                    c.Paint(xx, yy, SpritePalette.Snap(color));
                }
            }
        }
    }

    /// <summary>Od jaké krytí se pixel počítá za tělo kresby (stín a závoj se neobtahují).</summary>
    private const byte SolidAlpha = 200;

    /// <summary>Deterministický šum z polohy (textury nesmí blikat mezi starty).</summary>
    public static uint Noise(int x, int y)
    {
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }
}
