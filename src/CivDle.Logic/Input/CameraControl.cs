using System.Numerics;
using CivDle.Logic.Scene;

namespace CivDle.Logic.Input;

/// <summary>
/// Ovládání kamery hráčem (převod MonoGame <c>GameplayScreen.UpdateCamera</c>):
/// posun klávesami, tažení mapy pravým nebo prostředním tlačítkem a zoom
/// kolečkem ke kurzoru.
///
/// <para>Čistá logika nad <see cref="Camera2D"/> a rozhraními vstupu —
/// testovatelná bez enginu a stejná pro hru i menu s živým městem.</para>
/// </summary>
public static class CameraControl
{
    /// <summary>Rychlost posunu klávesami v pixelech obrazovky za sekundu.</summary>
    public const float PanSpeed = 700f;

    /// <summary>Násobek zoomu na jeden zub kolečka.</summary>
    public const float ZoomStep = 1.15f;

    /// <summary>
    /// Posune a přiblíží kameru podle vstupu za jeden snímek.
    /// </summary>
    /// <param name="pointerOverUi">Kurzor je nad UI — tažení a kolečko patří UI, ne mapě.</param>
    /// <param name="pad">Ovladač: levý stick a kříž posouvají, spouště zoomují ke středu (výchozí = žádný).</param>
    public static void Update(Camera2D camera, KeyMap keys, IKeyboardInput keyboard, IPointerInput pointer, float dt, bool pointerOverUi, in PadState pad = default)
    {
        var move = Vector2.Zero;
        if (keys.IsDown(keyboard, GameAction.CameraUp)) move.Y -= 1f;
        if (keys.IsDown(keyboard, GameAction.CameraDown)) move.Y += 1f;
        if (keys.IsDown(keyboard, GameAction.CameraLeft)) move.X -= 1f;
        if (keys.IsDown(keyboard, GameAction.CameraRight)) move.X += 1f;
        if (move != Vector2.Zero)
        {
            move = Vector2.Normalize(move);
        }

        // Stick jede plynule — přičítá se až po normalizaci klávesnice, aby si
        // poloviční výchylka udržela poloviční rychlost.
        move += GamePadMap.CameraMove(pad);
        if (move != Vector2.Zero)
        {
            // Dělení zoomem: posun je konstantní v pixelech obrazovky, ne světa.
            camera.PanWorld(move * (PanSpeed * dt / camera.Zoom));
        }

        // Spouště zoomují ke středu obrazovky — palcem se kolečko nahradit nedá.
        float padZoom = GamePadMap.ZoomFactor(pad, dt);
        if (padZoom != 1f)
        {
            camera.ZoomAt(new Vector2(camera.ViewportWidth * 0.5f, camera.ViewportHeight * 0.5f), padZoom);
        }

        // Levé tlačítko je pro stavění a těžbu; mapou se táhne pravým nebo prostředním.
        if ((pointer.IsRightDown || pointer.IsMiddleDown) && !pointerOverUi)
        {
            camera.Pan(pointer.MouseDelta);
        }

        if (pointer.ScrollDelta != 0 && !pointerOverUi)
        {
            float factor = MathF.Pow(ZoomStep, pointer.ScrollDelta / 120f);
            camera.ZoomAt(pointer.MousePosition, factor);
        }
    }
}
