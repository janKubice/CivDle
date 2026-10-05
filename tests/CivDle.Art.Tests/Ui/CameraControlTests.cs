using System.Numerics;
using CivDle.Core.Config;
using CivDle.Logic.Input;
using CivDle.Logic.Scene;
using Xunit;

namespace CivDle.Art.Tests;

/// <summary>Ovládání kamery hráčem (MonoGame <c>UpdateCamera</c>).</summary>
public sealed class CameraControlTests
{
    [Fact]
    public void KeysPanAtAConstantScreenSpeed()
    {
        var camera = NewCamera(zoom: 2f);
        var keyboard = new FakeKeyboard(GameKey.D);

        CameraControl.Update(camera, new KeyMap(new PlayerProfile()), keyboard, new FakePointer(), dt: 0.5f, pointerOverUi: false);

        // 700 px obrazovky za sekundu → 350 px za půl sekundy → 175 px světa při zoomu 2.
        Assert.Equal(175f, camera.Position.X, 3);
        Assert.Equal(0f, camera.Position.Y, 3);
    }

    [Fact]
    public void TheWheelZoomsTowardsTheCursorButNotOverTheUi()
    {
        var camera = NewCamera(zoom: 1f);
        var pointer = new FakePointer { ScrollDelta = 120, MousePosition = new Vector2(100f, 100f) };
        var underCursor = camera.ScreenToWorld(pointer.MousePosition);

        CameraControl.Update(camera, new KeyMap(new PlayerProfile()), new FakeKeyboard(), pointer, 0.016f, pointerOverUi: false);
        Assert.Equal(CameraControl.ZoomStep, camera.Zoom, 4);
        Assert.Equal(underCursor.X, camera.ScreenToWorld(pointer.MousePosition).X, 2);

        CameraControl.Update(camera, new KeyMap(new PlayerProfile()), new FakeKeyboard(), pointer, 0.016f, pointerOverUi: true);
        Assert.Equal(CameraControl.ZoomStep, camera.Zoom, 4);
    }

    [Fact]
    public void DraggingWithTheRightButtonMovesTheMap()
    {
        var camera = NewCamera(zoom: 2f);
        var pointer = new FakePointer { IsRightDown = true, MouseDelta = new Vector2(20f, 0f) };

        CameraControl.Update(camera, new KeyMap(new PlayerProfile()), new FakeKeyboard(), pointer, 0.016f, pointerOverUi: false);

        Assert.Equal(-10f, camera.Position.X, 3);
    }

    private static Camera2D NewCamera(float zoom)
    {
        var camera = new Camera2D();
        camera.SetViewport(800, 600);
        camera.CenterOn(Vector2.Zero, zoom);
        return camera;
    }

    private sealed class FakeKeyboard : IKeyboardInput
    {
        private readonly GameKey[] _down;

        public FakeKeyboard(params GameKey[] down) => _down = down;

        public bool IsDown(GameKey key) => Array.IndexOf(_down, key) >= 0;

        public bool WasPressed(GameKey key) => false;
    }

    private sealed class FakePointer : IPointerInput
    {
        public Vector2 MousePosition { get; set; }

        public Vector2 MouseDelta { get; set; }

        public bool IsLeftDown { get; set; }

        public bool IsRightDown { get; set; }

        public bool IsMiddleDown { get; set; }

        public int ScrollDelta { get; set; }

        public bool WasLeftPressed { get; set; }

        public bool WasLeftReleased { get; set; }

        public bool WasRightPressed { get; set; }

        public bool WasRightReleased { get; set; }
    }
}
