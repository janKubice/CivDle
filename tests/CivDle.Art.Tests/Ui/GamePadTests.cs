using System.Numerics;
using CivDle.Core.Config;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>
/// Ovladač (převod MonoGame <c>GamePadMapTests</c> a <c>RadialMenuTests</c>):
/// testuje se to, co by bylo s ovladačem v ruce hned poznat — mrtvá zóna
/// musí zabrat (levné sticky driftují), za ní se nesmí rozjet skokem, osa Y
/// musí sedět, spouště přibližovat správným směrem a kruhová nabídka vybírat
/// tu výseč, kam palec ukazuje. Bez připojeného ovladače — mapování je čistá
/// funkce stavu.
/// </summary>
public sealed class GamePadTests
{
    private static PadState Pad(
        Vector2 left = default,
        Vector2 right = default,
        float leftTrigger = 0f,
        float rightTrigger = 0f,
        PadButtons buttons = PadButtons.None) =>
        new(true, left, right, leftTrigger, rightTrigger, buttons);

    [Fact]
    public void ARestingStickIsIgnored()
    {
        Assert.Equal(Vector2.Zero, GamePadMap.ApplyDeadZone(new Vector2(0.1f, -0.05f)));
    }

    [Fact]
    public void MovementStartsGentlyBeyondTheDeadZone()
    {
        var justOver = GamePadMap.ApplyDeadZone(new Vector2(GamePadMap.DeadZone + 0.02f, 0f));

        Assert.True(justOver.Length() > 0f);
        Assert.True(justOver.Length() < 0.2f, $"Náběh je moc prudký: {justOver.Length():F2}.");
    }

    [Fact]
    public void FullDeflectionIsFullSpeed()
    {
        Assert.Equal(1f, GamePadMap.ApplyDeadZone(new Vector2(1f, 0f)).Length(), 3);
    }

    [Fact]
    public void PushingTheStickUpLooksUp()
    {
        Assert.True(GamePadMap.CameraMove(Pad(left: new Vector2(0f, 1f))).Y < 0f);
        Assert.True(GamePadMap.CameraMove(Pad(buttons: PadButtons.DPadUp)).Y < 0f, "kříž jako druhá cesta");
    }

    [Fact]
    public void DiagonalMovementIsNotFaster()
    {
        var move = GamePadMap.CameraMove(Pad(left: new Vector2(1f, 1f), buttons: PadButtons.DPadRight));

        Assert.True(move.Length() <= 1.001f, $"Šikmo se jede rychleji: {move.Length():F2}.");
    }

    [Fact]
    public void TheCursorMovesWithTheRightStick()
    {
        var move = GamePadMap.CursorMove(Pad(right: new Vector2(1f, 0f)), dt: 1f);

        Assert.Equal(GamePadMap.CursorPixelsPerSecond, move.X, 1);
        Assert.Equal(0f, move.Y, 3);
        Assert.True(GamePadMap.CursorMove(Pad(right: new Vector2(0f, 1f)), dt: 1f).Y < 0f, "stick nahoru = kurzor nahoru");
    }

    [Fact]
    public void TriggersZoomInOppositeDirections()
    {
        Assert.True(GamePadMap.ZoomFactor(Pad(rightTrigger: 1f), dt: 0.5f) > 1f, "Pravá spoušť má přibližovat.");
        Assert.True(GamePadMap.ZoomFactor(Pad(leftTrigger: 1f), dt: 0.5f) < 1f, "Levá spoušť má oddalovat.");
        Assert.Equal(1f, GamePadMap.ZoomFactor(Pad(), dt: 0.5f), 5);
    }

    [Fact]
    public void ADisconnectedPadDoesNothing()
    {
        var unplugged = new PadState(false, Vector2.One, Vector2.One, 1f, 0f, PadButtons.A | PadButtons.DPadUp);

        Assert.Equal(Vector2.Zero, GamePadMap.CameraMove(unplugged));
        Assert.Equal(Vector2.Zero, GamePadMap.CursorMove(unplugged, 1f));
        Assert.Equal(1f, GamePadMap.ZoomFactor(unplugged, 1f));
        Assert.False(GamePadMap.Confirm(unplugged));
    }

    [Fact]
    public void ButtonsMapToTheirActionsAndConfirmIsNotCancel()
    {
        Assert.True(GamePadMap.Confirm(Pad(buttons: PadButtons.A)));
        Assert.True(GamePadMap.Cancel(Pad(buttons: PadButtons.B)));
        Assert.True(GamePadMap.BuildMenu(Pad(buttons: PadButtons.Y)));
        Assert.True(GamePadMap.CycleBatch(Pad(buttons: PadButtons.X)));
        Assert.True(GamePadMap.Pause(Pad(buttons: PadButtons.Start)));

        // Tohle je ta chyba, po které hráč omylem bourá místo staví.
        Assert.False(GamePadMap.Cancel(Pad(buttons: PadButtons.A)));

        Assert.True(GamePadMap.WasPressed(Pad(buttons: PadButtons.A), Pad(), PadButtons.A));
        Assert.False(GamePadMap.WasPressed(Pad(buttons: PadButtons.A), Pad(buttons: PadButtons.A), PadButtons.A));
    }

    [Fact]
    public void TheStickPansTheCameraAndTriggersZoomToTheCentre()
    {
        var camera = new Camera2D();
        camera.SetViewport(1280, 720);
        camera.CenterOn(new Vector2(500f, 500f), 2f);
        var keys = new KeyMap(new PlayerProfile());
        var keyboard = new NoKeys();

        CameraControl.Update(camera, keys, keyboard, keyboard, 0.5f, pointerOverUi: false, Pad(left: new Vector2(1f, 0f)));
        Assert.True(camera.Position.X > 500f, "stick doprava posune kameru doprava");
        Assert.Equal(500f, camera.Position.Y, 2);

        var centre = camera.Position;
        CameraControl.Update(camera, keys, keyboard, keyboard, 0.5f, pointerOverUi: false, Pad(rightTrigger: 1f));
        Assert.True(camera.Zoom > 2f);
        Assert.Equal(centre.X, camera.Position.X, 1); // zoom ke středu obrazovky kameru neposune
    }

    [Fact]
    public void ARestingStickPicksNothing()
    {
        Assert.Equal(-1, RadialMenu.PickIndex(Vector2.Zero, 6));
        Assert.Equal(-1, RadialMenu.PickIndex(new Vector2(0.1f, 0.1f), 6));
        Assert.Equal(-1, RadialMenu.PickIndex(new Vector2(0, 1f), 0));
    }

    [Theory]
    [InlineData(0f, 1f, 0)]     // nahoru
    [InlineData(1f, 0f, 1)]     // doprava
    [InlineData(0f, -1f, 2)]    // dolů
    [InlineData(-1f, 0f, 3)]    // doleva
    public void TheStickPicksTheSliceItPointsAt(float x, float y, int expected)
    {
        Assert.Equal(expected, RadialMenu.PickIndex(new Vector2(x, y), 4));
    }

    [Fact]
    public void EverySliceIsReachableAndNoAngleFallsOutside()
    {
        var reached = new HashSet<int>();
        for (int degrees = 0; degrees < 360; degrees++)
        {
            double radians = degrees * Math.PI / 180.0;
            int picked = RadialMenu.PickIndex(new Vector2((float)Math.Sin(radians), (float)Math.Cos(radians)), 8);
            Assert.InRange(picked, 0, 7);
            reached.Add(picked);
        }

        Assert.Equal(8, reached.Count);
    }

    [Fact]
    public void HoldTheTriggerTiltAndReleaseToPick()
    {
        var fired = new List<string>();
        var menu = new RadialMenu();
        Assert.False(menu.IsOpen);
        menu.SetItems(new[]
        {
            new RadialItem("ui.build", "stavět", () => fired.Add("build")),
            new RadialItem("ui.road", "cesty", () => fired.Add("road")),
        });

        Assert.Equal(-1, menu.Update(Pad(leftTrigger: 1f, left: new Vector2(0f, -1f))));
        Assert.True(menu.IsOpen);
        Assert.Equal(1, menu.Selected); // dolů ze dvou = druhá

        Assert.Equal(1, menu.Update(Pad()));
        Assert.False(menu.IsOpen);
        Assert.Equal(new[] { "road" }, fired);

        // Puštění bez naklonění nic nespustí.
        menu.Update(Pad(leftTrigger: 1f));
        Assert.Equal(-1, menu.Update(Pad()));
        Assert.Single(fired);
    }

    private sealed class NoKeys : IKeyboardInput, IPointerInput
    {
        public Vector2 MousePosition => new(640f, 360f);

        public Vector2 MouseDelta => Vector2.Zero;

        public bool IsLeftDown => false;

        public bool IsRightDown => false;

        public bool IsMiddleDown => false;

        public int ScrollDelta => 0;

        public bool WasLeftPressed => false;

        public bool WasLeftReleased => false;

        public bool WasRightPressed => false;

        public bool WasRightReleased => false;

        public bool IsDown(GameKey key) => false;

        public bool WasPressed(GameKey key) => false;
    }
}
