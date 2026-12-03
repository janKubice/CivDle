using CivDle.Core.World;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Mlha v údolích (převod kreslení MonoGame <c>ValleyMistRenderer</c>,
/// pravidla v <see cref="ValleyMist"/>): měkké skvrny na hrubé mřížce tam,
/// kde je nízko. Kreslí se pod budovy — město má z mlhy vystupovat.
///
/// <para><b>Oproti MonoGame:</b> skvrna je předvynásobená, takže kryje jen
/// kruh. MonoGame kreslil i průhledné rohy plnou barvou (textura nebyla
/// předvynásobená), takže z mlhy byl čtvercový závoj.</para>
/// </summary>
public sealed class ValleyMistPainter
{
    /// <summary>Barva mlhy: bílá s nádechem do modra. Čistě bílá vypadá jako díra v obraze.</summary>
    public static readonly Rgba Tint = new(226, 234, 242);

    private const int CellWorld = ValleyMist.CellTiles * BuildingGeometry.TileSize;

    /// <summary>Skvrn v posledním kreslení (testy).</summary>
    public int LastBlobs { get; private set; }

    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="zoom">Přiblížení kamery (z výšky mlha mizí).</param>
    /// <param name="timeOfDay01">Denní doba (hustota).</param>
    /// <param name="time">Čas převalování (s).</param>
    public void Paint(ITerrain terrain, RectI view, float zoom, double timeOfDay01, float time, IQuadSink sink)
    {
        LastBlobs = 0;
        float density = ValleyMist.Density(timeOfDay01) * ValleyMist.ZoomFade(zoom);
        if (density <= 0.02f)
        {
            return;
        }

        int startX = FloorDiv(view.Left, CellWorld);
        int startY = FloorDiv(view.Top, CellWorld);
        int endX = CeilDiv(view.Right, CellWorld);
        int endY = CeilDiv(view.Bottom, CellWorld);
        if ((long)(endX - startX + 1) * (endY - startY + 1) > ValleyMist.MaxCells)
        {
            return;
        }

        int drift = (int)(time * ValleyMist.DriftSpeed);
        for (int cy = startY; cy <= endY; cy++)
        {
            for (int cx = startX; cx <= endX; cx++)
            {
                float strength = ValleyMist.StrengthAt(terrain.ElevationAt(cx * ValleyMist.CellTiles, cy * ValleyMist.CellTiles));
                if (strength <= 0.01f)
                {
                    continue;
                }

                // Nestejnoměrnost: bez ní je z mlhy rovnoměrná deka a je vidět mřížka.
                float patch = CloudNoise.DensityAt(Wrap(cx * 9 + drift / 7), Wrap(cy * 9), 256, threshold: 0.30f, softness: 0.45f, seed: 3);
                float alpha = ValleyMist.MaxOpacity * density * strength * (0.45f + 0.55f * patch);
                if (alpha <= 0.01f)
                {
                    continue;
                }

                // Skvrny se překrývají (dvakrát širší než oko), takže nevznikne šachovnice.
                sink.Sprite(FxImages.MistId, cx * CellWorld - CellWorld / 2, cy * CellWorld - CellWorld / 2, CellWorld * 2, CellWorld * 2, Tint * alpha);
                LastBlobs++;
            }
        }
    }

    private static int Wrap(int value) => ((value % 256) + 256) % 256;

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

    private static int CeilDiv(int value, int divisor) => -FloorDiv(-value, divisor);
}

/// <summary>
/// Sluneční paprsky za svítání a soumraku (převod MonoGame
/// <c>GodRayRenderer</c>): pár natažených pruhů s měkkým příčným
/// přechodem, kreslených aditivně — světlo se přičítá. Rozvržení je
/// v pixelech <b>obrazovky</b> (paprsky letí vzduchem mezi kamerou
/// a městem), malíř je jen přepočte do světa podle výřezu.
/// </summary>
public static class GodRayPainter
{
    /// <summary>Kolik paprsků. Pár jich má být vidět jednotlivě, ne jako mříž.</summary>
    public const int RayCount = 6;

    /// <summary>
    /// Nejvyšší jas jednoho paprsku. Nad tím se z rozbřesku stane přesvit.
    /// Dřív 0,16 jako krytí: aditivní vrstva ho umocnila na druhou a po
    /// převodu do lineárního prostoru zbyla tisícina — paprsky nebyly vidět.
    /// Teď je to jas (<see cref="FxImages.Additive"/>), lineárně asi 5 %.
    /// </summary>
    public const float MaxIntensity = 0.24f;

    /// <summary>Sklon paprsků v radiánech — nízké slunce svítí šikmo.</summary>
    public const float Tilt = 0.42f;

    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="zoom">Přiblížení (pixely obrazovky na pixel světa).</param>
    /// <param name="dusk">Síla zlatavého světla 0–1 (<see cref="DayNightCycle.DuskFactor"/>).</param>
    /// <param name="light">Barva denního světla — paprsky mají barvu toho, co je vyrobilo.</param>
    /// <param name="time">Čas (pomalé plutí paprsků).</param>
    public static void Paint(RectI view, float zoom, float dusk, Rgba light, float time, IQuadSink sink)
    {
        if (dusk <= 0.02f || zoom <= 0f)
        {
            return;
        }

        float screenWidth = view.Width * zoom;
        float screenHeight = view.Height * zoom;

        // Delší než úhlopříčka, jinak by naklonění nedosáhlo do rohů.
        int length = (int)(MathF.Sqrt(screenWidth * screenWidth + screenHeight * screenHeight) * 1.4f);
        int spacing = Math.Max(1, (int)screenWidth / RayCount);
        float toWorld = 1f / zoom;
        for (int i = 0; i < RayCount; i++)
        {
            // Každý jinak široký a jinak jasný, jinak z toho je mříž.
            float wobble = MathF.Sin(time * 0.23f + i * 1.7f);
            int width = (int)(spacing * (0.28f + 0.16f * (i % 3)));
            int x = (int)(i * spacing + wobble * spacing * 0.35f) - length / 3;
            float intensity = MaxIntensity * dusk * (0.55f + 0.45f * MathF.Cos(time * 0.31f + i));
            sink.SpriteRotated(
                FxImages.BeamId,
                view.X + x * toWorld, view.Y - length / 4 * toWorld,
                length * toWorld, Math.Max(1, width) * toWorld,
                0f, 0f, Tilt, FxImages.Additive(light, intensity));
        }
    }
}

/// <summary>
/// Polární záře (převod MonoGame <c>AtmosphereLayer.DrawAurora</c>):
/// vlnité zelenofialové pásy přes horní část obrazovky, jen v noci na
/// světech, jejichž profil atmosféry ji má. Aditivně — záře je světlo.
/// </summary>
public static class AuroraPainter
{
    /// <summary>Barvy pásů shora dolů.</summary>
    public static readonly Rgba[] Bands = { new(80, 255, 170), new(140, 120, 255), new(70, 220, 200) };

    /// <summary>Šířka jednoho svislého proužku v pixelech obrazovky.</summary>
    public const int StripPixels = 3;

    /// <summary>
    /// Jas nejjasnějšího pásu v plné noci. Aditivní vrstva počítá v lineárním
    /// prostoru: 0,1 dávalo necelá 2 % a záře nad městem nebyla vidět.
    /// </summary>
    public const float AuroraStrength = 0.42f;

    /// <param name="view">Výřez v pixelech světa.</param>
    /// <param name="zoom">Přiblížení (pixely obrazovky na pixel světa).</param>
    /// <param name="night">Hloubka noci 0–1.</param>
    /// <param name="time">Čas vlnění (s).</param>
    public static void Paint(RectI view, float zoom, float night, float time, IQuadSink sink)
    {
        if (night < 0.05f || zoom <= 0f)
        {
            return;
        }

        float screenWidth = view.Width * zoom;
        float screenHeight = view.Height * zoom;
        float toWorld = 1f / zoom;
        for (int band = 0; band < Bands.Length; band++)
        {
            float baseY = screenHeight * (0.12f + band * 0.09f);
            // Jas pásu (lineárně do ~15 %): méně se v tmavé modři noci ztratí.
            float alpha = night * (AuroraStrength - band * 0.08f);
            for (int x = 0; x < screenWidth; x += StripPixels)
            {
                float wave = MathF.Sin(x * 0.006f + time * (0.25f + band * 0.07f) + band * 1.7f) * 38f
                    + MathF.Sin(x * 0.017f - time * 0.4f) * 12f;
                float curtain = 0.6f + 0.4f * MathF.Sin(x * 0.03f + time * 0.9f + band);
                int height = (int)(70 + 40 * curtain);

                // Měkký proužek (mlha natažená do výšky), dvakrát širší než
                // rozteč: sousední se slijí do opony s jemným žíháním a horní
                // i dolní okraj vyhasne — z obdélníků byly vidět schody.
                sink.Sprite(
                    FxImages.MistId,
                    view.X + (x - StripPixels * 0.5f) * toWorld, view.Y + (int)(baseY + wave) * toWorld,
                    StripPixels * 2f * toWorld, height * toWorld,
                    FxImages.Additive(Bands[band], alpha * curtain));
            }
        }
    }
}
