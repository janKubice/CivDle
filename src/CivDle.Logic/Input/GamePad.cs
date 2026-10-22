using System.Numerics;

namespace CivDle.Logic.Input;

/// <summary>Tlačítka ovladače, která hra používá (rozložení Xboxu; Deck i PlayStation se mapují stejně).</summary>
[Flags]
public enum PadButtons
{
    None = 0,
    A = 1 << 0,
    B = 1 << 1,
    X = 1 << 2,
    Y = 1 << 3,
    Start = 1 << 4,
    Back = 1 << 5,
    LeftShoulder = 1 << 6,
    RightShoulder = 1 << 7,
    DPadUp = 1 << 8,
    DPadDown = 1 << 9,
    DPadLeft = 1 << 10,
    DPadRight = 1 << 11,
}

/// <summary>
/// Stav ovladače za snímek bez enginu (obdoba MonoGame <c>GamePadState</c>):
/// sticky s Y nahoru kladným, spouště 0–1, tlačítka. Výchozí hodnota =
/// odpojený ovladač, se kterým se nic neděje.
/// </summary>
public readonly record struct PadState(
    bool IsConnected,
    Vector2 LeftStick,
    Vector2 RightStick,
    float LeftTrigger,
    float RightTrigger,
    PadButtons Buttons)
{
    /// <summary>Je tlačítko držené?</summary>
    public bool IsDown(PadButtons button) => IsConnected && (Buttons & button) != 0;
}

/// <summary>
/// Překlad stavu ovladače na to, co hra umí: pohyb kamery, kurzor, klikání,
/// zoom a pár zkratek (převod MonoGame <c>GamePadMap</c>).
///
/// <para>Mapování je rozhodnutí, které se ladí (mrtvá zóna, rychlost kurzoru,
/// které tlačítko je „potvrdit"), a jako čistá funkce stavu se dá ověřit
/// testem bez okna i bez připojeného ovladače.</para>
///
/// <para>Hlavní vstup na ovladači: pravý stick jako kurzor a A jako klik.
/// Hra se nemá spoléhat na to, že si hráč ovládání nastaví — z krabice musí
/// jít hrát palci.</para>
/// </summary>
public static class GamePadMap
{
    /// <summary>Pod touhle výchylkou se stick považuje za klidný (drift levných sticků).</summary>
    public const float DeadZone = 0.22f;

    /// <summary>Rychlost kurzoru pravým stickem (pixely za sekundu při plné výchylce).</summary>
    public const float CursorPixelsPerSecond = 900f;

    /// <summary>Jak rychle spouště přibližují (násobek zoomu za sekundu).</summary>
    public const float ZoomPerSecond = 1.9f;

    /// <summary>
    /// Ošetří mrtvou zónu a znovu roztáhne zbytek na 0–1, takže hned za hranou
    /// mrtvé zóny nezačíná pohyb skokem.
    /// </summary>
    public static Vector2 ApplyDeadZone(Vector2 stick)
    {
        float length = stick.Length();
        if (length <= DeadZone)
        {
            return Vector2.Zero;
        }

        float scaled = (length - DeadZone) / (1f - DeadZone);
        return stick / length * Math.Min(1f, scaled);
    }

    /// <summary>
    /// Kam posunout kameru (−1…1 na osu). Osa Y se obrací: stick nahoru znamená
    /// „koukat výš", tedy k menším Y ve světě. Křížový ovladač je druhá cesta.
    /// </summary>
    public static Vector2 CameraMove(in PadState pad)
    {
        if (!pad.IsConnected)
        {
            return Vector2.Zero;
        }

        var stick = ApplyDeadZone(new Vector2(pad.LeftStick.X, -pad.LeftStick.Y));
        if (pad.IsDown(PadButtons.DPadLeft)) stick.X -= 1f;
        if (pad.IsDown(PadButtons.DPadRight)) stick.X += 1f;
        if (pad.IsDown(PadButtons.DPadUp)) stick.Y -= 1f;
        if (pad.IsDown(PadButtons.DPadDown)) stick.Y += 1f;

        return stick.LengthSquared() > 1f ? Vector2.Normalize(stick) : stick;
    }

    /// <summary>O kolik pixelů okna (Y dolů) se má za snímek posunout kurzor.</summary>
    public static Vector2 CursorMove(in PadState pad, float dt)
    {
        if (!pad.IsConnected)
        {
            return Vector2.Zero;
        }

        var stick = ApplyDeadZone(new Vector2(pad.RightStick.X, -pad.RightStick.Y));
        return stick * CursorPixelsPerSecond * dt;
    }

    /// <summary>
    /// Násobič zoomu za snímek: pravá spoušť přibližuje, levá oddaluje.
    /// 1 = beze změny, takže se dá rovnou vynásobit.
    /// </summary>
    public static float ZoomFactor(in PadState pad, float dt)
    {
        float amount = pad.IsConnected ? pad.RightTrigger - pad.LeftTrigger : 0f;
        if (MathF.Abs(amount) < DeadZone)
        {
            return 1f;
        }

        return MathF.Pow(ZoomPerSecond, amount * dt);
    }

    /// <summary>Potvrzení / položení (A) — protějšek levého tlačítka myši.</summary>
    public static bool Confirm(in PadState pad) => pad.IsDown(PadButtons.A);

    /// <summary>Zrušení / zpět (B) — protějšek pravého tlačítka myši a Escape.</summary>
    public static bool Cancel(in PadState pad) => pad.IsDown(PadButtons.B);

    /// <summary>Otevřít stavební menu (Y).</summary>
    public static bool BuildMenu(in PadState pad) => pad.IsDown(PadButtons.Y);

    /// <summary>Přepnout násobič hromadné stavby (X) — protějšek klávesy Tab.</summary>
    public static bool CycleBatch(in PadState pad) => pad.IsDown(PadButtons.X);

    /// <summary>Pauza / nabídka (Start).</summary>
    public static bool Pause(in PadState pad) => pad.IsDown(PadButtons.Start);

    /// <summary>Tlačítko je v tomhle snímku nově stisknuté.</summary>
    public static bool WasPressed(in PadState current, in PadState previous, PadButtons button) =>
        current.IsDown(button) && !previous.IsDown(button);
}

/// <summary>Jedna položka kruhové nabídky (ikona je ID spritu, kreslí ji engine).</summary>
/// <param name="IconId">Sprite ikony; <c>null</c> = bez ikony.</param>
/// <param name="Label">Popisek pod kruhem, když je položka vybraná.</param>
/// <param name="Action">Co se stane po puštění spouště.</param>
public sealed record RadialItem(string? IconId, string Label, Action Action);

/// <summary>
/// Kruhová nabídka na levou spoušť — hlavní ovládání na ovladači (převod
/// logiky MonoGame <c>RadialMenu</c>; kreslí ji UI).
///
/// <para>Lišta nástrojů se myší proklikne za vteřinu, ale na ovladači je to
/// putování kurzorem přes půl obrazovky. Kruh dá všechno na dosah palce:
/// podrž spoušť, nakloň páčku, pusť.</para>
///
/// <para><b>Žádná nová logika.</b> Položky dělají přesně to, co tlačítka
/// v liště — jiná cesta k témuž.</para>
///
/// <para><b>Výběr podle úhlu, ne podle vzdálenosti</b>: páčka nemá přesnou
/// výchylku a trvat na dotlačení až na kraj by znamenalo nabídku, která se
/// občas netrefí. Stačí naklonit.</para>
/// </summary>
public sealed class RadialMenu
{
    /// <summary>Od jaké výchylky páčky se považuje směr za zvolený.</summary>
    public const float PickThreshold = 0.35f;

    /// <summary>Od jakého stisku levé spouště je nabídka otevřená.</summary>
    public const float OpenTrigger = 0.5f;

    private readonly List<RadialItem> _items = new();

    /// <summary>Je nabídka otevřená (drží se spoušť)?</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Která položka je pod palcem; −1 = žádná.</summary>
    public int Selected { get; private set; } = -1;

    public int Count => _items.Count;

    public RadialItem this[int index] => _items[index];

    /// <summary>Naplní nabídku (při přestavbě HUD, ne každý snímek).</summary>
    public void SetItems(IEnumerable<RadialItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        if (Selected >= _items.Count)
        {
            Selected = -1;
        }
    }

    /// <summary>
    /// Která výseč odpovídá výchylce páčky (Y nahoru kladné). Nula je nahoře
    /// a jde se po směru hodinových ručiček — tak, jak jsou položky nakreslené.
    /// </summary>
    /// <returns>Index položky, nebo −1 při klidné páčce.</returns>
    public static int PickIndex(Vector2 stick, int count)
    {
        if (count <= 0 || stick.LengthSquared() < PickThreshold * PickThreshold)
        {
            return -1;
        }

        // Pozor na osu Y: výchylka páčky má nahoře KLADNÉ Y (obrazovka obráceně).
        // Prohozená osa by vybírala protilehlou položku.
        double angle = Math.Atan2(stick.X, stick.Y);
        if (angle < 0)
        {
            angle += 2 * Math.PI;
        }

        double slice = 2 * Math.PI / count;
        return (int)Math.Floor((angle + (slice / 2)) / slice) % count;
    }

    /// <summary>
    /// Posune stav: otevírá se držením levé spouště, potvrzuje jejím puštěním —
    /// jedním pohybem, ne dvěma stisky.
    /// </summary>
    /// <returns>Položka spuštěná v tomhle snímku; −1 = žádná.</returns>
    public int Update(in PadState pad)
    {
        if (_items.Count == 0)
        {
            IsOpen = false;
            return -1;
        }

        if (pad.IsConnected && pad.LeftTrigger > OpenTrigger)
        {
            IsOpen = true;
            Selected = PickIndex(GamePadMap.ApplyDeadZone(pad.LeftStick), _items.Count);
            return -1;
        }

        int fired = -1;
        if (IsOpen && Selected >= 0 && Selected < _items.Count)
        {
            fired = Selected;
            _items[fired].Action();
        }

        IsOpen = false;
        Selected = -1;
        return fired;
    }
}
