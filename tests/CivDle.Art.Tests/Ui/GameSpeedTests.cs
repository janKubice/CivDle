using CivDle.Logic.Ui;
using Xunit;

namespace CivDle.Art.Tests.Ui;

/// <summary>
/// Rychlost hry z panelu rychlosti: přímá volba kroku (tlačítka, klávesy 1/2/3)
/// a mezerník, který se z pauzy vrátí na rychlost, u které hráč byl.
/// </summary>
public sealed class GameSpeedTests
{
    [Fact]
    public void TheFourStepsArePauseAndOneTwoFourTimes()
    {
        Assert.Equal(4, GameSpeed.StepCount);
        Assert.Equal(new[] { 0.0, 1.0, 2.0, 4.0 }, Enumerable.Range(0, GameSpeed.StepCount).Select(GameSpeed.MultiplierOf));
    }

    [Fact]
    public void AStepIsChosenDirectlyAndPauseReturnsToIt()
    {
        var speed = new GameSpeed();
        speed.SetStep(3);
        Assert.Equal(4.0, speed.Multiplier);

        speed.TogglePause();
        Assert.True(speed.IsPaused);
        speed.TogglePause();
        Assert.Equal(3, speed.Step);

        // Pauza tlačítkem si taky pamatuje, odkud se do ní šlo.
        speed.SetStep(2);
        speed.SetStep(0);
        speed.TogglePause();
        Assert.Equal(2.0, speed.Multiplier);
    }

    [Fact]
    public void AStepOutOfRangeIsClamped()
    {
        var speed = new GameSpeed();
        speed.SetStep(99);
        Assert.Equal(4.0, speed.Multiplier);
        speed.SetStep(-5);
        Assert.True(speed.IsPaused);
    }
}
