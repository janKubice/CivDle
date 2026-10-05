using System.Numerics;

namespace CivDle.Logic.Input;

/// <summary>
/// Stav myši (a gamepadu, který ji zastupuje) za jeden snímek — to, co z
/// MonoGame <c>InputManager</c> potřebují nástroje mapy (<c>MapTools</c>)
/// a interakce se světem.
///
/// <para>Rozhraní, ne třída: v Unity ho plní <c>InputService</c> z Input
/// Systemu, v testech jednoduchá náhrada. Logika nástrojů tak nezávisí na
/// zařízení ani na enginu.</para>
/// </summary>
public interface IPointerInput
{
    /// <summary>Pozice kurzoru v pixelech okna, Y dolů (jako MonoGame).</summary>
    Vector2 MousePosition { get; }

    /// <summary>Posun kurzoru od minulého snímku.</summary>
    Vector2 MouseDelta { get; }

    bool IsLeftDown { get; }

    bool IsRightDown { get; }

    /// <summary>Prostřední tlačítko (tažení mapy).</summary>
    bool IsMiddleDown { get; }

    /// <summary>Otočení kolečka od minulého snímku; 120 = jeden zub (jako MonoGame).</summary>
    int ScrollDelta { get; }

    bool WasLeftPressed { get; }

    bool WasLeftReleased { get; }

    bool WasRightPressed { get; }

    bool WasRightReleased { get; }
}
