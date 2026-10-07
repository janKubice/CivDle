using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Primitives;
using CivDle.Logic.Scene;

namespace CivDle.Art.Scene;

/// <summary>
/// Vizuální odezva na to, co dělá simulace sama (převod MonoGame
/// <c>CityPulseRenderer</c>): jiskry z budov, které právě něco vyrobily,
/// a krátké „naskočení" nově postavených budov, sloučených bloků
/// a položených silnic.
///
/// <para>Vzniklo z toho, že všechny efekty visely na kliknutí — hra
/// odměňovala klikání a mlčela přesně ve chvíli, kdy dělala to, co idle hra
/// slibuje: pracovala sama.</para>
///
/// <para>Události dostává od volajícího (<see cref="Spawn"/>) — fronta
/// událostí simulace patří herní scéně. Bazény mají pevnou velikost
/// a nejstarší efekt ustoupí novému; nic neroste a nic se nealokuje.</para>
/// </summary>
public sealed class CityPulse
{
    /// <summary>Strop jisker.</summary>
    public const int MaxSparks = 320;

    /// <summary>Strop „naskočení".</summary>
    public const int MaxPops = 96;

    /// <summary>Jak dlouho žije jiskra (s).</summary>
    public const float SparkLife = 1.05f;

    /// <summary>Jak dlouho trvá naskočení (s).</summary>
    public const float PopLife = 0.5f;

    /// <summary>Kolik jisker vyletí z jednoho dokončeného cyklu výroby.</summary>
    public const int SparksPerCycle = 3;

    private const float SparkRise = 34f;
    private const float SparkGravity = 46f;
    private const int TileSize = BuildingGeometry.TileSize;

    private readonly GameContent _content;
    private readonly Random _random;
    private readonly Spark[] _sparks = new Spark[MaxSparks];
    private readonly Pop[] _pops = new Pop[MaxPops];

    public CityPulse(GameContent content, int seed = 0x9015E)
    {
        _content = content;
        _random = new Random(seed);
    }

    /// <summary>Vypnuto přístupnostní volbou „omezit pohyb".</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Živých jisker.</summary>
    public int SparkCount { get; private set; }

    /// <summary>Živých naskočení.</summary>
    public int PopCount { get; private set; }

    /// <summary>Spustí efekt pro jednu událost simulace (ostatní druhy přejde).</summary>
    public void Spawn(in VisualEvent visualEvent)
    {
        if (!Enabled)
        {
            return;
        }

        float centerX = (visualEvent.X + 0.5f) * TileSize;
        float centerY = (visualEvent.Y + 0.5f) * TileSize;
        switch (visualEvent.Kind)
        {
            case VisualEventKind.Produced:
                // Hrst jisker místo jedné: jedna tečka vypadá jako chyba vykreslení.
                var color = ResourceColor(visualEvent.ResourceIndex);
                for (int i = 0; i < SparksPerCycle; i++)
                {
                    AddSpark(centerX, centerY, color);
                }

                break;

            case VisualEventKind.BuildingPlaced:
                AddPop(centerX, centerY, TileSize * 1.3f, new Rgba(235, 226, 200), debris: 7);
                break;

            case VisualEventKind.BuildingUpgraded:
                AddPop(centerX, centerY, TileSize * 1.5f, new Rgba(150, 220, 255), debris: 5);
                for (int i = 0; i < 4; i++)
                {
                    AddSpark(centerX, centerY, new Rgba(180, 235, 255)); // vylepšení stoupá vzhůru
                }

                break;

            case VisualEventKind.BuildingMerged:
                // Sloučení zabírá 2×2, takže i záblesk musí být přes celý blok.
                float blockX = centerX + TileSize * 0.5f;
                float blockY = centerY + TileSize * 0.5f;
                AddPop(blockX, blockY, TileSize * 2.6f, new Rgba(255, 214, 120), debris: 12);
                for (int i = 0; i < 8; i++)
                {
                    AddSpark(blockX, blockY, new Rgba(255, 226, 150));
                }

                break;

            case VisualEventKind.RoadBuilt:
                // Silnice si nezaslouží prstenec — jen obláček prachu.
                AddPop(centerX, centerY, TileSize * 0.55f, new Rgba(215, 210, 195), debris: 4);
                break;

            case VisualEventKind.MilestoneReached:
                // Pulz celé civilizace: široký prstenec z těžiště města (ohňostroj hraje nahoře).
                AddPop(centerX, centerY, TileSize * 14f, new Rgba(255, 226, 150), debris: 0);
                for (int i = 0; i < 14; i++)
                {
                    AddSpark(centerX, centerY, new Rgba(255, 214, 120));
                }

                break;
        }
    }

    /// <summary>Posune efekty a odklidí dožilé.</summary>
    public void Update(float dt)
    {
        for (int i = SparkCount - 1; i >= 0; i--)
        {
            _sparks[i].Age += dt;
            if (_sparks[i].Age >= SparkLife)
            {
                _sparks[i] = _sparks[--SparkCount];
            }
        }

        for (int i = PopCount - 1; i >= 0; i--)
        {
            _pops[i].Age += dt;
            if (_pops[i].Age >= PopLife)
            {
                _pops[i] = _pops[--PopCount];
            }
        }
    }

    /// <summary>Kreslí ve světových pixelech.</summary>
    public void Paint(IQuadSink sink)
    {
        for (int i = 0; i < SparkCount; i++)
        {
            ref readonly var spark = ref _sparks[i];
            float t = spark.Age / SparkLife;

            // Balistický oblouk: jiskra vyletí, zpomalí a začne padat.
            float height = spark.Rise * t - SparkGravity * t * t * 0.5f;
            float x = spark.OriginX + spark.Drift * t;
            float y = spark.OriginY - height;

            // „Lupnutí" do plné velikosti, pak scvrknutí.
            float pop = t < 0.12f ? t / 0.12f : 1f;
            float shrink = 1f - MathF.Max(0f, (t - 0.5f) / 0.5f) * 0.75f;
            float size = 5f * pop * shrink;
            float alpha = t < 0.7f ? 1f : 1f - (t - 0.7f) / 0.3f;

            // Měkké halo pod ostrým jádrem — dva obdélníky.
            float halo = size * 2.1f;
            sink.Fill(new RectI((int)(x - halo / 2f), (int)(y - halo / 2f), (int)halo, (int)halo), spark.Color * (alpha * 0.22f));

            float core = size * (0.85f + MathF.Sin(spark.Spin + spark.Age * 18f) * 0.15f);
            sink.Fill(
                new RectI((int)(x - core / 2f), (int)(y - core / 2f), Math.Max(1, (int)core), Math.Max(1, (int)core)),
                Rgba.Lerp(spark.Color, Rgba.White, 0.35f) * alpha);
        }

        for (int i = 0; i < PopCount; i++)
        {
            ref readonly var pop = ref _pops[i];
            float t = pop.Age / PopLife;
            float ease = 1f - (1f - t) * (1f - t); // rychle ven, pak dojezd
            float alpha = 1f - t;

            // Bílý záblesk v prvním okamžiku — oko ho zaregistruje dřív než tvar.
            if (t < 0.22f)
            {
                float flash = pop.Size * 0.55f * (1f - t / 0.22f);
                sink.Fill(
                    new RectI((int)(pop.CenterX - flash / 2f), (int)(pop.CenterY - flash / 2f), (int)flash, (int)flash),
                    Rgba.White * (0.6f * (1f - t / 0.22f)));
            }

            float size = pop.Size * (0.35f + ease * 0.95f);
            Ring(pop.CenterX, pop.CenterY, size * 0.5f, pop.Color * alpha, sink);

            // Prach: pár úlomků do stran, které padají — prstenec sám je moc čistý.
            for (int d = 0; d < pop.Debris; d++)
            {
                float angle = pop.Seed + d * MathF.PI * 2f / pop.Debris;
                float distance = pop.Size * 0.35f * ease;
                float fall = pop.Size * 0.30f * t * t;
                float dustX = pop.CenterX + MathF.Cos(angle) * distance;
                float dustY = pop.CenterY + MathF.Sin(angle) * distance * 0.55f + fall;
                float dustSize = Math.Max(1f, 3f * (1f - t));
                sink.Fill(new RectI((int)dustX, (int)dustY, (int)dustSize, (int)dustSize), pop.Color * (alpha * 0.8f));
            }
        }
    }

    /// <summary>Prstenec ze čtyř obdélníků — levnější než kruh a v pixel artu vypadá líp.</summary>
    private static void Ring(float centerX, float centerY, float radius, Rgba color, IQuadSink sink)
    {
        const int thickness = 2;
        int size = (int)(radius * 2f);
        int left = (int)(centerX - radius);
        int top = (int)(centerY - radius);
        sink.Fill(new RectI(left, top, size, thickness), color);
        sink.Fill(new RectI(left, top + size - thickness, size, thickness), color);
        sink.Fill(new RectI(left, top, thickness, size), color);
        sink.Fill(new RectI(left + size - thickness, top, thickness, size), color);
    }

    private Rgba ResourceColor(int resourceIndex) =>
        resourceIndex >= 0 && resourceIndex < _content.Resources.Count
            ? _content.Resources[resourceIndex].MapColor.ToRgba()
            : Rgba.White;

    private void AddSpark(float originX, float originY, Rgba color)
    {
        if (SparkCount == MaxSparks)
        {
            SparkCount--; // pool plný → nejstarší ustoupí, nová jiskra je zajímavější
        }

        _sparks[SparkCount++] = new Spark
        {
            OriginX = originX,
            OriginY = originY,
            Drift = ((float)_random.NextDouble() - 0.5f) * 34f,
            Rise = SparkRise * (0.75f + (float)_random.NextDouble() * 0.6f),
            Spin = (float)_random.NextDouble() * MathF.PI * 2f,
            Color = color,
        };
    }

    private void AddPop(float centerX, float centerY, float size, Rgba color, int debris)
    {
        if (PopCount == MaxPops)
        {
            PopCount--;
        }

        _pops[PopCount++] = new Pop
        {
            CenterX = centerX,
            CenterY = centerY,
            Size = size,
            Debris = debris,
            Seed = (float)_random.NextDouble() * MathF.PI * 2f,
            Color = color,
        };
    }

    private struct Spark
    {
        public float OriginX;
        public float OriginY;
        public float Age;
        public float Drift;
        public float Rise;
        public float Spin;
        public Rgba Color;
    }

    private struct Pop
    {
        public float CenterX;
        public float CenterY;
        public float Age;
        public float Size;
        public int Debris;
        public float Seed;
        public Rgba Color;
    }
}
