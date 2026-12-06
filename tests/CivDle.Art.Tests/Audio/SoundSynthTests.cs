using CivDle.Core.Content;
using CivDle.Logic.Audio;
using Xunit;

namespace CivDle.Art.Tests.Audio;

/// <summary>
/// Syntéza zvuků bez zvukové karty (docs/unity/04-roadmapa.md F6): hra nevozí
/// žádné audio soubory, takže „jak to zní" je kód — a ten se dá ověřit.
/// Hlídá se rozsah (nic nepřebudí), délka, determinismus (stejný šum v každém
/// spuštění) a bezešvost smyček, které lupat nesmí.
/// </summary>
public sealed class SoundSynthTests
{
    [Fact]
    public void EveryEffectHasSoundWithinRange()
    {
        foreach (var (name, data) in new[]
        {
            ("chop", SoundSynth.Chop()),
            ("thud", SoundSynth.Thud()),
            ("chime", SoundSynth.Chime()),
            ("bell", SoundSynth.Bell(523.25f, 0.45f)),
        })
        {
            Assert.True(data.Length > SoundSynth.SampleRate / 20, $"{name} je moc krátký");
            Assert.All(data, sample => Assert.InRange(sample, -1f, 1f));
            Assert.True(Peak(data) > 0.05f, $"{name} mlčí");
        }
    }

    [Fact]
    public void CityLoopsHaveWholeSeconds()
    {
        foreach (SoundLoop loop in Enum.GetValues<SoundLoop>())
        {
            Assert.Equal(SoundSynth.SampleRate * SoundSynth.CityLoopSeconds, SoundSynth.CityLoop(loop).Length);
        }
    }

    [Fact]
    public void BuildingKindsSoundDifferentAndTheSameEveryTime()
    {
        var kinds = Enum.GetValues<SoundLoop>();
        for (int a = 0; a < kinds.Length; a++)
        {
            Assert.Equal(SoundSynth.CityLoop(kinds[a]), SoundSynth.CityLoop(kinds[a]));
            for (int b = a + 1; b < kinds.Length; b++)
            {
                Assert.NotEqual(SoundSynth.CityLoop(kinds[a]), SoundSynth.CityLoop(kinds[b]));
            }
        }
    }

    [Fact]
    public void AmbienceNoiseIsSeededByTheIdNotByTheRuntime()
    {
        // string.GetHashCode se v .NET mění s každým spuštěním — šum kulisy
        // by pak zněl při každém startu jinak a test by ho nechytil.
        Assert.Equal(unchecked((int)2166136261u), SoundSynth.StableHash(""));
        Assert.Equal(SoundSynth.StableHash("rain"), SoundSynth.StableHash("rain"));
        Assert.NotEqual(SoundSynth.StableHash("rain"), SoundSynth.StableHash("wind"));

        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        Assert.NotEmpty(content.Ambience);
        foreach (var def in content.Ambience)
        {
            var data = SoundSynth.Ambience(def);
            Assert.Equal(SoundSynth.SampleRate * SoundSynth.AmbienceLoopSeconds, data.Length);
            Assert.Equal(data, SoundSynth.Ambience(def));
            Assert.All(data, sample => Assert.InRange(sample, -1f, 1f));
        }
    }

    [Fact]
    public void AmbienceIsAQuietHumNotAHiss()
    {
        // Hráč slyšel „pořád nějaké šumění". Měřítko syčení: jak rychle se
        // signál mění ze vzorku na vzorek proti jeho síle (výšky = rychlé změny).
        // Dřívější vyhlazení (0,08) dávalo kolem 0,4; tiché hučení je pod 0,32.
        var content = new ContentLoader().LoadFrom(Path.Combine(AppContext.BaseDirectory, "data"));
        foreach (var def in content.Ambience)
        {
            var data = SoundSynth.Ambience(def);
            double power = 0, change = 0;
            for (int i = 1; i < data.Length; i++)
            {
                power += data[i] * (double)data[i];
                double step = data[i] - data[i - 1];
                change += step * step;
            }

            double hiss = Math.Sqrt(change / power);
            Assert.True(hiss < 0.32, $"kulisa {def.Id} syčí ({hiss:0.00})");
        }

        Assert.True(SoundSynth.AmbienceGain <= 0.3f, "kulisa je pozadí, ne popředí");
    }

    [Fact]
    public void TheCarillonPlaysAMajorScaleUpToTheOctave()
    {
        var config = new CarillonConfig(0, Array.Empty<int>(), BaseFrequency: 440, NoteSeconds: 0.45);

        Assert.Equal(440f, SoundSynth.BellFrequency(config, 0), 3);
        Assert.Equal(880f, SoundSynth.BellFrequency(config, 7), 3);
        Assert.Equal(440f * MathF.Pow(2f, 4f / 12f), SoundSynth.BellFrequency(config, 2), 3);

        // Mimo stupnici se nezasekne o výjimku, drží se na okraji.
        Assert.Equal(880f, SoundSynth.BellFrequency(config, 99), 3);
    }

    [Fact]
    public void MasteringClipsAndScalesInPlace()
    {
        var data = new[] { 2f, -3f, 0.5f };
        var mastered = SoundSynth.Master(data, 0.5f);

        Assert.Same(data, mastered);
        Assert.Equal(new[] { 0.5f, -0.5f, 0.25f }, mastered);
    }

    [Fact]
    public void PitchJitterStaysWithinASmallSpread()
    {
        Assert.Equal(1f, SoundSynth.PitchJitter(0.5), 4);
        float spread = MathF.Pow(2f, SoundSynth.PitchSpread / 2f);
        Assert.Equal(1f / spread, SoundSynth.PitchJitter(0), 4);
        Assert.Equal(spread, SoundSynth.PitchJitter(1), 4);
    }

    private static float Peak(float[] data)
    {
        float peak = 0f;
        foreach (float sample in data)
        {
            peak = Math.Max(peak, Math.Abs(sample));
        }

        return peak;
    }
}
