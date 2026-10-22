#nullable enable
using System.Collections;
using CivDle.App;
using CivDle.Logic.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CivDle.Tests.PlayMode
{
    /// <summary>
    /// Ovladač ve skutečném vstupu Unity (F6): virtuální gamepad z Input
    /// Systemu se vlévá do týchž vlastností jako myš — A je levé tlačítko,
    /// B pravé a Escape, pravý stick hýbe kurzorem — a A nad tlačítkem UI ho
    /// stiskne. Mapování samo (mrtvá zóna, osy, kruhová nabídka) testuje
    /// logika bez enginu (<c>GamePadTests</c>).
    /// </summary>
    public sealed class GamePadInputTests
    {
        [UnityTest]
        public IEnumerator APadDrivesTheGameLikeAMouse()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var mouse = InputSystem.AddDevice<Mouse>();
            gamepad.MakeCurrent();
            mouse.MakeCurrent();
            try
            {
                var input = new InputService();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(400f, 300f) });
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.South));
                yield return null;
                input.Update(Screen.height, 0.016f);

                Assert.IsTrue(input.Pad.IsConnected);
                Assert.IsTrue(input.IsLeftDown, "A drží levé tlačítko");
                Assert.IsTrue(input.WasLeftPressed);
                Assert.IsTrue(input.WasPadPressed(PadButtons.A));

                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.East));
                yield return null;
                input.Update(Screen.height, 0.016f);

                Assert.IsTrue(input.WasLeftReleased, "puštěné A pustí levé tlačítko");
                Assert.IsTrue(input.WasRightPressed, "B je pravé tlačítko");
                Assert.IsTrue(input.WasPressed(Logic.Input.GameKey.Escape), "B je Escape");
                Assert.IsFalse(input.WasPressed(Logic.Input.GameKey.Tab));

                // Pravý stick naplno doprava: kurzor ujede o rychlost × čas (bez mrtvé zóny).
                float before = input.MousePosition.X;
                InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = new Vector2(1f, 0f) });
                yield return null;
                input.Update(Screen.height, 0.1f);

                float moved = input.MousePosition.X - before;
                Assert.AreEqual(GamePadMap.CursorPixelsPerSecond * 0.1f, moved, 2f, "kurzor jede se stickem");
                Assert.IsFalse(input.IsLeftDown);
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
                InputSystem.RemoveDevice(mouse);
            }
        }

        [UnityTest]
        public IEnumerator APressedOverAButtonClicksIt()
        {
            var rig = UiRig.Create("civdle-pad");
            return TestRig.Run(SubmitBody(rig), rig.Cleanup);
        }

        private static IEnumerator SubmitBody(UiRig rig)
        {
            var host = rig.Services.Ui!;
            int clicks = 0;
            var button = new Button(() => clicks++) { text = "pad" };
            button.style.position = Position.Absolute;
            button.style.left = 100;
            button.style.top = 120;
            button.style.width = 160;
            button.style.height = 60;
            host.Screens.Add(button);
            yield return null;
            yield return null;

            // Kurzor (pixely okna, Y dolů) uprostřed tlačítka.
            var centre = button.worldBound.center * host.Scale;
            Assert.IsTrue(host.IsPointerOverUi(new System.Numerics.Vector2(centre.x, centre.y)), "kurzor je nad tlačítkem");
            Assert.IsTrue(host.SubmitAt(new System.Numerics.Vector2(centre.x, centre.y)));
            Assert.AreEqual(1, clicks, "A stiskne tlačítko pod kurzorem");

            // Mimo UI nic.
            Assert.IsFalse(host.SubmitAt(new System.Numerics.Vector2(5f, Screen.height - 5f)));
            Assert.AreEqual(1, clicks);
            button.RemoveFromHierarchy();

            // Plocha, která poslouchá jen ukazatel (graf výzkumu): krátký klik na místě kurzoru.
            var surface = new VisualElement();
            surface.style.position = Position.Absolute;
            surface.style.left = 100;
            surface.style.top = 120;
            surface.style.width = 200;
            surface.style.height = 100;
            int downs = 0;
            int ups = 0;
            Vector2 local = default;
            surface.RegisterCallback<PointerDownEvent>(evt =>
            {
                downs++;
                local = evt.localPosition;
            });
            surface.RegisterCallback<PointerUpEvent>(_ => ups++);
            host.Screens.Add(surface);
            yield return null;
            yield return null;

            var spot = (surface.worldBound.position + new Vector2(30f, 40f)) * host.Scale;
            Assert.IsTrue(host.SubmitAt(new System.Numerics.Vector2(spot.x, spot.y)));
            Assert.AreEqual(1, downs);
            Assert.AreEqual(1, ups);
            Assert.AreEqual(30f, local.x, 1f, "klik dopadne tam, kde je kurzor");
            Assert.AreEqual(40f, local.y, 1f);
            surface.RemoveFromHierarchy();
        }
    }
}
