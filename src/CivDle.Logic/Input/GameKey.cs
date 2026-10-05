namespace CivDle.Logic.Input;

/// <summary>
/// Klávesa nezávislá na enginu. <b>Jména jsou stejná jako v MonoGame
/// <c>Keys</c></b> — přemapování se v profilu hráče (<c>PlayerProfile.KeyBindings</c>)
/// ukládá jménem, takže profily z MonoGame verze platí beze změny.
///
/// <para>Převod na klávesu Unity Input Systemu dělá Unity strana
/// (<c>InputService</c>); tady je jen seznam, který se dá číst, ukládat
/// a testovat.</para>
/// </summary>
public enum GameKey
{
    None,
    A, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    D0, D1, D2, D3, D4, D5, D6, D7, D8, D9,
    NumPad0, NumPad1, NumPad2, NumPad3, NumPad4, NumPad5, NumPad6, NumPad7, NumPad8, NumPad9,
    F1, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
    Up, Down, Left, Right,
    Tab, Space, Enter, Escape, Back, Delete, Insert, Home, End, PageUp, PageDown,
    LeftShift, RightShift, LeftControl, RightControl, LeftAlt, RightAlt, CapsLock,
    Multiply, Add, Subtract, Decimal, Divide,
    OemSemicolon, OemPlus, OemComma, OemMinus, OemPeriod, OemQuestion, OemTilde,
    OemOpenBrackets, OemPipe, OemCloseBrackets, OemQuotes, OemBackslash,
    Pause, PrintScreen, Scroll,
}
