using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Audio;
using Xunit;

namespace CivDle.Art.Tests.Audio;

/// <summary>
/// Co a jak hlasitě zní (docs/unity/04-roadmapa.md F6): výběr kulisy podle
/// biomu a počasí, prolínání bez skoků, zvuk města kolem kamery a zvonohra,
/// která hraje melodii tón po tónu — engine potom jen nastaví zdroje.
/// </summary>
public sealed class AudioMixersTests
{
    private const int Forest = 3;
    private const int Rain = 1;

    [Fact]
    public void WeatherAmbienceWinsOverTheBiome()
    {
        var mixer = new AmbienceMixer(Defs());

        mixer.Update(0.1f, Forest, weatherIndex: -1);
        Assert.Equal(1, mixer.Active); // les

        mixer.Update(0.1f, Forest, Rain);
        Assert.Equal(0, mixer.Active); // déšť v lese je slyšet jako déšť

        mixer.Update(0.1f, biomeIndex: 9, weatherIndex: -1);
        Assert.Equal(2, mixer.Active); // kulisa „kdekoli"
    }

    [Fact]
    public void AmbienceFadesInsteadOfJumping()
    {
        var mixer = new AmbienceMixer(Defs());

        mixer.Update(0.3f, Forest, -1);
        float step = 0.3f / AmbienceMixer.FadeSecondsPerUnit;
        Assert.Equal(step, mixer.VolumeOf(1), 4);

        // Dál roste jen ke hlasitosti z dat, ne přes ni.
        for (int i = 0; i < 40; i++)
        {
            mixer.Update(0.1f, Forest, -1);
        }

        Assert.Equal(0.4f, mixer.VolumeOf(1), 4);

        // Začne pršet: les se ztiší postupně, déšť naběhne.
        mixer.Update(0.3f, Forest, Rain);
        Assert.Equal(0.4f - step, mixer.VolumeOf(1), 4);
        Assert.Equal(step, mixer.VolumeOf(0), 4);

        mixer.Stop();
        Assert.Equal(-1, mixer.Active);
        Assert.Equal(0f, mixer.VolumeOf(0));
        Assert.Equal(0f, mixer.VolumeOf(1));
    }

    [Fact]
    public void TheCityIsHeardAroundTheCameraAndFadesIn()
    {
        var (sim, content) = SpatialMixTests.Scene();
        int sawmill = SpatialMixTests.Sounding(content, SoundLoop.Mill);
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuildingFree(sawmill, 2, 2));
        var mixer = new CityAudioMixer(content);

        // První snímek hned spočítá, co je slyšet, ale hlasitost se jen rozjede.
        mixer.Update(0.05f, sim, 0, 0, 10, 10, 2, 2);
        Assert.Equal(0.05f * CityAudioMixer.FadePerSecond, mixer.VolumeOf(SoundLoop.Mill), 4);
        Assert.Equal(0f, mixer.VolumeOf(SoundLoop.Forge));

        for (int i = 0; i < 40; i++)
        {
            mixer.Update(0.05f, sim, 0, 0, 10, 10, 2, 2);
        }

        float near = mixer.VolumeOf(SoundLoop.Mill);
        Assert.True(near > 0.05f, $"pila u kamery zní jen {near}");

        // Kamera odjede daleko: pila se plynule ztiší.
        for (int i = 0; i < 40; i++)
        {
            mixer.Update(0.05f, sim, 300, 300, 310, 310, 305, 305);
        }

        Assert.Equal(0f, mixer.VolumeOf(SoundLoop.Mill), 4);

        mixer.Stop();
        Assert.Equal(0f, mixer.VolumeOf(SoundLoop.Mill));
    }

    [Fact]
    public void TheCarillonPlaysNoteAfterNoteNotAChord()
    {
        var sounds = new RecordingSounds();
        var player = new CarillonPlayer(sounds, noteSeconds: 0.5);
        var (sim, _) = SpatialMixTests.Scene();
        player.Resync(sim);

        player.Play(new[] { 0, Carillon.Rest, 4 });
        Assert.True(player.IsPlaying);

        player.Update(0.0, sim); // první tón hned
        Assert.Equal(new[] { "bell0" }, sounds.Played);
        Assert.Equal(1, player.CurrentNote);
        Assert.Equal(0, player.SoundingNote);

        player.Update(0.3, sim);
        Assert.Single(sounds.Played);
        Assert.Equal(0, player.SoundingNote);

        player.Update(0.3, sim); // pauza je tón jako každý jiný, jen mlčí
        Assert.Equal(1, player.SoundingNote);
        player.Update(0.5, sim);
        Assert.Equal(new[] { "bell0", "bell-1", "bell4" }, sounds.Played);
        Assert.False(player.IsPlaying);
        Assert.Equal(-1, player.CurrentNote);

        // Poslední tón dozní celou svou délku — editor ho zvýrazní taky.
        Assert.Equal(2, player.SoundingNote);
        player.Update(0.5, sim);
        Assert.Equal(-1, player.SoundingNote);
    }

    [Fact]
    public void AFestivalRingsTheTownTuneButALoadedGameStaysQuiet()
    {
        var sounds = new RecordingSounds();
        var player = new CarillonPlayer(sounds, noteSeconds: 0.5);
        var (sim, content) = SpatialMixTests.Scene();
        Assert.True(content.Carillon.IsEnabled);
        Assert.Equal(PlacementResult.Ok, sim.TryPlaceBuildingFree(content.Carillon.BuildingIndex, 4, 4));
        sim.DebugFillStorages();
        Assert.True(sim.TryStartBoost());
        Assert.Equal(1, sim.CarillonRings);

        // Načtená hra: slavnost proběhla dřív, než hráč přišel — žádná melodie.
        player.Resync(sim);
        player.Update(0.0, sim);
        Assert.Empty(sounds.Played);

        // Nová slavnost (počítadlo se pohne): melodie města od začátku.
        var fresh = new CarillonPlayer(sounds, noteSeconds: 0.5);
        fresh.Update(0.0, sim);
        Assert.True(fresh.IsPlaying);
        Assert.Equal($"bell{sim.Carillon[0]}", sounds.Played[0]);
    }

    /// <summary>Déšť (počasí), les (biom) a kulisa „kdekoli" — v tomhle pořadí.</summary>
    private static IReadOnlyList<AmbienceDef> Defs() => new[]
    {
        new AmbienceDef("rain", Array.Empty<int>(), new[] { Rain }, 0.6, 0, 0, 0, 0.5),
        new AmbienceDef("forest", new[] { Forest }, Array.Empty<int>(), 0.3, 0, 0, 0.25, 0.4),
        new AmbienceDef("plains", Array.Empty<int>(), Array.Empty<int>(), 0.2, 0, 0, 0, 0.3),
    };
}
