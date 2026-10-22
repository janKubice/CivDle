#nullable enable
using System.Numerics;
using CivDle.Logic.Input;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace CivDle.App
{
    /// <summary>
    /// Vstup za snímek z Unity Input Systemu pro logiku (MonoGame
    /// <c>InputManager</c>): klávesnice přes <see cref="GameKey"/> (jména
    /// z profilu hráče), myš v pixelech okna s Y dolů, kolečko v jednotkách
    /// MonoGame (120 = zub).
    ///
    /// <para>Čte zařízení přímo (<c>Keyboard.current</c>, <c>Mouse.current</c>,
    /// <c>Gamepad.current</c>) — přemapování drží <see cref="KeyMap"/>
    /// z profilu, ne asset akcí, takže profily z MonoGame verze platí beze
    /// změny.</para>
    ///
    /// <para><b>Ovladač se vlévá do stejných vlastností jako myš</b> (jako
    /// MonoGame <c>InputManager</c>): pravý stick hýbe systémovým kurzorem,
    /// A se chová jako levé tlačítko, B jako pravé a Escape, X jako Tab.
    /// Celá hra tak jde ovládat palci, i obrazovky, které o ovladači nevědí;
    /// klik A na prvek UI pošle kompoziční kořen (<see cref="UiHost.SubmitAt"/>).</para>
    ///
    /// <para><see cref="Update"/> se volá jednou na začátku snímku; mezi tím
    /// jsou hodnoty stálé (jako MonoGame stav za snímek).</para>
    /// </summary>
    public sealed class InputService : IKeyboardInput, IPointerInput
    {
        private Vector2 _previousPosition;
        private bool _hasPrevious;
        private PadState _pad;
        private PadState _previousPad;

        /// <summary>Zbytek posunu kurzoru pod jeden pixel — bez něj by pomalé míření trhalo.</summary>
        private Vector2 _cursorRemainder;

        /// <summary>Ovladač v tomhle snímku; výchozí = odpojený.</summary>
        public PadState Pad => _pad;

        /// <summary>Tlačítko ovladače je v tomhle snímku nově stisknuté.</summary>
        public bool WasPadPressed(PadButtons button) => GamePadMap.WasPressed(_pad, _previousPad, button);

        /// <inheritdoc />
        public Vector2 MousePosition { get; private set; }

        /// <inheritdoc />
        public Vector2 MouseDelta { get; private set; }

        /// <inheritdoc />
        public bool IsLeftDown { get; private set; }

        /// <inheritdoc />
        public bool IsRightDown { get; private set; }

        /// <inheritdoc />
        public bool IsMiddleDown { get; private set; }

        /// <inheritdoc />
        public int ScrollDelta { get; private set; }

        /// <inheritdoc />
        public bool WasLeftPressed { get; private set; }

        /// <inheritdoc />
        public bool WasLeftReleased { get; private set; }

        /// <inheritdoc />
        public bool WasRightPressed { get; private set; }

        /// <inheritdoc />
        public bool WasRightReleased { get; private set; }

        /// <summary>Byla v tomhle snímku stisknutá jakákoli klávesa nebo tlačítko ovladače? (přeskočení úvodu, titulků)</summary>
        public bool AnyKeyPressed =>
            (Keyboard.current?.anyKey.wasPressedThisFrame ?? false)
            || (_pad.Buttons & ~_previousPad.Buttons) != PadButtons.None;

        /// <summary>Načte stav zařízení pro tenhle snímek.</summary>
        /// <param name="deltaTime">Délka snímku — teprve s ní hýbe stick kurzorem plynule.</param>
        public void Update(int screenHeight, float deltaTime = 0f)
        {
            _previousPad = _pad;
            _pad = ReadPad(Gamepad.current);

            var mouse = Mouse.current;
            if (mouse == null)
            {
                MouseDelta = Vector2.Zero;
                ScrollDelta = 0;
                IsLeftDown = IsRightDown = IsMiddleDown = false;
                WasLeftPressed = WasLeftReleased = WasRightPressed = WasRightReleased = false;
                MergePadButtons();
                return;
            }

            var position = mouse.position.ReadValue();
            MousePosition = new Vector2(position.x, screenHeight - position.y);
            MoveCursorWithStick(mouse, deltaTime, screenHeight);
            MouseDelta = _hasPrevious ? MousePosition - _previousPosition : Vector2.Zero;
            _previousPosition = MousePosition;
            _hasPrevious = true;

            // Windows hlásí 120 na zub jako MonoGame; jiné platformy menší kroky,
            // proto zaokrouhlení nahoru na celý zub, ať kolečko vždycky zoomuje.
            float scroll = mouse.scroll.ReadValue().y;
            ScrollDelta = scroll == 0f ? 0 : System.Math.Abs(scroll) < 120f ? (scroll > 0 ? 120 : -120) : (int)scroll;

            IsLeftDown = mouse.leftButton.isPressed;
            IsRightDown = mouse.rightButton.isPressed;
            IsMiddleDown = mouse.middleButton.isPressed;
            WasLeftPressed = mouse.leftButton.wasPressedThisFrame;
            WasLeftReleased = mouse.leftButton.wasReleasedThisFrame;
            WasRightPressed = mouse.rightButton.wasPressedThisFrame;
            WasRightReleased = mouse.rightButton.wasReleasedThisFrame;
            MergePadButtons();
        }

        /// <summary>Zapomene pohyb myši a ovladače (po přepnutí scény nebo okna — první posun není tažení).</summary>
        public void Resync()
        {
            _hasPrevious = false;
            _previousPad = _pad;
            _cursorRemainder = Vector2.Zero;
        }

        /// <inheritdoc />
        public bool IsDown(GameKey key) => Control(key)?.isPressed ?? false;

        /// <summary>
        /// Klávesa nově stisknutá. Escape poslouchá i na B, Tab na X — ze všech
        /// obrazovek se dá vycouvat palcem.
        /// </summary>
        public bool WasPressed(GameKey key)
        {
            if (Control(key)?.wasPressedThisFrame ?? false)
            {
                return true;
            }

            return key switch
            {
                GameKey.Escape => WasPadPressed(PadButtons.B),
                GameKey.Tab => WasPadPressed(PadButtons.X),
                _ => false,
            };
        }

        /// <summary>Stav ovladače jako hodnota logiky (sticky s Y nahoru, jako MonoGame).</summary>
        private static PadState ReadPad(Gamepad? gamepad)
        {
            if (gamepad == null)
            {
                return default;
            }

            var buttons = PadButtons.None;
            if (gamepad.buttonSouth.isPressed) buttons |= PadButtons.A;
            if (gamepad.buttonEast.isPressed) buttons |= PadButtons.B;
            if (gamepad.buttonWest.isPressed) buttons |= PadButtons.X;
            if (gamepad.buttonNorth.isPressed) buttons |= PadButtons.Y;
            if (gamepad.startButton.isPressed) buttons |= PadButtons.Start;
            if (gamepad.selectButton.isPressed) buttons |= PadButtons.Back;
            if (gamepad.leftShoulder.isPressed) buttons |= PadButtons.LeftShoulder;
            if (gamepad.rightShoulder.isPressed) buttons |= PadButtons.RightShoulder;
            if (gamepad.dpad.up.isPressed) buttons |= PadButtons.DPadUp;
            if (gamepad.dpad.down.isPressed) buttons |= PadButtons.DPadDown;
            if (gamepad.dpad.left.isPressed) buttons |= PadButtons.DPadLeft;
            if (gamepad.dpad.right.isPressed) buttons |= PadButtons.DPadRight;

            var left = gamepad.leftStick.ReadValue();
            var right = gamepad.rightStick.ReadValue();
            return new PadState(
                true, new Vector2(left.x, left.y), new Vector2(right.x, right.y),
                gamepad.leftTrigger.ReadValue(), gamepad.rightTrigger.ReadValue(), buttons);
        }

        /// <summary>
        /// Posune systémový kurzor pravým stickem — přes systémový schválně: tím
        /// se ovladač propíše i do UI. Když stick stojí, nesahá se na nic, jinak
        /// by ovladač zápasil s myší u hráče, který používá obojí.
        /// </summary>
        private void MoveCursorWithStick(Mouse mouse, float deltaTime, int screenHeight)
        {
            if (!_pad.IsConnected || deltaTime <= 0f)
            {
                return;
            }

            var move = GamePadMap.CursorMove(_pad, deltaTime) + _cursorRemainder;
            int dx = (int)move.X;
            int dy = (int)move.Y;
            _cursorRemainder = new Vector2(move.X - dx, move.Y - dy);
            if (dx == 0 && dy == 0)
            {
                return;
            }

            // Kurzor zůstane v okně (bez okna — testy, batch — se neořezává).
            int width = UnityEngine.Screen.width;
            float x = MousePosition.X + dx;
            float y = MousePosition.Y + dy;
            if (width > 0 && screenHeight > 0)
            {
                x = System.Math.Max(0f, System.Math.Min(width - 1, x));
                y = System.Math.Max(0f, System.Math.Min(screenHeight - 1, y));
            }

            MousePosition = new Vector2(x, y);
            mouse.WarpCursorPosition(new UnityEngine.Vector2(x, screenHeight - y));
        }

        /// <summary>A = levé tlačítko, B = pravé (MonoGame <c>InputManager</c>).</summary>
        private void MergePadButtons()
        {
            if (!_pad.IsConnected && !_previousPad.IsConnected)
            {
                return;
            }

            IsLeftDown |= GamePadMap.Confirm(_pad);
            IsRightDown |= GamePadMap.Cancel(_pad);
            WasLeftPressed |= WasPadPressed(PadButtons.A);
            WasRightPressed |= WasPadPressed(PadButtons.B);
            WasLeftReleased |= GamePadMap.Confirm(_previousPad) && !GamePadMap.Confirm(_pad);
            WasRightReleased |= GamePadMap.Cancel(_previousPad) && !GamePadMap.Cancel(_pad);
        }

        /// <summary>Klávesa Unity pro klávesu hry; <see cref="Key.None"/>, když nemá protějšek.</summary>
        public static Key ToUnity(GameKey key)
        {
            switch (key)
            {
                case >= GameKey.A and <= GameKey.Z:
                    return Key.A + (key - GameKey.A);
                case >= GameKey.D0 and <= GameKey.D9:
                    return key == GameKey.D0 ? Key.Digit0 : Key.Digit1 + (key - GameKey.D1);
                case >= GameKey.NumPad0 and <= GameKey.NumPad9:
                    return Key.Numpad0 + (key - GameKey.NumPad0);
                case >= GameKey.F1 and <= GameKey.F12:
                    return Key.F1 + (key - GameKey.F1);
            }

            return key switch
            {
                GameKey.Up => Key.UpArrow,
                GameKey.Down => Key.DownArrow,
                GameKey.Left => Key.LeftArrow,
                GameKey.Right => Key.RightArrow,
                GameKey.Tab => Key.Tab,
                GameKey.Space => Key.Space,
                GameKey.Enter => Key.Enter,
                GameKey.Escape => Key.Escape,
                GameKey.Back => Key.Backspace,
                GameKey.Delete => Key.Delete,
                GameKey.Insert => Key.Insert,
                GameKey.Home => Key.Home,
                GameKey.End => Key.End,
                GameKey.PageUp => Key.PageUp,
                GameKey.PageDown => Key.PageDown,
                GameKey.LeftShift => Key.LeftShift,
                GameKey.RightShift => Key.RightShift,
                GameKey.LeftControl => Key.LeftCtrl,
                GameKey.RightControl => Key.RightCtrl,
                GameKey.LeftAlt => Key.LeftAlt,
                GameKey.RightAlt => Key.RightAlt,
                GameKey.CapsLock => Key.CapsLock,
                GameKey.Multiply => Key.NumpadMultiply,
                GameKey.Add => Key.NumpadPlus,
                GameKey.Subtract => Key.NumpadMinus,
                GameKey.Decimal => Key.NumpadPeriod,
                GameKey.Divide => Key.NumpadDivide,
                GameKey.OemSemicolon => Key.Semicolon,
                GameKey.OemPlus => Key.Equals,
                GameKey.OemComma => Key.Comma,
                GameKey.OemMinus => Key.Minus,
                GameKey.OemPeriod => Key.Period,
                GameKey.OemQuestion => Key.Slash,
                GameKey.OemTilde => Key.Backquote,
                GameKey.OemOpenBrackets => Key.LeftBracket,
                GameKey.OemPipe => Key.Backslash,
                GameKey.OemCloseBrackets => Key.RightBracket,
                GameKey.OemQuotes => Key.Quote,
                GameKey.OemBackslash => Key.OEM1,
                GameKey.Pause => Key.Pause,
                GameKey.PrintScreen => Key.PrintScreen,
                GameKey.Scroll => Key.ScrollLock,
                _ => Key.None,
            };
        }

        /// <summary>Je držený Ctrl (zkratky Ctrl+Shift+D, Ctrl+Z)?</summary>
        public bool IsControlDown => Keyboard.current is { } keyboard && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);

        /// <summary>Je držený Shift?</summary>
        public bool IsShiftDown => Keyboard.current is { } keyboard && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);

        private static KeyControl? Control(GameKey key)
        {
            var keyboard = Keyboard.current;
            var unity = ToUnity(key);
            return keyboard == null || unity == Key.None ? null : keyboard[unity];
        }
    }
}
