using CivDle.Logic.Primitives;

namespace CivDle.Art.Scene;

/// <summary>
/// Dávky částic — třísky po kliku, prach dopadu nové stavby, hlína po
/// přetvoření krajiny (převod MonoGame <c>Effects.ParticleSystem</c>).
/// Čistě vizuální, simulace o nich neví.
///
/// <para>Pevný bazén struktur bez alokací (living-map.md: pooling, strop na
/// počet); mrtvá částice se odstraní prohozením s poslední živou. Náhoda je
/// ze seedu — MonoGame bral sdílenou <c>Random.Shared</c>.</para>
/// </summary>
public sealed class BurstParticles
{
    /// <summary>Nejvíc částic naráz; další dávka se ořízne.</summary>
    public const int MaxParticles = 256;

    /// <summary>Tíže (světové pixely za s²) — třísky vystříknou a padají.</summary>
    public const float Gravity = 380f;

    private readonly Particle[] _particles = new Particle[MaxParticles];
    private readonly Random _random;

    public BurstParticles(int seed = 0x5EED) => _random = new Random(seed);

    /// <summary>
    /// Mají částice vůbec vznikat? Vypíná je přístupnostní volba „omezit pohyb" —
    /// řeší se to tady, ne u každého volání, aby nešlo někde zapomenout.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Kolik částic je živých.</summary>
    public int Count { get; private set; }

    /// <summary>Vystřelí dávku z bodu do náhodných směrů (světové pixely, barva jako v MonoGame).</summary>
    public void SpawnBurst(float centerX, float centerY, Rgba color, int count, float minSpeed, float maxSpeed)
    {
        if (!Enabled)
        {
            return;
        }

        for (int i = 0; i < count && Count < MaxParticles; i++)
        {
            float angle = (float)_random.NextDouble() * MathF.PI * 2f;
            float speed = minSpeed + (float)_random.NextDouble() * (maxSpeed - minSpeed);
            _particles[Count++] = new Particle
            {
                X = centerX,
                Y = centerY,

                // Mírný vzestupný bias, ať to „vystříkne" nahoru a padá tíží.
                VelocityX = MathF.Cos(angle) * speed,
                VelocityY = MathF.Sin(angle) * speed - maxSpeed * 0.4f,
                Life = 0.45f + (float)_random.NextDouble() * 0.35f,
                Size = 2.5f + (float)_random.NextDouble() * 2.5f,
                Color = color,
            };
        }
    }

    /// <summary>Posune částice a odklidí dožilé.</summary>
    public void Update(float dt)
    {
        for (int i = Count - 1; i >= 0; i--)
        {
            ref var particle = ref _particles[i];
            particle.Age += dt;
            if (particle.Age >= particle.Life)
            {
                _particles[i] = _particles[--Count];
                continue;
            }

            particle.VelocityY += Gravity * dt;
            particle.X += particle.VelocityX * dt;
            particle.Y += particle.VelocityY * dt;
        }
    }

    /// <summary>Kreslí ve světových pixelech; s věkem blednou.</summary>
    public void Paint(IQuadSink sink)
    {
        for (int i = 0; i < Count; i++)
        {
            ref readonly var particle = ref _particles[i];
            float alpha = 1f - particle.Age / particle.Life;
            int size = (int)particle.Size;
            sink.Fill(
                new RectI((int)(particle.X - size * 0.5f), (int)(particle.Y - size * 0.5f), size, size),
                particle.Color * alpha);
        }
    }

    private struct Particle
    {
        public float X;
        public float Y;
        public float VelocityX;
        public float VelocityY;
        public float Age;
        public float Life;
        public float Size;
        public Rgba Color;
    }
}
