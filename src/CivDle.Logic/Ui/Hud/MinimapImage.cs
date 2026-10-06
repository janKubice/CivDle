using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui.Hud;

/// <summary>Druh značky na minimapě (kreslí ji UI, ať může pulzovat).</summary>
public enum MinimapMarkerKind
{
    /// <summary>Objevené cizí město.</summary>
    ForeignCity,

    /// <summary>Město, které už je hráčovo (pohlcené).</summary>
    AbsorbedCity,

    /// <summary>Anomálie — pozvánka ven z města.</summary>
    Anomaly,

    /// <summary>Cíl běžící výpravy.</summary>
    Expedition,
}

/// <summary>Značka na minimapě v pixelech obrázku (0 až <see cref="MinimapImage.SizePixels"/>).</summary>
public readonly record struct MinimapMarker(MinimapMarkerKind Kind, int X, int Y);

/// <summary>
/// Obrázek minimapy — převod MonoGame <c>MinimapRenderer</c> bez kreslení:
/// terén v okolí kamery (1 pixel = <see cref="TilesPerPixel"/> dlaždic)
/// a tečky budov do bufferu, značky měst a anomálií zvlášť (pulzují).
///
/// <para>Nekonečná mapa — okno se posouvá s kamerou a obrázek se přepočítá
/// nejvýš jednou za <see cref="RefreshSeconds"/>, ne každý snímek. Dosah je
/// zhruba pětinásobek výřezu; proto sem patří anomálie — leží skoro vždycky za
/// okrajem obrazovky a jinak než odsud se o nich hráč nedozví.</para>
///
/// <para>Neobjevená cizí města se neukazují: minimapa nesmí prozradit, co má
/// hráč teprve najít.</para>
/// </summary>
public sealed class MinimapImage
{
    /// <summary>Hrana obrázku v pixelech.</summary>
    public const int SizePixels = 232;

    /// <summary>Kolik dlaždic padne na pixel.</summary>
    public const int TilesPerPixel = 5;

    /// <summary>Jak často se obrázek přepočítá (s).</summary>
    public const float RefreshSeconds = 0.4f;

    /// <summary>Jak daleko od kamery minimapa dohlédne (dlaždice).</summary>
    public const int ReachTiles = SizePixels * TilesPerPixel / 2;

    /// <summary>Barva tečky budovy.</summary>
    public static readonly Rgba BuildingDot = new(255, 240, 200);

    private readonly GameContent _content;
    private readonly List<PointOfInterest> _anomalies = new();
    private float _timer;

    public MinimapImage(GameContent content) => _content = content;

    /// <summary>Pixely obrázku po řádcích odshora (RGBA).</summary>
    public Rgba[] Pixels { get; } = new Rgba[SizePixels * SizePixels];

    /// <summary>Značky měst a anomálií z posledního přepočtu.</summary>
    public List<MinimapMarker> Markers { get; } = new();

    /// <summary>Dlaždice uprostřed obrázku (z posledního přepočtu).</summary>
    public int CenterTileX { get; private set; }

    public int CenterTileY { get; private set; }

    /// <summary>Kolikrát se obrázek přepočítal (UI nahraje texturu jen po změně).</summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Posune odpočet; po <see cref="RefreshSeconds"/> přepočítá obrázek
    /// kolem kamery. Vrací <c>true</c>, když se přepočítal.
    /// </summary>
    public bool Update(float deltaTime, int cameraTileX, int cameraTileY, Simulation sim, bool force = false)
    {
        _timer -= deltaTime;
        if (_timer > 0f && !force)
        {
            return false;
        }

        _timer = RefreshSeconds;
        Rebuild(cameraTileX, cameraTileY, sim);
        return true;
    }

    /// <summary>Dlaždice → pixel obrázku; <c>false</c> mimo obrázek.</summary>
    public bool TryMap(int tileX, int tileY, out int x, out int y)
    {
        int half = SizePixels / 2;
        x = half + FloorDiv(tileX - CenterTileX, TilesPerPixel);
        y = half + FloorDiv(tileY - CenterTileY, TilesPerPixel);
        return x >= 0 && x < SizePixels && y >= 0 && y < SizePixels;
    }

    /// <summary>
    /// Výřez kamery v pixelech obrázku (může přesahovat okraj — UI ho ořízne).
    /// </summary>
    public (float X, float Y, float Width, float Height) ViewRect(float minTileX, float minTileY, float maxTileX, float maxTileY)
    {
        float half = SizePixels / 2f;
        float x0 = half + (minTileX - CenterTileX) / TilesPerPixel;
        float y0 = half + (minTileY - CenterTileY) / TilesPerPixel;
        float x1 = half + (maxTileX - CenterTileX) / TilesPerPixel;
        float y1 = half + (maxTileY - CenterTileY) / TilesPerPixel;
        return (x0, y0, Math.Max(2f, x1 - x0), Math.Max(2f, y1 - y0));
    }

    private void Rebuild(int centerTileX, int centerTileY, Simulation sim)
    {
        CenterTileX = centerTileX;
        CenterTileY = centerTileY;
        int half = SizePixels / 2;
        var biomes = _content.Biomes;
        for (int py = 0; py < SizePixels; py++)
        {
            for (int px = 0; px < SizePixels; px++)
            {
                int tileX = centerTileX + (px - half) * TilesPerPixel;
                int tileY = centerTileY + (py - half) * TilesPerPixel;
                Pixels[py * SizePixels + px] = biomes[sim.BiomeAt(tileX, tileY)].MapColor.ToRgba();
            }
        }

        // Tečky budov (2×2 pixely jako v MonoGame).
        var buildings = sim.Buildings;
        for (int i = 0; i < buildings.Length; i++)
        {
            if (TryMap(buildings[i].X, buildings[i].Y, out int mx, out int my))
            {
                Plot(mx, my);
                Plot(mx + 1, my);
                Plot(mx, my + 1);
                Plot(mx + 1, my + 1);
            }
        }

        Markers.Clear();
        foreach (var city in sim.CitiesNear(centerTileX, centerTileY, ReachTiles))
        {
            if (sim.IsCityDiscovered(city) && TryMap(city.X, city.Y, out int cx, out int cy))
            {
                Markers.Add(new MinimapMarker(
                    sim.NpcStateOf(city.Key).Absorbed ? MinimapMarkerKind.AbsorbedCity : MinimapMarkerKind.ForeignCity, cx, cy));
            }
        }

        sim.PointsOfInterest.InRange(
            centerTileX - ReachTiles, centerTileY - ReachTiles,
            centerTileX + ReachTiles, centerTileY + ReachTiles,
            _anomalies);
        for (int i = 0; i < _anomalies.Count; i++)
        {
            if (TryMap(_anomalies[i].X, _anomalies[i].Y, out int ax, out int ay))
            {
                Markers.Add(new MinimapMarker(MinimapMarkerKind.Anomaly, ax, ay));
            }
        }

        // Cíl běžící výpravy zůstane vidět — jediné místo, kde se zrovna něco děje.
        if (sim.ExpeditionRunning && TryMap(sim.ExpeditionTarget.X, sim.ExpeditionTarget.Y, out int ex, out int ey))
        {
            Markers.Add(new MinimapMarker(MinimapMarkerKind.Expedition, ex, ey));
        }

        Revision++;
    }

    private void Plot(int x, int y)
    {
        if (x >= 0 && x < SizePixels && y >= 0 && y < SizePixels)
        {
            Pixels[y * SizePixels + x] = BuildingDot;
        }
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
