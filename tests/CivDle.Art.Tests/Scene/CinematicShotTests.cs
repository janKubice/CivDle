using System.Numerics;
using CivDle.Core.Sim;
using CivDle.Logic.Capture;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Filmové záběry traileru: kamera jede plynule od začátku do konce,
/// časosběr dne běží stálou rychlostí a přes půlnoc, zrychlené město dostane
/// přesně tolik tiků, kolik odpovídá času — a seznam záběrů sedí na takty
/// hudby.
/// </summary>
public sealed class CinematicShotTests
{
    private static readonly StoreShot Setup = new("test", ShotSubject.City, Minutes: 1, Zoom: 3f, Seed: 1, Hud: false);

    [Fact]
    public void TheCameraStartsAndEndsWhereTheShotSays()
    {
        var shot = new CinematicShot("x", Setup, 4.0, ZoomFrom: 4f, ZoomTo: 0.5f, PanFrom: new(-3f, 2f), PanTo: new(5f, -1f));

        var (startPan, startZoom) = shot.CameraAt(0);
        var (endPan, endZoom) = shot.CameraAt(shot.FrameCount - 1);

        Assert.Equal(4f, startZoom, 3);
        Assert.Equal(0.5f, endZoom, 3);
        Assert.Equal(new Vector2(-3f, 2f), startPan);
        Assert.True(Vector2.Distance(new Vector2(5f, -1f), endPan) < 1e-4f);
    }

    [Fact]
    public void TheZoomMovesSmoothlyAndOneWay()
    {
        var shot = new CinematicShot("x", Setup, 3.0, ZoomFrom: 3.6f, ZoomTo: 0.4f, PanFrom: Vector2.Zero, PanTo: Vector2.Zero);
        float previous = float.MaxValue;
        float biggestStep = 0f;
        for (int frame = 0; frame < shot.FrameCount; frame++)
        {
            float zoom = shot.CameraAt(frame).Zoom;
            Assert.True(zoom <= previous + 1e-6f, $"snímek {frame}: zoom se vrátil ({zoom} po {previous})");
            if (frame > 0)
            {
                // Logaritmicky: poměr sousedních snímků, ne rozdíl, je malý a stejnoměrný.
                biggestStep = MathF.Max(biggestStep, MathF.Abs(MathF.Log(previous / zoom)));
            }

            previous = zoom;
        }

        Assert.True(biggestStep < 0.03f, $"skok přiblížení {biggestStep} na snímek je trhnutí");
    }

    [Fact]
    public void TheTimeLapseRunsThroughMidnightAtAnEvenPace()
    {
        var shot = new CinematicShot("x", Setup, 2.0, 3f, 3f, Vector2.Zero, Vector2.Zero, DayFrom: 0.9, DayTo: 1.1);

        Assert.True(shot.IsTimeLapse);
        Assert.Equal(0.9, shot.TimeOfDayAt(0)!.Value, 6);
        Assert.Equal(0.1, shot.TimeOfDayAt(shot.FrameCount - 1)!.Value, 6);
        double middle = shot.TimeOfDayAt((shot.FrameCount - 1) / 2)!.Value;
        Assert.True(middle > 0.99 || middle < 0.01, $"polovina časosběru má být kolem půlnoci, je {middle}");

        var still = new CinematicShot("y", Setup, 2.0, 3f, 3f, Vector2.Zero, Vector2.Zero);
        Assert.False(still.IsTimeLapse);
        Assert.Null(still.TimeOfDayAt(10));
    }

    [Fact]
    public void AFasterCityGetsExactlyItsTicks()
    {
        var shot = new CinematicShot("x", Setup, 5.0, 3f, 3f, Vector2.Zero, Vector2.Zero, SimSpeed: 3f);
        int ticks = 0;
        for (int frame = 0; frame < shot.FrameCount; frame++)
        {
            ticks += shot.TicksBeforeFrame(frame);
        }

        int expected = (int)((shot.FrameCount - 1) * (double)Simulation.TicksPerSecond * 3 / VideoTiming.Fps);
        Assert.Equal(expected, ticks);
    }

    [Fact]
    public void TheTrailerShotsFitTheMusicBars()
    {
        Assert.NotEmpty(CinematicShots.Trailer);
        Assert.Equal(CinematicShots.Trailer.Count, CinematicShots.Trailer.Select(shot => shot.Name).Distinct().Count());
        foreach (var shot in CinematicShots.Trailer)
        {
            double bars = (shot.Seconds - CinematicShots.Handle) / CinematicShots.BarSeconds;
            Assert.Equal(Math.Round(bars), bars, 6);
            Assert.False(shot.Setup.Hud, $"{shot.Name}: trailer je bez HUD");
            Assert.True(shot.ZoomFrom > 0f && shot.ZoomTo > 0f, shot.Name);
        }

        // Hudba má 36 taktů a záběry ji pokryjí celou (logo leží přes konec finále).
        Assert.Equal(36, CinematicShots.TotalBars);
    }
}
