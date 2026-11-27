using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Noční světla města — převod MonoGame <c>LightsRenderer</c> („v noci se
/// město rozsvítí", game-feel-wow.md): teplá zář nad každou budovou,
/// rozsvícená okna přesně tam, kde je sprite kreslí, a řada lamp podél
/// silnic (chladnější tón, ať je z výšky vidět síť). Kreslí se aditivně
/// a síla roste s hloubkou noci.
///
/// <para><b>Dva způsoby kreslení.</b> <see cref="Paint"/> nakreslí celý
/// výřez najednou (jako MonoGame za snímek). Po čtvercích dlaždic
/// (<see cref="PaintGlow"/>, <see cref="PaintWindows"/>, <see cref="PaintLamps(Simulation, int, int, int, float, IQuadSink)"/>)
/// se kreslí do sítí, které se pečou jen při změně zástavby — hloubku noci
/// pak dodá materiál, ne překreslení. Čtverec kreslí jen budovy, jejichž
/// kotva v něm leží, takže se nic nezdvojí.</para>
///
/// <para><b>Oproti MonoGame:</b> okna se mapují na skutečný obdélník těla
/// budovy — i s falešnou výškou, posunem o pixel a zrcadlením z
/// <see cref="BuildingVariation"/>. MonoGame je mapoval na půdorys, takže
/// u vysokých budov svítila okna stlačená do spodní části fasády.</para>
///
/// <para>Bez alokací za snímek: seznam viditelných budov i ID spritů
/// (po typech budov) se drží.</para>
/// </summary>
public sealed class NightLightsPainter
{
    /// <summary>Teplá zář nad budovou.</summary>
    public static readonly Rgba GlowColor = new(255, 190, 100);

    /// <summary>Rozsvícené okno.</summary>
    public static readonly Rgba WindowColor = new(255, 233, 168);

    /// <summary>Lampy svítí chladněji než okna — jinak ulice a domy splynou do jedné oranžové kaše.</summary>
    public static readonly Rgba LampColor = new(214, 226, 255);

    /// <summary>Každá kolikátá dlaždice silnice dostane lampu.</summary>
    public const int LampSpacing = 3;

    /// <summary>Pod tímhle přiblížením se lampy nekreslí (jsou to dva pixely).</summary>
    public const float LampZoom = 0.55f;

    /// <summary>Od jaké hloubky noci se světla kreslí.</summary>
    public const float MinNight = 0.02f;

    /// <summary>
    /// Jas okna bez mihotání — střed vln z <see cref="WindowAlpha"/>. Z dálky
    /// se mihotání stejně nepozná, takže okna upečená do sítě svítí takhle.
    /// </summary>
    public const float SteadyWindowAlpha = 0.78f;

    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly SpriteCatalog _sprites;
    private readonly List<int> _visible = new();
    private readonly string[] _spriteIds;

    /// <summary>Svítí typ budovy do noci (1), nesvítí (−1), ještě nezjištěno (0).</summary>
    private readonly sbyte[] _glows;

    public NightLightsPainter(GameContent content, SpriteCatalog sprites)
    {
        _content = content;
        _sprites = sprites;
        _spriteIds = new string[content.Buildings.Count];
        _glows = new sbyte[content.Buildings.Count];
    }

    /// <summary>Svítí se vůbec? (Ve dne se vrstva skryje.)</summary>
    public static bool IsLit(float nightFactor) => nightFactor > MinNight;

    /// <summary>Kreslí se lampy při daném přiblížení? (Z dálky by jen šuměly.)</summary>
    public static bool ShowsLamps(float zoom) => zoom >= DetailLevel.Scale(LampZoom);

    /// <summary>Celý výřez najednou — zář, okna (s mihotáním) a lampy.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="zoom">Přiblížení kamery (lampy jen zblízka).</param>
    /// <param name="nightFactor">Hloubka noci 0–1 (<see cref="DayNightCycle.NightFactor"/>).</param>
    /// <param name="time">Čas pro mihotání oken (s).</param>
    public void Paint(Simulation simulation, RectI view, float zoom, float nightFactor, float time, IQuadSink sink)
    {
        if (!IsLit(nightFactor))
        {
            return;
        }

        if (ShowsLamps(zoom))
        {
            PaintLamps(simulation.RoadTiles, view, nightFactor, sink);
            PaintLamps(simulation.NpcRoadTiles, view, nightFactor, sink);
        }

        simulation.BuildingsIn(
            FloorDiv(view.Left, TileSize) - 2,
            FloorDiv(view.Top, TileSize) - 2,
            FloorDiv(view.Right, TileSize) + 2,
            FloorDiv(view.Bottom, TileSize) + 2,
            _visible);

        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i >= buildings.Length || !IsLitBuilding(buildings[i]))
            {
                continue;
            }

            ref readonly var building = ref buildings[i];
            var def = _content.Buildings[building.DefIndex];
            var footprint = BuildingGeometry.Footprint(building, def);
            if (footprint.Right < view.Left - 32 || footprint.Left > view.Right + 32
                || footprint.Bottom < view.Top - 32 || footprint.Top > view.Bottom + 32)
            {
                continue;
            }

            if (HasWindows(building.DefIndex))
            {
                Glow(footprint, nightFactor, sink);
            }

            Windows(building, def, footprint, nightFactor, time, sink);
        }
    }

    /// <summary>Zář nad budovami, jejichž kotva leží ve čtverci dlaždic.</summary>
    public void PaintGlow(Simulation simulation, int minTileX, int minTileY, int tiles, float nightFactor, IQuadSink sink)
    {
        simulation.BuildingsIn(minTileX, minTileY, minTileX + tiles - 1, minTileY + tiles - 1, _visible);
        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i < buildings.Length && IsAnchoredIn(buildings[i], minTileX, minTileY, tiles) && IsLitBuilding(buildings[i])
                && HasWindows(buildings[i].DefIndex))
            {
                ref readonly var building = ref buildings[i];
                Glow(BuildingGeometry.Footprint(building, _content.Buildings[building.DefIndex]), nightFactor, sink);
            }
        }
    }

    /// <summary>
    /// Svítí budova do noci? Domy s okny ano, dílny, doly a elektrárny také
    /// (pracuje se i v noci), pole, lavičky, parky a pomníky ne — dřív zářilo
    /// všechno a z polí byly oranžové fleky. Spočítá se jednou za typ budovy.
    /// </summary>
    private bool HasWindows(int defIndex)
    {
        if (_glows[defIndex] == 0)
        {
            var def = _content.Buildings[defIndex];
            string id = _spriteIds[defIndex] ??= $"building.{def.Id}";
            bool lit = _sprites.Windows(id).Count > 0
                || (_sprites.Get(id) is { IsFlat: false } && def.Category is not ("civic" or "monument" or "megastructure"));
            _glows[defIndex] = lit ? (sbyte)1 : (sbyte)-1;
        }

        return _glows[defIndex] > 0;
    }

    /// <summary>Okna budov, jejichž kotva leží ve čtverci dlaždic.</summary>
    /// <param name="time">Čas mihotání; <c>null</c> = stálý jas (<see cref="SteadyWindowAlpha"/>).</param>
    public void PaintWindows(
        Simulation simulation, int minTileX, int minTileY, int tiles, float nightFactor, float? time, IQuadSink sink)
    {
        simulation.BuildingsIn(minTileX, minTileY, minTileX + tiles - 1, minTileY + tiles - 1, _visible);
        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i < buildings.Length && IsAnchoredIn(buildings[i], minTileX, minTileY, tiles) && IsLitBuilding(buildings[i]))
            {
                ref readonly var building = ref buildings[i];
                var def = _content.Buildings[building.DefIndex];
                Windows(building, def, BuildingGeometry.Footprint(building, def), nightFactor, time, sink);
            }
        }
    }

    /// <summary>Lampy na silnicích (hráčových i cizích měst) ve čtverci dlaždic.</summary>
    public static void PaintLamps(Simulation simulation, int minTileX, int minTileY, int tiles, float nightFactor, IQuadSink sink)
    {
        for (int y = minTileY; y < minTileY + tiles; y++)
        {
            for (int x = minTileX; x < minTileX + tiles; x++)
            {
                if (HasLamp(x, y) && simulation.HasRoadAt(x, y))
                {
                    Lamp(x, y, nightFactor, sink);
                }
            }
        }
    }

    /// <summary>
    /// Jak silně svítí jedno okno v daném čase (0–1): dvě pomalé vlny
    /// s nesoudělnými periodami — nikdy nezhasne a nikdy se necyklí tak
    /// krátce, aby si hráč všiml opakování.
    /// </summary>
    public static float WindowAlpha(int seed, float time) => Flicker(WindowPhase(seed), time);

    /// <summary>Fáze vln okna (radiány) — z polohy okna, ne z pořadí.</summary>
    public static float WindowPhase(int seed) => (Hash(seed, 7) % 1000) / 1000f * MathF.PI * 2f;

    /// <summary>
    /// Jas okna s danou fází v čase. <b>Stejný vzorec počítá shader</b>
    /// <c>CivDle/SpriteAdditive</c> (upečená okna mihotají na GPU) — při změně
    /// upravit obojí.
    /// </summary>
    public static float Flicker(float phase, float time)
    {
        float slow = 0.78f + 0.16f * MathF.Sin(time * 0.35f + phase);
        float fast = 0.06f * MathF.Sin(time * 1.9f + phase * 2.3f);
        return Math.Clamp(slow + fast, 0f, 1f);
    }

    /// <summary>
    /// Stojí na dlaždici lampa (je-li tam silnice)? Rozteč ze souřadnic, ne
    /// z pořadí v seznamu, ať se lampy po dostavbě nepřeskládají.
    /// </summary>
    public static bool HasLamp(int x, int y) => ((x * 2 + y * 3) % LampSpacing) == 0;

    /// <summary>
    /// Zamrzlá, zasypaná, zaplavená nebo zalitá budova zhasne — výpadek má
    /// být vidět i v noci.
    /// </summary>
    private static bool IsLitBuilding(in BuildingInstance building) =>
        building.Stall is not (BuildingStall.NetworkShortage or BuildingStall.Buried
            or BuildingStall.Flooded or BuildingStall.Scorched);

    private static bool IsAnchoredIn(in BuildingInstance building, int minTileX, int minTileY, int tiles) =>
        building.X >= minTileX && building.X < minTileX + tiles && building.Y >= minTileY && building.Y < minTileY + tiles;

    /// <summary>
    /// Měkká zář: kruh světla (<see cref="FxImages.LightId"/>) — široká
    /// „louže" světla na zemi a menší jádro nad budovou. Dřív to byly tři
    /// obdélníky přes půdorys: v noci vypadaly jako rozsvícené dlaždice, ne
    /// jako světlo, které z oken padá do ulice.
    /// </summary>
    private static void Glow(RectI footprint, float nightFactor, IQuadSink sink)
    {
        float centerX = footprint.X + footprint.Width * 0.5f;
        float centerY = footprint.Y + footprint.Height * 0.5f;
        float size = MathF.Max(footprint.Width, footprint.Height);
        Pool(centerX, centerY, size * PoolSpread + PoolMargin, Light(GlowColor, PoolStrength * nightFactor), sink);
        Pool(centerX, centerY, size + CoreMargin, Light(GlowColor, CoreStrength * nightFactor), sink);
    }

    /// <summary>Jak široko (× půdorys) sahá louže světla kolem budovy.</summary>
    private const float PoolSpread = 1.4f;

    /// <summary>Kolik pixelů světa louže přesahuje i u nejmenší budovy.</summary>
    private const float PoolMargin = 26f;

    /// <summary>
    /// Jas středu louže (podíl barvy záře, gama). Louže sousedních domů se
    /// sčítají, proto je jedna slabá — ulice se má rozsvítit, ne rozpálit.
    /// </summary>
    private const float PoolStrength = 0.21f;

    /// <summary>O kolik je jádro záře větší než půdorys.</summary>
    private const float CoreMargin = 10f;

    /// <summary>Jas jádra nad budovou.</summary>
    private const float CoreStrength = 0.10f;

    /// <summary>
    /// Barva světla pro aditivní vrstvu: složky ztlumené na jas, krytí plné.
    /// Aditivní vrstva přičítá „barva × krytí" předvynásobené barvy (jako
    /// MonoGame <c>BlendState.Additive</c>) — s krytím pod jedna by se jas
    /// umocnil na druhou a po převodu do lineárního prostoru zmizel (zář
    /// 0,07 dávala pár tisícin jasu).
    /// </summary>
    private static Rgba Light(Rgba color, float strength) => new(
        (int)(color.R * strength), (int)(color.G * strength), (int)(color.B * strength), 255);

    /// <summary>Kruh světla o průměru <paramref name="diameter"/> se středem v bodě.</summary>
    private static void Pool(float centerX, float centerY, float diameter, Rgba light, IQuadSink sink) =>
        sink.Sprite(FxImages.LightId, centerX - diameter * 0.5f, centerY - diameter * 0.5f, diameter, diameter, light);

    private void Windows(in BuildingInstance building, BuildingDef def, RectI footprint, float nightFactor, float? time, IQuadSink sink)
    {
        string id = _spriteIds[building.DefIndex] ??= $"building.{def.Id}";
        var windows = _sprites.Windows(id);
        if (windows.Count == 0 || _sprites.Get(id) is not { } sprite)
        {
            return;
        }

        // Tělo budovy tak, jak ho kreslí pohled: posun o pixel, falešná výška, zrcadlení.
        var look = BuildingVariation.For(building.X, building.Y, building.DefIndex);
        var body = BuildingGeometry.VisualRect(
            new RectI(footprint.X + look.OffsetX, footprint.Y + look.OffsetY, footprint.Width, footprint.Height),
            def.VisualHeight);
        float scaleX = body.Width / (float)sprite.Width;
        float scaleY = body.Height / (float)sprite.Height;

        // Klíč je POLOHA, ne index — index se při bourání přerovná a ulice by přeblikla.
        int key = building.X * 73856093 ^ building.Y * 19349663;

        // Upečená okna se stálým jasem: umí-li to příjemce, dostane každé okno
        // svou fázi a mihotá shader (IFlickerSink).
        var flicker = time is null ? sink as IFlickerSink : null;
        for (int i = 0; i < windows.Count; i++)
        {
            float alpha = (time is { } now ? WindowAlpha(key + i, now) : SteadyWindowAlpha) * nightFactor;
            if (alpha <= 0.01f)
            {
                continue;
            }

            flicker?.SetFlicker(WindowPhase(key + i));
            var window = windows[i];
            int windowX = look.Mirrored ? sprite.Width - window.X - window.Width : window.X;
            sink.Fill(
                new RectI(
                    body.X + (int)(windowX * scaleX),
                    body.Y + (int)(window.Y * scaleY),
                    Math.Max(1, (int)(window.Width * scaleX)),
                    Math.Max(1, (int)(window.Height * scaleY))),
                WindowColor * alpha);
        }

        flicker?.SetFlicker(null);
    }

    /// <summary>
    /// Lampy podél silnic: ukážou tvar města — z výšky je vidět síť, ne jen
    /// shluk.
    /// </summary>
    private static void PaintLamps(IReadOnlyList<RoadTile> roadTiles, RectI view, float nightFactor, IQuadSink sink)
    {
        for (int i = 0; i < roadTiles.Count; i++)
        {
            var tile = roadTiles[i];
            if (!HasLamp(tile.X, tile.Y))
            {
                continue;
            }

            int x = tile.X * TileSize;
            int y = tile.Y * TileSize;
            if (x + TileSize < view.Left || x > view.Right || y + TileSize < view.Top || y > view.Bottom)
            {
                continue;
            }

            Lamp(tile.X, tile.Y, nightFactor, sink);
        }
    }

    /// <summary>
    /// Lampa: kruh světla na dlažbě a jasný bod. Kruh je měkká skvrna, ne
    /// čtverec — z výšky pak ulice vypadá jako řetěz světel, ne jako tečkovaná
    /// čára.
    /// </summary>
    private static void Lamp(int tileX, int tileY, float nightFactor, IQuadSink sink)
    {
        int centerX = tileX * TileSize + TileSize / 2;
        int centerY = tileY * TileSize + TileSize / 2;
        Pool(centerX, centerY, LampPool, Light(LampColor, LampPoolStrength * nightFactor), sink);
        sink.Fill(new RectI(centerX - 1, centerY - 1, 2, 2), Light(LampColor, LampCoreStrength * nightFactor));
    }

    /// <summary>Průměr kruhu světla pod lampou (pixely světa).</summary>
    private const float LampPool = 26f;

    /// <summary>Jas středu kruhu pod lampou.</summary>
    private const float LampPoolStrength = 0.13f;

    /// <summary>
    /// Jas samotné lampy. Dřív byl bod v aditivní vrstvě tak slabý, že
    /// z lampy zbyl šedý čtvereček na silnici.
    /// </summary>
    private const float LampCoreStrength = 0.42f;

    private static ulong Hash(int building, int salt)
    {
        ulong h = (ulong)building * 0x9E3779B97F4A7C15UL ^ ((ulong)salt + 1) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        return h ^ (h >> 31);
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
