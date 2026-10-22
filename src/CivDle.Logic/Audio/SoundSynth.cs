using CivDle.Core.Content;

namespace CivDle.Logic.Audio;

/// <summary>
/// Syntéza všech zvuků hry do vzorků (převod generátorů z MonoGame
/// <c>GameSounds</c>, <c>AmbientMusic</c>, <c>AmbientSoundscape</c>
/// a <c>SpatialSoundscape</c>): žádné audio assety („no balast"), jen pár
/// sinusů a šumu. Engine vzorky nahraje do klipu a přehraje.
///
/// <para>Čisté funkce bez zvukové karty — délka, bezešvost smyček
/// a determinismus se dají ověřit testem. Šum má pevný seed (u kulis ze
/// stabilního hashe ID, ne z <c>string.GetHashCode</c>, který se v .NET mění
/// s každým spuštěním).</para>
/// </summary>
public static class SoundSynth
{
    /// <summary>Vzorkovací kmitočet všech zvuků.</summary>
    public const int SampleRate = 22050;

    /// <summary>Délka hudební smyčky (frekvence jsou násobky 1/8 Hz → bezešvé).</summary>
    public const int PadLoopSeconds = 8;

    /// <summary>Délka smyčky kulisy (vlnobití je násobek 0,125 Hz → bezešvé).</summary>
    public const int AmbienceLoopSeconds = 4;

    /// <summary>Délka smyčky zvuku budov (celé sekundy, aby konce navazovaly bez lupnutí).</summary>
    public const int CityLoopSeconds = 2;

    /// <summary>Zesílení zvuků akcí a hudby na výstupu (jako převod do PCM v MonoGame).</summary>
    public const float EffectGain = 0.8f;

    /// <summary>Zesílení kulis — šum má být pozadí, ne popředí.</summary>
    public const float AmbienceGain = 0.6f;

    /// <summary>Zesílení zvuků budov.</summary>
    public const float CityGain = 0.7f;

    /// <summary>Hlasitosti zvuků akcí (MonoGame <c>GameSounds</c>).</summary>
    public const float ChopVolume = 0.35f, PlaceVolume = 0.5f, ChimeVolume = 0.4f, BellVolume = 0.35f;

    /// <summary>Hlasitost hudební smyčky.</summary>
    public const float MusicVolume = 0.55f;

    /// <summary>Rozptyl ladění zvuků akcí v oktávách (±): sto stejných seknutí zní jako stroj.</summary>
    public const float PitchSpread = 0.24f;

    /// <summary>Půltóny durové stupnice zvonohry — osm stupňů včetně horní oktávy.</summary>
    public static readonly int[] MajorScale = { 0, 2, 4, 5, 7, 9, 11, 12 };

    /// <summary>
    /// Ořízne vzorky do −1…1 a zesílí je (na místě) — tvar, ve kterém je engine
    /// nahraje do klipu beze změny.
    /// </summary>
    public static float[] Master(float[] data, float gain)
    {
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = Math.Max(-1f, Math.Min(1f, data[i])) * gain;
        }

        return data;
    }

    /// <summary>
    /// Náhodné přeladění zvuku akce jako násobek rychlosti přehrávání (2^oktávy).
    /// Zvonohra ho nepoužívá — rozladěná melodie by zněla falešně.
    /// </summary>
    /// <param name="unit">Náhodné číslo 0–1.</param>
    public static float PitchJitter(double unit) => MathF.Pow(2f, (float)(unit - 0.5) * PitchSpread);

    /// <summary>Krátký tlumený šum s rychlým dozvukem — „seknutí do dřeva".</summary>
    public static float[] Chop()
    {
        int samples = (int)(SampleRate * 0.09);
        var data = new float[samples];
        var rng = new Random(1234);
        float previous = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / SampleRate;
            float noise = (float)(rng.NextDouble() * 2 - 1);

            // Jednoduchý low-pass (průměr se sousedem) × exponenciální dozvuk.
            float filtered = (noise + previous) * 0.5f;
            previous = noise;
            data[i] = filtered * MathF.Exp(-t * 45f);
        }

        return data;
    }

    /// <summary>Klesající sinus s dozvukem — tlumené „žuch" stavby.</summary>
    public static float[] Thud()
    {
        int samples = (int)(SampleRate * 0.14);
        var data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / SampleRate;
            float frequency = MathF.Max(150f - 600f * t, 55f); // rychlý pokles do hloubky
            data[i] = MathF.Sin(2f * MathF.PI * frequency * t) * MathF.Exp(-t * 24f);
        }

        return data;
    }

    /// <summary>Zvonkohra: durový akord rozeznívaný zdola nahoru — jasné „ding" dobré zprávy.</summary>
    public static float[] Chime()
    {
        int samples = (int)(SampleRate * 0.55);
        var data = new float[samples];
        float[] freqs = { 523.25f, 659.25f, 783.99f };
        float[] delays = { 0f, 0.06f, 0.12f };
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / SampleRate;
            float value = 0f;
            for (int n = 0; n < freqs.Length; n++)
            {
                float td = t - delays[n];
                if (td > 0f)
                {
                    value += MathF.Sin(2f * MathF.PI * freqs[n] * td) * MathF.Exp(-td * 6.5f);
                }
            }

            data[i] = value / freqs.Length;
        }

        return data;
    }

    /// <summary>Kmitočet stupně zvonohry podle dat (základ × durová stupnice).</summary>
    public static float BellFrequency(CarillonConfig config, int degree) =>
        (float)(config.BaseFrequency * Math.Pow(2, MajorScale[Math.Max(0, Math.Min(MajorScale.Length - 1, degree))] / 12.0));

    /// <summary>
    /// Zvon: základní tón plus nepřesná vyšší harmonická (2,76×, ne 3×) s dlouhým
    /// dozvukem — ta nepřesnost je celý rozdíl mezi zvonem a pípnutím.
    /// </summary>
    public static float[] Bell(float frequency, float seconds)
    {
        int samples = Math.Max(1, (int)(SampleRate * seconds));
        var data = new float[samples];
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / SampleRate;
            float body = MathF.Sin(2f * MathF.PI * frequency * t) * MathF.Exp(-t * 5.5f);
            float shine = MathF.Sin(2f * MathF.PI * frequency * 2.76f * t) * MathF.Exp(-t * 11f) * 0.4f;
            data[i] = (body + shine) * 0.7f;
        }

        return data;
    }

    /// <summary>
    /// Klidná hudební smyčka: tichý táhlý akord a-moll s pomalým vlnobitím.
    /// Bezešvá — všechny tóny i vlnobití mají celý počet cyklů za smyčku.
    /// </summary>
    public static float[] Pad()
    {
        int samples = SampleRate * PadLoopSeconds;
        var data = new float[samples];
        float[] freqs = { 110f, 130.5f, 164.75f }; // A2, C3, E3 na mřížce 1/8 Hz
        const float lfoHz = 0.125f;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / SampleRate;
            float chord = 0f;
            for (int n = 0; n < freqs.Length; n++)
            {
                chord += MathF.Sin(2f * MathF.PI * freqs[n] * t) + 0.35f * MathF.Sin(2f * MathF.PI * 2f * freqs[n] * t);
            }

            chord /= freqs.Length;
            float swell = 0.72f + 0.28f * MathF.Sin(2f * MathF.PI * lfoHz * t);
            data[i] = chord * swell * 0.20f;
        }

        return data;
    }

    /// <summary>
    /// Kulisa z dat: filtrovaný šum (vítr, déšť, příboj) plus táhlý tón pod
    /// pomalým vlnobitím; konec se prolne do začátku, protože šum sám bezešvý
    /// není. Syrový bílý šum zní jako porucha, ne jako příroda — proto dolní propust.
    /// </summary>
    public static float[] Ambience(AmbienceDef def)
    {
        int samples = SampleRate * AmbienceLoopSeconds;
        var data = new float[samples];
        var random = new Random(StableHash(def.Id));
        float smoothed = 0f;
        for (int i = 0; i < samples; i++)
        {
            double time = i / (double)SampleRate;
            float white = (float)(random.NextDouble() * 2 - 1);
            smoothed += (white - smoothed) * 0.08f;
            double value = smoothed * def.NoiseLevel;
            if (def.ToneHz > 0)
            {
                value += Math.Sin(2 * Math.PI * def.ToneHz * time) * def.ToneLevel;
            }

            double pulse = def.PulseHz > 0 ? 0.75 + 0.25 * Math.Sin(2 * Math.PI * def.PulseHz * time) : 1.0;
            data[i] = (float)(value * pulse);
        }

        int blend = SampleRate / 4;
        for (int i = 0; i < blend; i++)
        {
            float t = i / (float)blend;
            data[i] = data[i] * t + data[samples - blend + i] * (1 - t);
        }

        return data;
    }

    /// <summary>
    /// Smyčka druhu zvuku budov — pár sinusů a šumu, a přitom jsou od sebe
    /// poznat. Rytmus má celý počet period za smyčku, jinak by na švu lupalo.
    /// </summary>
    public static float[] CityLoop(SoundLoop loop)
    {
        int samples = SampleRate * CityLoopSeconds;
        var data = new float[samples];
        var rng = new Random(1337 + (int)loop);
        float previous = 0f;
        const float tau = 2f * MathF.PI;
        for (int i = 0; i < samples; i++)
        {
            float t = (float)i / SampleRate;
            float cycle = t / CityLoopSeconds;
            float noise = (float)((rng.NextDouble() * 2) - 1);
            float filtered = (noise + previous) * 0.5f;
            previous = noise;
            data[i] = loop switch
            {
                SoundLoop.Mill => (MathF.Sin(tau * 2 * cycle) * 0.35f * MathF.Sin(tau * 92f * t)) + (filtered * 0.10f),
                SoundLoop.Forge => (MathF.Sin(tau * 58f * t) * 0.30f) + (filtered * 0.22f * (0.6f + (0.4f * MathF.Sin(tau * cycle)))),
                SoundLoop.Water => filtered * 0.30f * (0.7f + (0.3f * MathF.Sin(tau * cycle))),
                SoundLoop.Market => (filtered * 0.22f) + (MathF.Sin(tau * 210f * t) * 0.05f),
                _ => (MathF.Sin(tau * 4 * cycle) * 0.28f * MathF.Sin(tau * 140f * t)) + (filtered * 0.08f),
            };
        }

        return data;
    }

    /// <summary>FNV-1a — stejný seed šumu v každém spuštění (na rozdíl od <c>string.GetHashCode</c>).</summary>
    public static int StableHash(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in text)
            {
                hash = (hash ^ c) * 16777619;
            }

            return (int)hash;
        }
    }
}
