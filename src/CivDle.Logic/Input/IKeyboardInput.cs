namespace CivDle.Logic.Input;

/// <summary>
/// Stav klávesnice za jeden snímek (MonoGame <c>InputManager.IsDown</c>
/// a <c>WasPressed</c>). Plní ho Unity strana, logika se jen ptá.
/// </summary>
public interface IKeyboardInput
{
    /// <summary>Je klávesa držená?</summary>
    bool IsDown(GameKey key);

    /// <summary>Byla klávesa stisknutá v tomhle snímku?</summary>
    bool WasPressed(GameKey key);
}
