using CivDle.Core.Content;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Drobnosti poletující vzduchem: okvětní plátky, pyl, listí, sníh — a na
/// světech písek, popel nebo spory (převod MonoGame <c>AmbientMotes</c>).
///
/// <para><b>Proč to scéna potřebuje:</b> idle hra se dívá sama na sebe
/// většinu času, takže potřebuje pohyb i ve chvíli, kdy se ve městě neděje
/// nic. Listí padající přes obraz řekne „je podzim" i tomu, kdo se dívá na
/// jeden dům.</para>
///
/// <para><b>Co</b> poletuje, je v datech (<see cref="SeasonDef"/>,
/// <see cref="AtmosphereProfile"/>); <b>jak</b> se to hýbe, je tady. Pevný
/// bazén struktur, žádné alokace za snímek. Částice žijí ve světových
/// souřadnicích a při odletu z výřezu se překlopí na protější stranu.</para>
/// </summary>
public sealed class AmbientMotes
{
    /// <summary>Kolik jich smí být naráz — vidět, ale ne sněhová bouře.</summary>
    public const int Capacity = 120;

    /// <summary>Jak rychle částice letí s větrem (světové pixely za sekundu).</summary>
    private const float DriftSpeed = 34f;

    /// <summary>Nejrychlejší pád při <c>moteFall</c> = 1 (světové pixely za sekundu).</summary>
    private const float FallSpeed = 46f;

    /// <summary>Kolikrát se musí výřez zvětšit (zmenšit), aby se drobnosti rozsypaly znovu.</summary>
    private const float RescatterRatio = 1.6f;

    private readonly Mote[] _motes = new Mote[Capacity];
    private readonly Random _random;
    private bool _placed;
    private float _time;
    private float _scatteredSpan;

    /// <param name="seed">Aby dva světy nevypadaly stejně, ale týž svět ano.</param>
    public AmbientMotes(long seed) => _random = new Random((int)(seed & 0x7FFFFFFF));

    /// <summary>Kolik částic je právě v provozu.</summary>
    public int ActiveCount { get; private set; }

    /// <summary>
    /// Jak vypadá a padá druh částic světa (barva, rychlost pádu, síla větru) —
    /// MonoGame <c>AtmosphereLayer.Style</c>.
    /// </summary>
    public static (Rgba Color, float Fall, float Wind) AtmosphereStyle(string kind) => kind switch
    {
        "sand" => (new Rgba(222, 190, 138), 0.12f, 2.2f),  // nese ho vítr, skoro nepadá
        "snow" => (new Rgba(245, 248, 255), 1.0f, 0.6f),
        "ash" => (new Rgba(128, 122, 118), 0.45f, 0.8f),
        "spores" => (new Rgba(196, 150, 255), -0.08f, 0.5f), // stoupají, jako by žily
        "pollen" => (new Rgba(240, 222, 120), 0.08f, 0.7f),
        "mist" => (new Rgba(236, 226, 208), 0.0f, 1.2f),
        _ => (Rgba.Transparent, 0f, 0f),
    };

    /// <summary>Kolik světových jednotek je jeden pixel obrazovky (velikost částice je v pixelech obrazovky).</summary>
    public static float WorldPerPixel(float zoom) => 1f / Math.Max(0.0001f, zoom);

    /// <summary>
    /// Překlopí souřadnici, která vyjela z výřezu, na protější stranu — modulo,
    /// ne skok na okraj, ať ji dožene i rychlý posun kamery.
    /// </summary>
    public static void Wrap(ref float value, float min, float span)
    {
        if (span <= 0f)
        {
            return;
        }

        float offset = (value - min) % span;
        value = min + (offset < 0f ? offset + span : offset);
    }

    /// <summary>Posune částice; odlétlé překlopí na protější stranu výřezu.</summary>
    /// <param name="density">Kolik z bazénu je vidět (0–1).</param>
    /// <param name="fall">Jak rychle padají (0 = visí ve vzduchu, 1 = sníh, záporné = stoupají).</param>
    public void Update(float dt, float minX, float minY, float maxX, float maxY, float density, float fall, float windX, float windY)
    {
        ActiveCount = (int)(Capacity * Math.Clamp(density, 0f, 1f));
        if (ActiveCount == 0)
        {
            _placed = false; // při návratu se rozsypou znovu, ne na starých místech
            return;
        }

        _time += dt;
        float spanX = maxX - minX;
        float spanY = maxY - minY;

        // Oproti MonoGame: po velké změně přiblížení se rozsypou znovu. Jinak
        // by po oddálení zůstaly shluknuté v malém výřezu, kde se rozsypaly.
        float span = spanX + spanY;
        if (!_placed || span > _scatteredSpan * RescatterRatio || span * RescatterRatio < _scatteredSpan)
        {
            Scatter(minX, minY, maxX, maxY);
            _placed = true;
            _scatteredSpan = span;
        }

        for (int i = 0; i < ActiveCount; i++)
        {
            ref var mote = ref _motes[i];

            // Kolébání napříč letem — bez něj to vypadá jako déšť z pixelů.
            float wobble = MathF.Sin(_time * 1.6f + mote.Phase) * 12f;
            mote.X += (windX * DriftSpeed + wobble) * mote.Speed * dt;
            mote.Y += (windY * DriftSpeed + fall * FallSpeed) * mote.Speed * dt;
            Wrap(ref mote.X, minX, spanX);
            Wrap(ref mote.Y, minY, spanY);
        }
    }

    /// <summary>Částice jako čtverečky pevné velikosti v pixelech obrazovky.</summary>
    public void Paint(float zoom, Rgba color, IQuadSink sink)
    {
        float worldPerPixel = WorldPerPixel(zoom);
        for (int i = 0; i < ActiveCount; i++)
        {
            ref readonly var mote = ref _motes[i];

            // Rychlejší částice jsou „blíž", takže i výraznější.
            float alpha = 0.35f + 0.4f * (mote.Speed - 0.6f);
            float size = Math.Max(1f, mote.Size) * worldPerPixel;
            sink.Sprite(FxImages.PixelId, mote.X, mote.Y, size, size, color * alpha);
        }
    }

    private void Scatter(float minX, float minY, float maxX, float maxY)
    {
        for (int i = 0; i < _motes.Length; i++)
        {
            _motes[i] = new Mote
            {
                X = minX + (float)_random.NextDouble() * (maxX - minX),
                Y = minY + (float)_random.NextDouble() * (maxY - minY),
                Size = 1f + (float)_random.NextDouble() * 2f,
                Phase = (float)_random.NextDouble() * (MathF.PI * 2f),
                Speed = 0.6f + (float)_random.NextDouble() * 0.8f,
            };
        }
    }

    /// <summary>Jedna poletující drobnost. Struktura, ne třída: je jich hodně a jsou malé.</summary>
    private struct Mote
    {
        public float X;
        public float Y;
        public float Size;

        /// <summary>Fáze vlastního kolébání — bez ní by všechny padaly v zákrytu.</summary>
        public float Phase;

        /// <summary>Kolikrát rychleji než ostatní letí — dojem hloubky.</summary>
        public float Speed;
    }
}
