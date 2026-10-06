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
    /// <para>Čte zařízení přímo (<c>Keyboard.current</c>, <c>Mouse.current</c>)
    /// — přemapování drží <see cref="KeyMap"/> z profilu, ne asset akcí, takže
    /// profily z MonoGame verze platí beze změny. Gamepad přijde s ovládáním
    /// (F5, obrazovka Controls).</para>
    ///
    /// <para><see cref="Update"/> se volá jednou na začátku snímku; mezi tím
    /// jsou hodnoty stálé (jako MonoGame stav za snímek).</para>
    /// </summary>
    public sealed class InputService : IKeyboardInput, IPointerInput
    {
        private Vector2 _previousPosition;
        private bool _hasPrevious;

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

        /// <summary>Byla v tomhle snímku stisknutá jakákoli klávesa? (přeskočení úvodu, titulků)</summary>
        public bool AnyKeyPressed => Keyboard.current?.anyKey.wasPressedThisFrame ?? false;

        /// <summary>Načte stav zařízení pro tenhle snímek.</summary>
        public void Update(int screenHeight)
        {
            var mouse = Mouse.current;
            if (mouse == null)
            {
                MouseDelta = Vector2.Zero;
                ScrollDelta = 0;
                IsLeftDown = IsRightDown = IsMiddleDown = false;
                WasLeftPressed = WasLeftReleased = WasRightPressed = WasRightReleased = false;
                return;
            }

            var position = mouse.position.ReadValue();
            MousePosition = new Vector2(position.x, screenHeight - position.y);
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
        }

        /// <summary>Zapomene pohyb myši (po přepnutí scény nebo okna — první posun není tažení).</summary>
        public void Resync() => _hasPrevious = false;

        /// <inheritdoc />
        public bool IsDown(GameKey key) => Control(key)?.isPressed ?? false;

        /// <inheritdoc />
        public bool WasPressed(GameKey key) => Control(key)?.wasPressedThisFrame ?? false;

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
