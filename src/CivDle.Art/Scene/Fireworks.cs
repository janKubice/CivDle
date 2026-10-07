using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Ohňostroj nad městem (převod MonoGame <c>FireworksRenderer</c>): světlice
/// vystoupá, praskne a rozsype se do jisker. Milníky se dřív hlásily jen
/// nápisem; ohňostroj je ten okamžik, kdy se hráč zastaví a kouká
/// (game-feel-wow.md). Kreslí se aditivně ve světě nad budovami.
///
/// <para>Dva pevné bazény bez alokací; když je plno, další salva se nespustí.
/// Náhoda je deterministická z <c>seed</c> (vlastní míchání bitů místo
/// <c>new Random</c> — žádná alokace ani při výbuchu).</para>
/// </summary>
public sealed class Fireworks
{
    /// <summary>Strop světlic ve vzduchu.</summary>
    public const int MaxShells = 12;

    /// <summary>Strop jisker.</summary>
    public const int MaxSparks = 420;

    /// <summary>Kolik světlic vyletí za jednu oslavu.</summary>
    public const int ShellsPerBurst = 5;

    /// <summary>Kolik jisker se rozletí z jedné světlice.</summary>
    public const int SparksPerShell = 26;

    /// <summary>Jak dlouho světlice stoupá (s).</summary>
    public const float ShellRiseSeconds = 0.9f;

    /// <summary>Jak dlouho jiskra hoří (s).</summary>
    public const float SparkLifeSeconds = 1.5f;

    private const float RiseHeight = 190f;
    private const float SpreadRadius = 260f;
    private const float SparkSpeed = 120f;
    private const float SparkGravity = 90f;

    /// <summary>Paleta salv. Pevná, ne náhodná — ohňostroj má vypadat naaranžovaně.</summary>
    private static readonly Rgba[] Palette =
    {
        new(255, 214, 110),
        new(255, 128, 140),
        new(150, 210, 255),
        new(190, 255, 170),
        new(220, 160, 255),
    };

    private readonly Shell[] _shells = new Shell[MaxShells];
    private readonly Spark[] _sparks = new Spark[MaxSparks];

    /// <summary>Vypnuto přístupnostní volbou „omezit pohyb".</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Světlic ve vzduchu (i čekajících na start).</summary>
    public int ShellCount { get; private set; }

    /// <summary>Hořících jisker.</summary>
    public int SparkCount { get; private set; }

    /// <summary>Lítá zrovna něco?</summary>
    public bool IsPlaying => ShellCount > 0 || SparkCount > 0;

    /// <summary>
    /// Odpálí salvu nad místem (obvykle těžiště města). Světlice startují se
    /// zpožděním, ne naráz — salva v jednom okamžiku vypadá jako chyba.
    /// </summary>
    public void Burst(float worldX, float worldY, int seed)
    {
        if (!Enabled)
        {
            return;
        }

        ulong state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 1;
        for (int i = 0; i < ShellsPerBurst && ShellCount < MaxShells; i++)
        {
            float angle = Next(ref state) * MathF.PI * 2f;
            float distance = Next(ref state) * SpreadRadius;
            _shells[ShellCount++] = new Shell
            {
                X = worldX + MathF.Cos(angle) * distance,
                Y = worldY + MathF.Sin(angle) * 0.5f * distance,
                Delay = i * 0.18f + Next(ref state) * 0.12f,
                Color = Palette[(int)(Next(ref state) * Palette.Length) % Palette.Length],
                Seed = state,
            };
        }
    }

    /// <summary>Posune světlice (vybuchnou na vrcholu) a jiskry.</summary>
    public void Update(float dt)
    {
        for (int i = ShellCount - 1; i >= 0; i--)
        {
            ref var shell = ref _shells[i];
            if (shell.Delay > 0f)
            {
                shell.Delay -= dt;
                continue;
            }

            shell.Age += dt;
            if (shell.Age >= ShellRiseSeconds)
            {
                Explode(shell);
                _shells[i] = _shells[--ShellCount];
            }
        }

        for (int i = SparkCount - 1; i >= 0; i--)
        {
            _sparks[i].Age += dt;
            if (_sparks[i].Age >= SparkLifeSeconds)
            {
                _sparks[i] = _sparks[--SparkCount];
            }
        }
    }

    /// <summary>Kreslí ve světových pixelech (aditivně).</summary>
    public void Paint(IQuadSink sink)
    {
        for (int i = 0; i < ShellCount; i++)
        {
            ref readonly var shell = ref _shells[i];
            if (shell.Delay > 0f)
            {
                continue;
            }

            float t = shell.Age / ShellRiseSeconds;
            float y = shell.Y - RiseHeight * (1f - (1f - t) * (1f - t)); // stoupání zpomaluje k vrcholu

            // Ohon za stoupající světlicí — bez něj by to byl jen poskakující bod.
            sink.Fill(new RectI((int)shell.X, (int)y, 2, 6), shell.Color * 0.75f);
        }

        for (int i = 0; i < SparkCount; i++)
        {
            ref readonly var spark = ref _sparks[i];
            float life = spark.Age / SparkLifeSeconds;
            float x = spark.X + spark.VelocityX * spark.Age;
            float y = spark.Y + spark.VelocityY * spark.Age + 0.5f * SparkGravity * spark.Age * spark.Age;

            // Dohasínání do ztracena; ke konci jiskra i zdrobní.
            float fade = 1f - life * life;
            int size = life < 0.6f ? 2 : 1;
            sink.Fill(new RectI((int)x, (int)y, size, size), spark.Color * fade);
        }
    }

    /// <summary>Zhasne všechno — po Vzestupu se starý svět nemá dosvítit nad novým.</summary>
    public void Clear()
    {
        ShellCount = 0;
        SparkCount = 0;
    }

    private void Explode(in Shell shell)
    {
        float centerY = shell.Y - RiseHeight;
        ulong state = shell.Seed ^ 0xD1B54A32D192ED03UL;
        for (int i = 0; i < SparksPerShell && SparkCount < MaxSparks; i++)
        {
            // Rovnoměrně po kruhu s drobným rozhozem — pravidelná hvězdice
            // vypadá uměle, čirá náhoda zas jako chuchvalec.
            float angle = MathF.PI * 2f * i / SparksPerShell + Next(ref state) * 0.25f;
            float speed = SparkSpeed * (0.55f + Next(ref state) * 0.65f);
            _sparks[SparkCount++] = new Spark
            {
                X = shell.X,
                Y = centerY,
                VelocityX = MathF.Cos(angle) * speed,
                VelocityY = MathF.Sin(angle) * 0.6f * speed,
                Color = shell.Color,
            };
        }
    }

    /// <summary>SplitMix64 → 0–1 (bez alokace, deterministické).</summary>
    private static float Next(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (z >> 40) / (float)(1UL << 24);
    }

    private struct Shell
    {
        public float X;
        public float Y;
        public float Age;
        public float Delay;
        public Rgba Color;
        public ulong Seed;
    }

    private struct Spark
    {
        public float X;
        public float Y;
        public float VelocityX;
        public float VelocityY;
        public float Age;
        public Rgba Color;
    }
}
