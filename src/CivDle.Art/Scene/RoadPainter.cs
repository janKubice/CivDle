using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Silnice — převod MonoGame <c>RoadRenderer</c> bez enginu. Každá dlaždice
/// má středový polštářek a ramena k sousedním silnicím či budovám, takže síť
/// vypadá jako spojité pěšiny, ne šachovnice.
///
/// <para>Silnice se kreslí <b>třemi vrstvami</b>: obrubník (tmavý lem),
/// vozovka a světlejší střed — tentýž trik, kterým se v pixel artu kreslí
/// cokoli oblého. Křižovatky mají vlastní značku (ošlapaný kříž).</para>
///
/// <para><b>Povrch se mění s érou</b> (<see cref="RoadSurface"/> z dat):
/// hliněná cesta má dvě vyjeté koleje, dlážděná nepravidelný kámen (hash
/// dlaždice, takže se mezi snímky nehýbe), asfalt hladký povrch a vodorovné
/// značení. Most je dřevěná lávka v každé éře.</para>
///
/// <para>Rozdíl proti MonoGame: kreslí se po čtverci dlaždic (chunk), ne
/// přes seznam silnic ve výřezu. Kresba vozovky nepřesahuje dlaždici, takže
/// na pořadí nezáleží. Přesahuje jen ošlapaná krajnice (měkká skvrna pod
/// cestou) — ta se kreslí celá před vozovkou.</para>
/// </summary>
public sealed class RoadPainter
{
    private const int TileSize = 16;
    private const int Pad = 5;       // odsazení středového polštářku
    private const int Thickness = 6; // šířka pěšiny

    /// <summary>
    /// Od téhle éry se kreslí vodorovné značení, když data povrchy nemají.
    /// S povrchy rozhoduje druh: značení patří k asfaltu, ne k roku.
    /// </summary>
    public const int MarkingsEra = 4;

    /// <summary>Pod tímhle přiblížením (× detail) se kreslí jen holá vozovka bez detailů.</summary>
    public const float DetailZoom = 0.8f;

    /// <summary>
    /// Pod tímhle přiblížením se ze silnic stane <b>kresba sítě</b>: každá
    /// dlaždice se vyplní celá. Šestipixelový polštářek má z výšky pod pixel
    /// a síť by se rozpadla na tečky — přitom právě ona drží tvar města.
    /// </summary>
    public const float NetworkZoom = WorldLod.AggregateZoom;

    private static readonly Rgba BridgeDeck = new(122, 88, 56);
    private static readonly Rgba BridgeSurface = new(168, 132, 92);
    private static readonly Rgba MarkingPaint = new(238, 232, 210);

    private readonly GameContent _content;

    public RoadPainter(GameContent content) => _content = content;

    /// <summary>Kreslí se při tomhle přiblížení obrubník, povrch a značení?</summary>
    public static bool IsDetailed(float zoom) => zoom >= DetailLevel.Scale(DetailZoom);

    /// <summary>Barva silnice z výšky: světlejší barva sítě z dat.</summary>
    public Rgba NetworkColor => Shade(_content.Gameplay.Roads.MapColor.ToRgba(), 1.35f) * 0.85f;

    /// <summary>
    /// Barva silnic z výšky podle povrchu éry (hlína, dlažba, asfalt), lehce
    /// zesvětlená a průsvitná. Světle béžová barva mapy dělala nad velkoměstem
    /// z asfaltových ulic ostře zářící mřížku.
    /// </summary>
    public Rgba NetworkColorFor(Simulation simulation)
    {
        var roads = _content.Gameplay.Roads;
        var surface = (roads.SurfaceForEra(simulation.CurrentEraIndex)?.Color ?? roads.MapColor).ToRgba();
        return Shade(surface, 1.12f) * 0.8f;
    }

    /// <summary>
    /// Silnice ve čtverci dlaždic (<paramref name="tiles"/>² od
    /// <paramref name="minTileX"/>, <paramref name="minTileY"/>) — hráčovy
    /// i cizích měst, kreslí se týmž kódem.
    /// </summary>
    public void Paint(Simulation simulation, int minTileX, int minTileY, int tiles, bool detailed, IQuadSink sink)
    {
        var roads = _content.Gameplay.Roads;
        var surfaceDef = roads.SurfaceForEra(simulation.CurrentEraIndex);
        var kind = surfaceDef?.Kind ?? RoadSurfaceKind.Paved;
        var roadColor = (surfaceDef?.Color ?? roads.MapColor).ToRgba();
        var curb = Shade(roadColor, 0.74f);   // obrubník: tmavší lem po stranách (jemný — ostrá linka řezala do oka)
        var shoulder = Rgba.Lerp(Shade(roadColor, 0.92f), TrodEarth, 0.5f) * ShoulderAlpha;
        var crown = Shade(roadColor, 1.22f);  // vyjetý střed vozovky

        // Značení patří k asfaltu. Bez povrchů v datech zůstává původní pravidlo
        // podle éry, aby hra s neúplným obsahem vypadala jako dřív, ne hůř.
        bool markings = detailed && (surfaceDef is null
            ? simulation.CurrentEraIndex >= MarkingsEra
            : kind == RoadSurfaceKind.Paved);

        // Ošlapaná krajnice: měkká skvrna pod každou dlaždicí cesty, kreslená
        // celá napřed, ať žádná nepřekryje vozovku. Cesta pak do trávy přechází
        // ušlapanou zemí, ne ostrou hranou.
        if (detailed)
        {
            for (int tileY = minTileY; tileY < minTileY + tiles; tileY++)
            {
                for (int tileX = minTileX; tileX < minTileX + tiles; tileX++)
                {
                    if (simulation.HasRoadAt(tileX, tileY) && !simulation.IsBridge(tileX, tileY))
                    {
                        PaintShoulder(tileX, tileY, shoulder, sink);
                    }
                }
            }
        }

        for (int tileY = minTileY; tileY < minTileY + tiles; tileY++)
        {
            for (int tileX = minTileX; tileX < minTileX + tiles; tileX++)
            {
                if (!simulation.HasRoadAt(tileX, tileY))
                {
                    continue;
                }

                PaintTile(simulation, tileX, tileY, detailed, markings, kind, roadColor, curb, crown, sink);
            }
        }
    }

    /// <summary>Průměr skvrny ošlapané krajnice (pixely světa).</summary>
    private const float ShoulderSize = 32f;

    /// <summary>
    /// Krytí středu krajnice. Kruh má široký měkký náběh (<see cref="FxImages.LightId"/>),
    /// takže u okraje vozovky drží asi 0,4 a ke kraji dlaždice plynule mizí —
    /// cesta je lemovaná ušlapanou hlínou, tráva o kus dál zůstane trávou.
    /// Skvrna mlhy (ubývá s druhou mocninou) byla vidět jen v měření, ne okem.
    /// </summary>
    private const float ShoulderAlpha = 0.42f;

    /// <summary>Barva ušlapané hlíny, do které se krajnice táhne (ať není jen tmavší vozovkou).</summary>
    private static readonly Rgba TrodEarth = new(118, 102, 78);

    /// <summary>Ošlapaná zem kolem jedné dlaždice cesty (přesahuje do sousedních).</summary>
    private static void PaintShoulder(int tileX, int tileY, Rgba color, IQuadSink sink)
    {
        float centerX = tileX * TileSize + TileSize * 0.5f;
        float centerY = tileY * TileSize + TileSize * 0.5f;
        sink.Sprite(FxImages.LightId, centerX - ShoulderSize * 0.5f, centerY - ShoulderSize * 0.5f, ShoulderSize, ShoulderSize, color);
    }

    /// <summary>
    /// Silnice z výšky: plná dlaždice ve světlé barvě (<see cref="NetworkColor"/>)
    /// — mapa sítě, ne vozovka. Žádné dotazy na sousedy.
    /// </summary>
    public static void PaintNetworkTile(int tileX, int tileY, Rgba color, IQuadSink sink) =>
        sink.Fill(new RectI(tileX * TileSize, tileY * TileSize, TileSize, TileSize), color);

    /// <summary>
    /// Je to křižovatka? Tedy napojení ve <b>třech a víc</b> směrech, nebo
    /// zatáčka. Rovný úsek a slepý konec ne — u těch by značka jen šuměla.
    /// </summary>
    public static bool IsCrossing(bool east, bool west, bool south, bool north)
    {
        int count = (east ? 1 : 0) + (west ? 1 : 0) + (south ? 1 : 0) + (north ? 1 : 0);
        if (count >= 3)
        {
            return true;
        }

        // Zatáčka: dvě ramena, ale ne proti sobě.
        return count == 2 && !(east && west) && !(south && north);
    }

    private void PaintTile(
        Simulation simulation, int tileX, int tileY, bool detailed, bool markings,
        RoadSurfaceKind kind, Rgba roadColor, Rgba curb, Rgba crown, IQuadSink sink)
    {
        int x = tileX * TileSize;
        int y = tileY * TileSize;
        var surface = roadColor;
        var edge = curb;
        var middle = crown;
        bool bridge = simulation.IsBridge(tileX, tileY);
        if (bridge)
        {
            // Podklad mostu přes celou dlaždici, ať je nad vodou čitelný.
            sink.Fill(new RectI(x, y, TileSize, TileSize), BridgeDeck);
            surface = BridgeSurface;
            edge = Shade(surface, 0.66f);
            middle = Shade(surface, 1.18f);
        }

        bool east = Connects(simulation, tileX + 1, tileY);
        bool west = Connects(simulation, tileX - 1, tileY);
        bool south = Connects(simulation, tileX, tileY + 1);
        bool north = Connects(simulation, tileX, tileY - 1);

        // Oblouk ve vnitřním rohu jen mezi dvěma cestami: rameno k domu je
        // příjezd, ne zatáčka — s obloukem u každého domu by ulice byla vroubkovaná.
        var fillets = new RoadCorners(
            simulation.HasRoadAt(tileX + 1, tileY), simulation.HasRoadAt(tileX - 1, tileY),
            simulation.HasRoadAt(tileX, tileY + 1), simulation.HasRoadAt(tileX, tileY - 1));

        // Obrubník: tatáž ramena o pixel širší a tmavší, kreslená pod vozovku.
        if (detailed)
        {
            PaintShape(x, y, east, west, south, north, fillets, edge, grow: 1, sink);
        }

        PaintShape(x, y, east, west, south, north, fillets, surface, grow: 0, sink);

        if (!detailed)
        {
            return;
        }

        // Most má vlastní prkna a druh povrchu se na něj nevztahuje.
        if (!bridge)
        {
            PaintSurface(kind, tileX, tileY, x, y, east, west, south, north, surface, sink);
        }

        bool crossing = IsCrossing(east, west, south, north);

        // Vyjetý střed; u křižovatky místo něj značka. Hliněná cesta ho nemá
        // vůbec — místo hřebene má dvě koleje (PaintSurface). Pozor na pořadí
        // podmínek: jedno if/else posílalo každou hliněnou dlaždici do větve
        // „křižovatka".
        if (!crossing && (bridge || kind != RoadSurfaceKind.Dirt))
        {
            PaintCrown(x, y, east, west, south, north, middle, sink);
        }
        else if (crossing)
        {
            PaintCrossing(x, y, surface, sink);
        }

        if (markings && !crossing)
        {
            PaintMarkings(x, y, east, west, south, north, sink);
        }
    }

    private static void PaintSurface(
        RoadSurfaceKind kind, int tileX, int tileY, int x, int y,
        bool east, bool west, bool south, bool north, Rgba surface, IQuadSink sink)
    {
        switch (kind)
        {
            case RoadSurfaceKind.Dirt:
                PaintRuts(x, y, east, west, south, north, surface, sink);
                break;
            case RoadSurfaceKind.Cobble:
                PaintCobbles(tileX, tileY, x, y, surface, sink);
                break;
            case RoadSurfaceKind.Paved:
                break; // asfalt je hladký — o vzhled se stará hřeben a značení
        }
    }

    /// <summary>Dvě vyjeté koleje místo jednoho hřebene uprostřed.</summary>
    private static void PaintRuts(int x, int y, bool east, bool west, bool south, bool north, Rgba surface, IQuadSink sink)
    {
        var rut = Shade(surface, 0.78f);
        const int center = Pad + Thickness / 2;

        if (east || west)
        {
            int from = west ? 0 : Pad;
            int to = east ? TileSize : Pad + Thickness;
            sink.Fill(new RectI(x + from, y + center - 2, to - from, 1), rut);
            sink.Fill(new RectI(x + from, y + center + 1, to - from, 1), rut);
        }

        if (south || north)
        {
            int from = north ? 0 : Pad;
            int to = south ? TileSize : Pad + Thickness;
            sink.Fill(new RectI(x + center - 2, y + from, 1, to - from), rut);
            sink.Fill(new RectI(x + center + 1, y + from, 1, to - from), rut);
        }
    }

    /// <summary>Nepravidelný kámen: čtyři tmavší a světlejší kameny podle hashe dlaždice.</summary>
    private static void PaintCobbles(int tileX, int tileY, int x, int y, Rgba surface, IQuadSink sink)
    {
        var dark = Shade(surface, 0.84f);
        var light = Shade(surface, 1.12f);
        for (int i = 0; i < 4; i++)
        {
            uint h = Hash(tileX, tileY, i);
            int px = Pad + (int)(h % (uint)Thickness);
            int py = Pad + (int)((h >> 8) % (uint)Thickness);
            sink.Fill(new RectI(x + px, y + py, 2, 2), (h & 0x10000) == 0 ? dark : light);
        }
    }

    /// <summary>Deterministický hash dlaždice — dlažba se nesmí mezi snímky hýbat.</summary>
    private static uint Hash(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    /// <summary>Značka křižovatky: ošlapaný kříž, tmavší než okolní vozovka.</summary>
    private static void PaintCrossing(int x, int y, Rgba surface, IQuadSink sink)
    {
        var worn = Shade(surface, 0.86f);
        const int inner = Thickness - 2;
        sink.Fill(new RectI(x + Pad + 1, y + Pad + 2, inner, inner - 2), worn);
        sink.Fill(new RectI(x + Pad + 2, y + Pad + 1, inner - 2, inner), worn);
    }

    /// <summary>
    /// Střed dlaždice a ramena k sousedům, volitelně o <paramref name="grow"/> px
    /// širší (obrubník). Volné rohy polštářku jsou zaoblené (bez rohového pixelu)
    /// a ve vnitřním rohu zatáčky či křižovatky je výplň — cesta zahýbá obloukem,
    /// ne pravým úhlem vystřiženým z papíru.
    /// </summary>
    private static void PaintShape(
        int x, int y, bool east, bool west, bool south, bool north, RoadCorners fillets, Rgba color, int grow, IQuadSink sink)
    {
        int pad = Pad - grow;
        int thickness = Thickness + 2 * grow;
        int left = x + pad;
        int top = y + pad;
        int right = left + thickness - 1;
        int bottom = top + thickness - 1;

        // Polštářek bez rohů; rohový pixel jen tam, kam vede rameno.
        sink.Fill(new RectI(left + 1, top, thickness - 2, thickness), color);
        sink.Fill(new RectI(left, top + 1, 1, thickness - 2), color);
        sink.Fill(new RectI(right, top + 1, 1, thickness - 2), color);
        if (north || west)
        {
            Pixel(left, top, color, sink);
        }

        if (north || east)
        {
            Pixel(right, top, color, sink);
        }

        if (south || west)
        {
            Pixel(left, bottom, color, sink);
        }

        if (south || east)
        {
            Pixel(right, bottom, color, sink);
        }

        if (east)
        {
            sink.Fill(new RectI(x + pad + thickness, y + pad, TileSize - pad - thickness, thickness), color);
        }

        if (west)
        {
            sink.Fill(new RectI(x, y + pad, pad, thickness), color);
        }

        if (south)
        {
            sink.Fill(new RectI(x + pad, y + pad + thickness, thickness, TileSize - pad - thickness), color);
        }

        if (north)
        {
            sink.Fill(new RectI(x + pad, y, thickness, pad), color);
        }

        // Výplň vnitřního rohu mezi dvěma kolmými silnicemi (zatáčka, T, kříž).
        if (fillets.East && fillets.South)
        {
            Fillet(right + 1, bottom + 1, 1, 1, color, sink);
        }

        if (fillets.East && fillets.North)
        {
            Fillet(right + 1, top - 1, 1, -1, color, sink);
        }

        if (fillets.West && fillets.South)
        {
            Fillet(left - 1, bottom + 1, -1, 1, color, sink);
        }

        if (fillets.West && fillets.North)
        {
            Fillet(left - 1, top - 1, -1, -1, color, sink);
        }
    }

    /// <summary>Tři pixely do tvaru L kolem rohu: roh a soused v každém směru.</summary>
    private static void Fillet(int cornerX, int cornerY, int dx, int dy, Rgba color, IQuadSink sink)
    {
        Pixel(cornerX, cornerY, color, sink);
        Pixel(cornerX + dx, cornerY, color, sink);
        Pixel(cornerX, cornerY + dy, color, sink);
    }

    private static void Pixel(int x, int y, Rgba color, IQuadSink sink) => sink.Fill(new RectI(x, y, 1, 1), color);

    /// <summary>Světlejší pruh uprostřed vozovky — jen v ose, kterou cesta vede.</summary>
    private static void PaintCrown(int x, int y, bool east, bool west, bool south, bool north, Rgba color, IQuadSink sink)
    {
        const int center = Pad + Thickness / 2;
        if (east || west)
        {
            int from = west ? 0 : Pad;
            int to = east ? TileSize : Pad + Thickness;
            sink.Fill(new RectI(x + from, y + center - 1, to - from, 2), color);
        }

        if (south || north)
        {
            int from = north ? 0 : Pad;
            int to = south ? TileSize : Pad + Thickness;
            sink.Fill(new RectI(x + center - 1, y + from, 2, to - from), color);
        }
    }

    /// <summary>Přerušované vodorovné značení (asfalt).</summary>
    private static void PaintMarkings(int x, int y, bool east, bool west, bool south, bool north, IQuadSink sink)
    {
        var paint = MarkingPaint * 0.75f;
        const int center = Pad + Thickness / 2;
        if (east || west)
        {
            sink.Fill(new RectI(x + 3, y + center, 4, 1), paint);
            sink.Fill(new RectI(x + 10, y + center, 4, 1), paint);
        }
        else if (south || north)
        {
            sink.Fill(new RectI(x + center, y + 3, 1, 4), paint);
            sink.Fill(new RectI(x + center, y + 10, 1, 4), paint);
        }
    }

    /// <summary>Ztmavení/zesvětlení barvy po složkách (obrubník, vyjetý střed).</summary>
    private static Rgba Shade(Rgba color, float factor) => new(
        (byte)Math.Clamp(color.R * factor, 0f, 255f),
        (byte)Math.Clamp(color.G * factor, 0f, 255f),
        (byte)Math.Clamp(color.B * factor, 0f, 255f));

    /// <summary>
    /// Rameno se kreslí k sousední silnici i k budově (vizuální napojení na
    /// vchod) — cizí ulice a domy taky, jinak by mezi městy zůstala mezera.
    /// </summary>
    /// <summary>Které sousední dlaždice jsou silnice (ne dům) — kde se kreslí oblouk zatáčky.</summary>
    private readonly record struct RoadCorners(bool East, bool West, bool South, bool North);

    private static bool Connects(Simulation simulation, int x, int y) =>
        simulation.HasRoadAt(x, y) || simulation.IsOccupied(x, y) || simulation.IsNpcOccupied(x, y);
}
