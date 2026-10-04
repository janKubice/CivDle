using CivDle.Logic.Scene;
using UnityEngine;
using UnityEngine.InputSystem;

namespace CivDle.App
{
    /// <summary>
    /// <b>Provizorní</b> ovládání kamery (fáze F1): WASD/šipky posun, kolečko
    /// zoom ke kurzoru, pravé/prostřední tlačítko tažení. Konstanty a chování
    /// jako v MonoGame <c>GameplayScreen.UpdateCamera</c>. Ve fázi F3 ho nahradí
    /// <c>InputService</c> s akcemi, přemapováním a gamepadem.
    /// </summary>
    public static class DevCameraInput
    {
        /// <summary>Rychlost posunu v pixelech obrazovky za sekundu (MonoGame <c>PanSpeed</c>).</summary>
        private const float PanSpeed = 700f;

        /// <summary>Zoom na jeden zářez kolečka (MonoGame <c>ZoomStep</c>).</summary>
        private const float ZoomStep = 1.15f;

        /// <summary>Jeden zářez kolečka v hodnotách Windows (WM_MOUSEWHEEL).</summary>
        private const float WheelNotch = 120f;

        public static void Update(Camera2D camera, float deltaSeconds)
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            var move = System.Numerics.Vector2.Zero;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move.Y -= 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move.Y += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move.X -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move.X += 1f;
            }

            if (move != System.Numerics.Vector2.Zero)
            {
                move = System.Numerics.Vector2.Normalize(move);
                camera.PanWorld(move * (PanSpeed * deltaSeconds / camera.Zoom));
            }

            if (mouse == null)
            {
                return;
            }

            // Hra má obrazovku s Y dolů; Input System s Y nahoru.
            if (mouse.rightButton.isPressed || mouse.middleButton.isPressed)
            {
                var delta = mouse.delta.ReadValue();
                camera.Pan(new System.Numerics.Vector2(delta.x, -delta.y));
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0f)
            {
                // Windows hlásí ±120 na zářez, některé ovladače už normalizované ±1.
                float notches = Mathf.Abs(scroll) >= 20f ? scroll / WheelNotch : scroll;
                var cursor = mouse.position.ReadValue();
                camera.ZoomAt(
                    new System.Numerics.Vector2(cursor.x, Screen.height - cursor.y),
                    Mathf.Pow(ZoomStep, notches));
            }
        }
    }
}
