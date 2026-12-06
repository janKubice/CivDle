using CivDle.Core.Content;
using CivDle.Logic.Audio;
using Xunit;

namespace CivDle.Art.Tests.Audio;

/// <summary>
/// Plán hudby: jinde hraje jiná skladba, po dohrání přijde ticho a pak znovu.
/// </summary>
public sealed class MusicScheduleTests
{
    private static readonly MusicCatalog Catalog = new(
        new[]
        {
            new MusicTrackDef("menu", "music/menu.ogg", MusicCatalog.MenuContext),
            new MusicTrackDef("home", "music/home.ogg", "home"),
            new MusicTrackDef("dune", "music/dune.ogg", "dune"),
        },
        volume: 0.5, fadeSeconds: 3, silenceMinSeconds: 20, silenceMaxSeconds: 40);

    [Fact]
    public void EachPlaceHasItsOwnTrackAndASwitchStartsItRightAway()
    {
        var schedule = new MusicSchedule(Catalog, 1);

        Assert.True(schedule.SetContext(MusicCatalog.MenuContext));
        Assert.Equal("menu", schedule.Track!.Id);
        Assert.True(schedule.SetContext("dune"));
        Assert.Equal("dune", schedule.Track!.Id);
        Assert.False(schedule.SetContext("dune"));
    }

    [Fact]
    public void AWorldWithoutItsOwnTrackKeepsTheHomeMusicPlaying()
    {
        var schedule = new MusicSchedule(Catalog, 1);
        schedule.SetContext("home");

        // Xeno nemá vlastní skladbu: hraje hudba Domoviny a nezačíná znovu.
        Assert.False(schedule.SetContext("xeno"));
        Assert.Equal("home", schedule.Track!.Id);
    }

    [Fact]
    public void AfterTheTrackEndsComesSilenceAndThenTheTrackAgain()
    {
        var schedule = new MusicSchedule(Catalog, 7);
        schedule.SetContext("home");
        schedule.TrackEnded();

        Assert.True(schedule.InSilence);
        Assert.False(schedule.Update(19.9f), "ticho trvá aspoň nejkratší dobu z dat");

        bool restarted = false;
        for (int i = 0; i < 25 && !restarted; i++)
        {
            restarted = schedule.Update(1f);
        }

        Assert.True(restarted, "po nejdelším tichu z dat hraje skladba znovu");
        Assert.False(schedule.InSilence);
    }

    [Fact]
    public void GoingSomewhereElseEndsTheSilenceAtOnce()
    {
        var schedule = new MusicSchedule(Catalog, 3);
        schedule.SetContext("home");
        schedule.TrackEnded();

        Assert.True(schedule.SetContext("dune"));
        Assert.False(schedule.InSilence);
    }

    [Fact]
    public void APlaceWithoutMusicIsSilent()
    {
        var schedule = new MusicSchedule(Catalog, 1);

        schedule.SetContext(MusicCatalog.GalaxyContext);

        Assert.Null(schedule.Track);
    }
}
