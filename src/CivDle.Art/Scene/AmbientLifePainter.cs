using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Co se ve městě děje, i když hráč nic nedělá (převod MonoGame
/// <c>AmbientLifeRenderer</c>): kouř z komínů, chvění vzduchu nad hutěmi
/// a ptáci nad krajinou.
///
/// <para>Chodci a auta mizí už při mírném oddálení; tyhle vrstvy jsou velké
/// měkké tvary čitelné i o pár pixelech, takže vydrží až k pohledu z výšky —
/// mezi tím by scéna úplně ztuhla.</para>
///
/// <para>Všechno je odvozené z času a polohy: žádný stav, žádné částice,
/// žádné alokace. Kouř nad stovkou budov je stovka sinusovek.</para>
///
/// <para><b>Oproti MonoGame:</b> budovy se hledají indexem ve výřezu, ne
/// průchodem celého města každý snímek.</para>
/// </summary>
public sealed class AmbientLifePainter
{
    /// <summary>Pod tímhle přiblížením přestane stoupat kouř (práh pohledu z výšky).</summary>
    public const float SmokeZoom = WorldLod.AggregateZoom;

    /// <summary>Pod tímhle přiblížením zmizí chvění vzduchu (jemný efekt).</summary>
    public const float HeatZoom = 0.75f;

    /// <summary>Pod tímhle přiblížením zmizí ptáci — vydrží stejně daleko jako kouř.</summary>
    public const float BirdZoom = WorldLod.AggregateZoom;

    /// <summary>Kolik obláčků má jeden komín v jednom okamžiku.</summary>
    public const int PuffsPerStack = 4;

    /// <summary>Velikost oka mřížky, ve které se rozhoduje o hejnech (dlaždice).</summary>
    public const int FlockCell = 24;

    /// <summary>Jak často má oko hejno — ptáci mají být událost.</summary>
    public const int FlockChanceOutOf = 7;

    /// <summary>
    /// Na kolik skupin se dělí komíny, aby je šlo překreslovat po skupinách
    /// (<see cref="PaintSmoke"/>). Obláčky stojí na celých pixelech světa
    /// a posouvají se jen pár krát za sekundu — skupina obnovená každý čtvrtý
    /// snímek vypadá stejně, a kresba stojí čtvrtinu.
    /// </summary>
    public const int SmokeGroups = 4;

    private const float SmokeRise = 26f;
    private const int TileSize = BuildingGeometry.TileSize;

    private static readonly Rgba Smoke = new(214, 210, 205);
    private static readonly Rgba Steam = new(226, 232, 238);
    private static readonly Rgba Bird = new(46, 44, 52);

    private readonly GameContent _content;
    private readonly List<int> _visible = new();

    /// <summary>
    /// Druh komína po typech budov, spočítaný jednou: kategorie se porovnává
    /// řetězcem a u tisíců budov ve výřezu to za snímek stálo milisekundy.
    /// U domů rozhoduje až poloha (komín má jen část chalup).
    /// </summary>
    private readonly StackByDef[] _byDef;

    public AmbientLifePainter(GameContent content)
    {
        _content = content;
        _byDef = new StackByDef[content.Buildings.Count];
        for (int i = 0; i < _byDef.Length; i++)
        {
            var def = content.Buildings[i];
            _byDef[i] = def.Category switch
            {
                "production" when def.Recipe is not null => StackByDef.Works,
                "power" => StackByDef.Works,
                "housing" => StackByDef.MaybeHome,
                _ => StackByDef.None,
            };
        }
    }

    private enum StackByDef : byte
    {
        None,
        Works,
        MaybeHome,
    }

    /// <summary>Co budově stoupá nad střechu.</summary>
    public enum Stack
    {
        /// <summary>Nic — sklad, monument, pole.</summary>
        None,

        /// <summary>Provoz nebo elektrárna — pořádný sloup kouře.</summary>
        Works,

        /// <summary>Chalupa s komínem — obláček.</summary>
        Home,
    }

    /// <summary>
    /// Kdo kouří a jak. Rozhoduje kategorie z dat, ne seznam ID v kódu —
    /// nová budova se zařadí sama.
    /// </summary>
    public static Stack StackKind(BuildingDef def, int tileX, int tileY) => def.Category switch
    {
        "production" when def.Recipe is not null => Stack.Works,
        "power" => Stack.Works,
        "housing" when BuildingVariation.For(tileX, tileY, 0).Extra == BuildingExtra.Chimney => Stack.Home,
        _ => Stack.None,
    };

    /// <summary>Kreslí se při daném přiblížení vůbec něco?</summary>
    public static bool IsVisible(float zoom) =>
        zoom >= DetailLevel.Scale(SmokeZoom) || zoom >= DetailLevel.Scale(BirdZoom);

    /// <summary>Kouř, chvění a ptáci ve výřezu.</summary>
    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="time">Čas scény (herní — v pauze město stojí).</param>
    public void Paint(Simulation simulation, RectI view, float zoom, float time, IQuadSink sink)
    {
        PaintSmoke(simulation, view, zoom, time, group: -1, sink);
        PaintBirds(view, zoom, time, sink);
    }

    /// <summary>Kouř a chvění nad komíny jedné skupiny (−1 = všech).</summary>
    /// <param name="group">Skupina 0 až <see cref="SmokeGroups"/> − 1 (<see cref="SmokeGroupOf"/>), nebo −1.</param>
    public void PaintSmoke(Simulation simulation, RectI view, float zoom, float time, int group, IQuadSink sink)
    {
        if (zoom >= DetailLevel.Scale(SmokeZoom))
        {
            PaintChimneys(simulation, view, time, zoom >= DetailLevel.Scale(HeatZoom), group, sink);
        }
    }

    /// <summary>Ptáci ve výřezu — letí rychle, kreslí se každý snímek.</summary>
    public void PaintBirds(RectI view, float zoom, float time, IQuadSink sink)
    {
        if (zoom >= DetailLevel.Scale(BirdZoom))
        {
            PaintBirds(view, time, sink);
        }
    }

    /// <summary>Do které skupiny komínů budova patří (z polohy — skupiny se nepřeskládají).</summary>
    public static int SmokeGroupOf(int tileX, int tileY) => (int)(Hash(tileX, tileY) % SmokeGroups);

    /// <summary>Hejno v oku mřížky? (Deterministicky z polohy oka.)</summary>
    public static bool HasFlock(int cellX, int cellY) => Hash(cellX, cellY) % FlockChanceOutOf == 0;

    private void PaintChimneys(Simulation simulation, RectI view, float time, bool withHeat, int group, IQuadSink sink)
    {
        simulation.BuildingsIn(
            FloorDiv(view.Left, TileSize) - 2, FloorDiv(view.Top, TileSize) - 2,
            FloorDiv(view.Right, TileSize) + 2, FloorDiv(view.Bottom, TileSize) + 4,
            _visible);

        var buildings = simulation.Buildings;
        for (int slot = 0; slot < _visible.Count; slot++)
        {
            int i = _visible[slot];
            if (i >= buildings.Length)
            {
                continue;
            }

            ref readonly var building = ref buildings[i];

            // Stojící provoz nekouří — z toho hráč pozná živou čtvrť od mrtvé.
            if (!building.IsComplete || building.Stall != BuildingStall.None)
            {
                continue;
            }

            var kind = _byDef[building.DefIndex];
            if (kind == StackByDef.None
                || (group >= 0 && SmokeGroupOf(building.X, building.Y) != group)
                || (kind == StackByDef.MaybeHome && BuildingVariation.For(building.X, building.Y, 0).Extra != BuildingExtra.Chimney))
            {
                continue;
            }

            var def = _content.Buildings[building.DefIndex];
            int x = building.X * TileSize;
            int y = building.Y * TileSize;
            int width = def.FootprintWidth * TileSize;
            switch (kind == StackByDef.Works ? Stack.Works : Stack.Home)
            {
                case Stack.Works:
                    SmokeColumn(x + width / 2, y, Smoke, 1f, time, sink);
                    if (withHeat)
                    {
                        HeatHaze(x, y, width, time, sink);
                    }

                    break;

                case Stack.Home:
                    // Domácí komín kouří slabě — obytná čtvrť, ne huť.
                    SmokeColumn(x + width / 4, y, Smoke, 0.45f, time, sink);
                    break;
            }
        }
    }

    /// <summary>
    /// Sloup kouře: obláčky rozprostřené po dráze — v každém okamžiku jeden
    /// vystupuje a jiný se nahoře rozplývá, ze čtyř obdélníčků je spojitý pohyb.
    /// </summary>
    private static void SmokeColumn(int stackX, int topY, Rgba color, float strength, float time, IQuadSink sink)
    {
        float phase = (stackX * 0.37f + topY * 0.11f) % (MathF.PI * 2f);
        for (int p = 0; p < PuffsPerStack; p++)
        {
            float rise = (time * 0.42f + p / (float)PuffsPerStack + phase * 0.05f) % 1f;
            float drift = AmbientWind.Drift(time, rise, phase + p);

            // Nahoře je kouř větší a průhlednější — tak se rozplývá.
            int size = 2 + (int)(rise * 4f);
            float alpha = strength * 0.42f * (1f - rise) * MathF.Min(1f, rise * 6f);
            if (alpha <= 0.01f)
            {
                continue;
            }

            sink.Fill(new RectI(stackX + (int)drift - size / 2, topY - 2 - (int)(rise * SmokeRise), size, size), color * alpha);
        }
    }

    /// <summary>Chvění horkého vzduchu nad hutí — jde poznat koutkem oka, ne přečíst.</summary>
    private static void HeatHaze(int x, int topY, int width, float time, IQuadSink sink)
    {
        for (int i = 0; i < 3; i++)
        {
            float phase = i * 2.1f + x * 0.05f;
            int wobble = (int)MathF.Round(MathF.Sin(time * 2.6f + phase) * 2f);
            int stripeX = x + 3 + i * Math.Max(3, (width - 6) / 3);
            sink.Fill(new RectI(stripeX + wobble, topY - 8, 1, 8), Steam * 0.16f);
        }
    }

    /// <summary>
    /// Ptáci nejsou entity: mřížka nad světem rozhodne, kde hejno je, a hejno
    /// krouží po deterministické dráze. Nic se nesimuluje a nikam neuletí.
    /// </summary>
    private static void PaintBirds(RectI view, float time, IQuadSink sink)
    {
        int cellSize = FlockCell * TileSize;
        int startX = FloorDiv(view.Left, cellSize);
        int startY = FloorDiv(view.Top, cellSize);
        int endX = -FloorDiv(-view.Right, cellSize);
        int endY = -FloorDiv(-view.Bottom, cellSize);
        for (int cy = startY; cy <= endY; cy++)
        {
            for (int cx = startX; cx <= endX; cx++)
            {
                ulong h = Hash(cx, cy);
                if (h % FlockChanceOutOf != 0)
                {
                    continue;
                }

                // Poloměr a rychlost se liší, ať dvě hejna nevypadají jako kopie.
                float radius = cellSize * (0.18f + (h >> 8 & 0xFF) / 255f * 0.2f);
                float speed = 0.25f + (h >> 16 & 0xFF) / 255f * 0.3f;
                float angle = time * speed + (h >> 24 & 0xFF) / 255f * MathF.PI * 2f;
                float centerX = cx * cellSize + cellSize * 0.5f;
                float centerY = cy * cellSize + cellSize * 0.5f;
                for (int b = 0; b < 3; b++)
                {
                    float a = angle + b * 0.22f;
                    int bx = (int)(centerX + MathF.Cos(a) * radius);
                    int by = (int)(centerY + MathF.Sin(a) * radius * 0.55f);

                    // Dvě čárky do „V"; křídla mávají podle fáze letu.
                    int flap = MathF.Sin(time * 6f + b) > 0f ? 1 : 0;
                    sink.Fill(new RectI(bx - 2, by - flap, 2, 1), Bird * 0.65f);
                    sink.Fill(new RectI(bx, by - flap, 2, 1), Bird * 0.65f);
                }
            }
        }
    }

    private static ulong Hash(int x, int y)
    {
        ulong h = (ulong)(uint)x * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)y * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9UL;
        h = (h ^ (h >> 27)) * 0x94D049BB133111EBUL;
        return h ^ (h >> 31);
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
