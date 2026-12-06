using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Core.Tests.Support;
using Xunit;

namespace CivDle.Core.Tests.Content;

/// <summary>
/// Hudba z <c>data/music.json</c>: skutečná data se načtou a každé místo hry
/// má skladbu; chybný soubor spadne při startu se srozumitelnou hláškou.
/// </summary>
public sealed class MusicCatalogTests : IDisposable
{
    private static readonly string[] Worlds = { "home", "dune", "frost", "archipelago", "forge", "gas_giant", "xeno" };

    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"civdle-music-{Guid.NewGuid():N}");

    public MusicCatalogTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "music"));
        File.WriteAllBytes(Path.Combine(_dir, "music", "a.ogg"), new byte[] { 1 });
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void TheRealMusicLoadsAndEveryPlaceHasItsOwnTrack()
    {
        var home = TestData.LoadRealContent();
        var worlds = home.Galaxy.Worlds.Select(w => w.Id).ToList();
        var music = MusicCatalog.Load(TestData.RealDataDirectory, worlds);

        Assert.NotNull(music.TrackFor(MusicCatalog.MenuContext));
        Assert.NotNull(music.TrackFor(MusicCatalog.GalaxyContext));
        foreach (string world in worlds)
        {
            Assert.Equal(world, music.TrackFor(world)!.Plays);
        }

        Assert.InRange(music.Volume, 0.1, 1.0);
        Assert.True(music.SilenceMaxSeconds >= music.SilenceMinSeconds);
    }

    [Fact]
    public void AWorldWithoutItsOwnTrackPlaysTheHomeMusic()
    {
        Write("""{ "schemaVersion": 1, "tracks": [ { "id": "h", "file": "music/a.ogg", "plays": "home" } ] }""");

        var music = MusicCatalog.Load(_dir, Worlds);

        Assert.Equal("h", music.TrackFor("dune")!.Id);
        Assert.Null(music.TrackFor(MusicCatalog.MenuContext));
    }

    [Fact]
    public void NoMusicFileMeansSilenceNotACrash()
    {
        Assert.Empty(MusicCatalog.Load(_dir, Worlds).Tracks);
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 1, "tracks": [ { "id": "x", "file": "music/a.ogg", "plays": "atlantis" } ] }""", "atlantis")]
    [InlineData("""{ "schemaVersion": 1, "tracks": [ { "id": "x", "file": "music/missing.ogg", "plays": "menu" } ] }""", "missing.ogg")]
    [InlineData("""{ "schemaVersion": 1, "tracks": [ { "id": "x", "file": "../a.ogg", "plays": "menu" } ] }""", "uvnitř složky dat")]
    [InlineData("""{ "schemaVersion": 1, "tracks": [ { "id": "x", "file": "music/a.ogg", "plays": "menu" }, { "id": "x", "file": "music/a.ogg", "plays": "home" } ] }""", "dvakrát")]
    [InlineData("""{ "schemaVersion": 1, "tracks": [ { "id": "x", "file": "music/a.ogg", "plays": "menu" }, { "id": "y", "file": "music/a.ogg", "plays": "menu" } ] }""", "dvě skladby")]
    [InlineData("""{ "schemaVersion": 1, "volume": 3, "tracks": [] }""", "volume")]
    [InlineData("""{ "schemaVersion": 1, "silenceSeconds": [ 50, 10 ], "tracks": [] }""", "silenceSeconds")]
    [InlineData("""{ "schemaVersion": 1, "fadeSeconds": 0, "tracks": [] }""", "fadeSeconds")]
    public void ABrokenMusicFileFailsAtStartupWithAClearMessage(string json, string mention)
    {
        Write(json);

        var error = Assert.Throws<ContentLoadException>(() => MusicCatalog.Load(_dir, Worlds));

        Assert.Contains(mention, error.Message);
    }

    [Fact]
    public void MusicVolumeIsItsOwnSettingAndStaysInRange()
    {
        Assert.InRange(new GameSettings().MusicVolume, 0.3f, 0.9f);
        Assert.Equal(1f, new GameSettings { MusicVolume = 5f }.SafeMusicVolume);
        Assert.Equal(0f, new GameSettings { MusicVolume = -1f }.SafeMusicVolume);
    }

    private void Write(string json) => File.WriteAllText(Path.Combine(_dir, "music.json"), json);
}
