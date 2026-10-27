using System.Numerics;
using CivDle.Core.Content;
using CivDle.Logic.Capture;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Capture;

/// <summary>
/// Velikost a hustota traileru (MonoGame <c>TrailerPreset</c>): ostrá verze
/// 1920×1080 a 60 fps, náhled (<c>--nahled</c>) poloviční a každý druhý snímek.
/// Náhled musí běžet stejným tempem jako ostrá verze — simulace a animace
/// projdou každým snímkem, jen se neukládá.
/// </summary>
public readonly record struct TrailerPreset(int Width, int Height, int Cities, int FrameStep)
{
    public static TrailerPreset Full => new(1920, 1080, 4, 1);

    public static TrailerPreset Preview => new(960, 540, 2, 2);

    /// <summary>Prověřená semínka městeček (náhodné postaví mřížku s dírami).</summary>
    public static IReadOnlyList<long> CitySeeds { get; } = new long[] { 30313, 777001, 4242, 20260816 };

    /// <summary>Titulek prvního městečka.</summary>
    public const string CityCaption = "Design your dream city";
}

/// <summary>
/// Přehlídka (převod MonoGame <c>SpriteParadeShot</c>): všechny sprity budov
/// krouží ve čtyřech kolotočích a přes ně běží titulek s tím, kolik toho hra
/// má — čísla se napočítají, když titulek naběhne.
/// </summary>
public sealed class SpriteParade
{
    public const double DurationSeconds = 9.0;
    public const string Middle = "  BUILDINGS      ";
    public const string Tail = "  TECHNOLOGIES";
    public const string Wordmark = "CivDle";

    private const int Rows = 4;
    private const float RingRadiusX = 1180f;
    private const float RingRadiusY = 34f;
    private const float NearSize = 132f;
    private const float FarSize = 62f;
    private const float BandTop = 452f;
    private const float BandHeight = 214f;
    private const float FadeSeconds = 0.65f;

    private static readonly float[] RowY = { 150f, 372f, 738f, 946f };
    private static readonly float[] RowSpeed = { 0.055f, -0.042f, 0.048f, -0.036f };
    private static readonly Rgba Gold = new(255, 226, 150);
    private static readonly Rgba Ink = new(232, 236, 244);

    private readonly List<SpriteImage>[] _rows = new List<SpriteImage>[Rows];
    private readonly SpriteImage? _logo;
    private readonly int[] _order = new int[512];

    public SpriteParade(SpriteCatalog sprites, GameContent content)
    {
        _logo = sprites.Get("ui.logo");
        TechCount = content.Techs.Count;
        for (int i = 0; i < Rows; i++)
        {
            _rows[i] = new List<SpriteImage>();
        }

        // Do řad po jedné dokola, ne po blocích — jinak by v jednom kruhu byly samé domy.
        int taken = 0;
        for (int i = 0; i < content.Buildings.Count; i++)
        {
            if (sprites.Get($"building.{content.Buildings[i].Id}") is { } sprite)
            {
                _rows[taken % Rows].Add(sprite);
                taken++;
            }
        }

        BuildingCount = taken;
    }

    public string Name => "01-prehlidka";

    public int FrameCount => VideoTiming.FrameCount(DurationSeconds);

    public int BuildingCount { get; }

    public int TechCount { get; }

    /// <summary>Nápisy, které musí engine připravit (číslice se skládají).</summary>
    public static IEnumerable<string> Texts => new[] { Middle, Tail, Wordmark, "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

    public void DrawFrame(int frameIndex, TrailerCanvas canvas, ITextStamps stamps)
    {
        float time = (float)VideoTiming.TimeOfFrame(frameIndex);
        canvas.VerticalGradient(new Rgba(26, 31, 42), new Rgba(12, 14, 20));
        for (int row = 0; row < Rows; row++)
        {
            DrawRing(canvas, row, time);
        }

        canvas.Vignette(0.5f);
        DrawHeadline(canvas, stamps, time);
        canvas.FadeToBlack(Fade(time, DurationSeconds, FadeSeconds));
    }

    /// <summary>Číslo, které se zrovna napočítalo (od jedné k cíli, se zpomalením na konci).</summary>
    public static int Counting(int target, float time) =>
        Math.Max(1, (int)MathF.Round(target * Ease(Progress(time, 0.5f, 1.7f))));

    private void DrawRing(TrailerCanvas canvas, int row, float time)
    {
        var sprites = _rows[row];
        int count = Math.Min(sprites.Count, _order.Length);
        if (count == 0)
        {
            return;
        }

        float phase = time * RowSpeed[row] * MathF.PI * 2f + row * 0.7f;
        for (int i = 0; i < count; i++)
        {
            _order[i] = i;
        }

        // Vzadu napřed, vpředu naposled (vkládání — kruh je skoro seřazený z minula).
        for (int i = 1; i < count; i++)
        {
            int value = _order[i];
            float key = MathF.Cos(phase + MathF.PI * 2f * value / count);
            int j = i - 1;
            while (j >= 0 && MathF.Cos(phase + MathF.PI * 2f * _order[j] / count) > key)
            {
                _order[j + 1] = _order[j];
                j--;
            }

            _order[j + 1] = value;
        }

        for (int k = 0; k < count; k++)
        {
            int i = _order[k];
            float angle = phase + MathF.PI * 2f * i / count;
            float depth = MathF.Cos(angle); // +1 vpředu, −1 za kruhem
            float near = (depth + 1f) * 0.5f;
            float x = TrailerCanvas.DesignWidth / 2f + MathF.Sin(angle) * RingRadiusX;
            float y = RowY[row] + depth * RingRadiusY;
            float size = FarSize + (NearSize - FarSize) * near;

            // Vzdálené sprity se ztrácejí v pozadí — tak vzniká hloubka.
            var tint = Rgba.Lerp(new Rgba(96, 106, 128), Rgba.White, near * near);
            canvas.DrawSprite(sprites[i], x, y, size, tint);
        }
    }

    private void DrawHeadline(TrailerCanvas canvas, ITextStamps stamps, float time)
    {
        float appear = Ease(Progress(time, 0.35f, 1.0f));
        if (appear <= 0.001f)
        {
            return;
        }

        var band = new Rgba(9, 12, 17);
        canvas.Fill(0, BandTop, TrailerCanvas.DesignWidth, BandHeight, band, 0.86f * appear);
        canvas.Fill(0, BandTop, TrailerCanvas.DesignWidth, 2, Gold, 0.55f * appear);
        canvas.Fill(0, BandTop + BandHeight - 2, TrailerCanvas.DesignWidth, 2, Gold, 0.55f * appear);

        if (stamps.Get(Middle) is not { } middle || stamps.Get(Tail) is not { } tail)
        {
            return;
        }

        string buildings = BuildingCount.ToString();
        string techs = TechCount.ToString();
        float natural = NumberWidth(canvas, stamps, buildings, 1f) + canvas.MeasureWidth(middle, 1f)
            + NumberWidth(canvas, stamps, techs, 1f) + canvas.MeasureWidth(tail, 1f);
        float scale = canvas.FitScale(natural, TrailerCanvas.DesignWidth - 220f, 4.2f);
        float x = (TrailerCanvas.DesignWidth - natural * scale) / 2f;
        float y = BandTop + 46f;

        // Číslo doprava do svého místa (napočítává se), text za ním na pevných souřadnicích.
        float buildingsSlot = NumberWidth(canvas, stamps, buildings, scale);
        DrawNumber(canvas, stamps, Counting(BuildingCount, time).ToString(), x + buildingsSlot, y, scale, Gold, appear);
        x += buildingsSlot;
        canvas.DrawText(middle, x, y, scale, Ink, appear);
        x += canvas.MeasureWidth(middle, scale);
        float techsSlot = NumberWidth(canvas, stamps, techs, scale);
        DrawNumber(canvas, stamps, Counting(TechCount, time).ToString(), x + techsSlot, y, scale, Gold, appear);
        x += techsSlot;
        canvas.DrawText(tail, x, y, scale, Ink, appear);

        DrawWordmark(canvas, stamps, appear);
    }

    private void DrawWordmark(TrailerCanvas canvas, ITextStamps stamps, float appear)
    {
        if (stamps.Get(Wordmark) is not { } wordmark)
        {
            return;
        }

        const float y = BandTop + BandHeight - 44f;
        const float scale = 1.5f;
        float width = canvas.MeasureWidth(wordmark, scale);
        float logoSize = _logo is null ? 0f : 34f;
        float left = (TrailerCanvas.DesignWidth - (width + logoSize + 12f)) / 2f;
        if (_logo is not null)
        {
            canvas.DrawSprite(_logo, left + logoSize / 2f, y + 13f, logoSize, Rgba.White, 0.8f * appear);
        }

        canvas.DrawText(wordmark, left + logoSize + 12f, y, scale, new Rgba(150, 160, 180), appear);
    }

    /// <summary>Šířka čísla složeného z číslic (návrhové pixely).</summary>
    private static float NumberWidth(TrailerCanvas canvas, ITextStamps stamps, string number, float scale)
    {
        float width = 0f;
        foreach (char digit in number)
        {
            if (stamps.Get(digit.ToString()) is { } stamp)
            {
                width += canvas.MeasureWidth(stamp, scale);
            }
        }

        return width;
    }

    /// <summary>Číslo zarovnané doprava k <paramref name="right"/>.</summary>
    private static void DrawNumber(TrailerCanvas canvas, ITextStamps stamps, string number, float right, float y, float scale, Rgba color, float alpha)
    {
        float x = right - NumberWidth(canvas, stamps, number, scale);
        foreach (char digit in number)
        {
            if (stamps.Get(digit.ToString()) is { } stamp)
            {
                canvas.DrawText(stamp, x, y, scale, color, alpha);
                x += canvas.MeasureWidth(stamp, scale);
            }
        }
    }

    internal static float Progress(float time, float from, float length) => Math.Clamp((time - from) / length, 0f, 1f);

    internal static float Ease(float t) => 1f - (1f - t) * (1f - t);

    /// <summary>Stmívání na začátku a na konci záběru.</summary>
    internal static float Fade(float time, double duration, float fadeSeconds)
    {
        float inAmount = 1f - Math.Clamp(time / fadeSeconds, 0f, 1f);
        float outAmount = 1f - Math.Clamp((float)(duration - time) / fadeSeconds, 0f, 1f);
        return Math.Max(inAmount, outAmount);
    }
}

/// <summary>
/// Přelet nad městečkem (převod MonoGame <c>CityShowcaseShot</c>): kamera se
/// sotva hýbe — pomalý pohyb přes hotový výřez působí jako dron nad modelem.
/// Svět vykreslí engine kamerou z <see cref="CameraAt"/>; tady je dráha,
/// vinětace, titulek a stmívání.
/// </summary>
public sealed class CityShowcase
{
    public const double DurationSeconds = 7.0;

    private const float StartZoom = 1.36f;
    private const float EndZoom = 1.62f;
    private const float CaptionZoomOut = 0.86f;
    private const float CaptionLift = 96f;
    private const float DriftTiles = 3.2f;
    private const float FadeSeconds = 0.6f;
    private static readonly Rgba Gold = new(255, 226, 150);

    private readonly Vector2 _center;
    private readonly Vector2 _drift;

    public CityShowcase(int index, Vector2 center, string? caption)
    {
        Name = $"{index:D2}-mesto";
        Caption = caption;
        _center = center;

        // Každé městečko jiným směrem, ať přehlídka nevypadá jako jeden rozstříhaný pohyb.
        float angle = index * 1.9f;
        _drift = new Vector2(MathF.Cos(angle), MathF.Sin(angle) * 0.6f);
    }

    public string Name { get; }

    public string? Caption { get; }

    public int FrameCount => VideoTiming.FrameCount(DurationSeconds);

    /// <summary>Kam se kamera dívá (pixely světa) a s jakým přiblížením (návrhové — × měřítko plátna).</summary>
    public (Vector2 Position, float Zoom) CameraAt(int frameIndex)
    {
        float t = (float)(VideoTiming.TimeOfFrame(frameIndex) / DurationSeconds);
        float zoom = StartZoom + (EndZoom - StartZoom) * Smooth(t);
        if (Caption is not null)
        {
            zoom *= CaptionZoomOut;
        }

        // Posun dělený přiblížením: na obrazovce má být pořád stejný.
        float lift = Caption is null ? 0f : CaptionLift / zoom;
        var position = _center + new Vector2(0f, lift) + _drift * (t - 0.5f) * DriftTiles * BuildingGeometry.TileSize;
        return (position, zoom);
    }

    /// <summary>Vinětace, titulek a stmívání přes vykreslený svět.</summary>
    public void DrawOverlay(int frameIndex, TrailerCanvas canvas, ITextStamps stamps)
    {
        float time = (float)VideoTiming.TimeOfFrame(frameIndex);
        canvas.Vignette(0.55f);
        if (Caption is not null && stamps.Get(Caption) is { } caption)
        {
            float appear = Math.Clamp((time - 0.9f) / 0.7f, 0f, 1f);
            float leave = Math.Clamp((float)(DurationSeconds - 1.4f - time) / 0.7f, 0f, 1f);
            float alpha = Math.Min(appear, leave);
            if (alpha > 0.001f)
            {
                const float bandTop = 858f;
                const float bandHeight = 132f;
                canvas.Fill(0, bandTop, TrailerCanvas.DesignWidth, bandHeight, new Rgba(9, 12, 17), 0.72f * alpha);
                canvas.Fill(0, bandTop, TrailerCanvas.DesignWidth, 2, Gold, 0.45f * alpha);
                float scale = canvas.FitScale(canvas.MeasureWidth(caption, 1f), TrailerCanvas.DesignWidth - 260f, 3.4f);
                float width = canvas.MeasureWidth(caption, scale);
                canvas.DrawText(caption, (TrailerCanvas.DesignWidth - width) / 2f, bandTop + 36f, scale, Gold, alpha);
            }
        }

        canvas.FadeToBlack(SpriteParade.Fade(time, DurationSeconds, FadeSeconds));
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
