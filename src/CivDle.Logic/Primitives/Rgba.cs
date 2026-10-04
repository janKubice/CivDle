namespace CivDle.Logic.Primitives;

/// <summary>
/// Barva RGBA po bajtech — náhrada <c>Microsoft.Xna.Framework.Color</c> bez enginu.
///
/// <para><b>Proč přesná kopie chování MonoGame:</b> procedurální kresba
/// (sprity, terén, ikony) se přenáší z MonoGame verze a má dát <b>bit po bitu</b>
/// stejný obrázek (docs/unity/04-roadmapa.md, F1). Konstruktory i operátory
/// proto ořezávají a zaokrouhlují stejně jako MonoGame 3.8: celočíselné
/// hodnoty se ořežou do 0–255, desetinné se násobí 255 a <b>uříznou</b>
/// (ne zaokrouhlí). Shodu hlídá test proti skutečnému MonoGame typu
/// (<c>RgbaParityTests</c>).</para>
///
/// <para>Jméno není <c>Color</c> schválně: v Unity skriptech by se tlouklo
/// s <c>UnityEngine.Color</c>.</para>
/// </summary>
public struct Rgba : IEquatable<Rgba>
{
    /// <summary>Červená složka.</summary>
    public byte R;

    /// <summary>Zelená složka.</summary>
    public byte G;

    /// <summary>Modrá složka.</summary>
    public byte B;

    /// <summary>Krytí (alfa).</summary>
    public byte A;

    /// <summary>Barva z bajtů — bez ořezávání, hodnoty už v rozsahu jsou.</summary>
    public Rgba(byte r, byte g, byte b, byte a)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    /// <summary>Neprůhledná barva; složky mimo 0–255 se ořežou.</summary>
    public Rgba(int r, int g, int b)
        : this(r, g, b, 255)
    {
    }

    /// <summary>Barva s krytím; složky mimo 0–255 se ořežou.</summary>
    public Rgba(int r, int g, int b, int a)
    {
        R = Clamp(r);
        G = Clamp(g);
        B = Clamp(b);
        A = Clamp(a);
    }

    /// <summary>Neprůhledná barva ze složek 0–1 (×255, uříznuto, ořezáno).</summary>
    public Rgba(float r, float g, float b)
        : this((int)(r * 255), (int)(g * 255), (int)(b * 255))
    {
    }

    /// <summary>Barva s krytím ze složek 0–1 (×255, uříznuto, ořezáno).</summary>
    public Rgba(float r, float g, float b, float a)
        : this((int)(r * 255), (int)(g * 255), (int)(b * 255), (int)(a * 255))
    {
    }

    /// <summary>Tatáž barva s jiným krytím (0–255, ořezáno).</summary>
    public Rgba(Rgba color, int alpha)
        : this(color.R, color.G, color.B, Clamp(alpha))
    {
    }

    /// <summary>Tatáž barva s jiným krytím (0–1).</summary>
    public Rgba(Rgba color, float alpha)
        : this(color, (int)(alpha * 255))
    {
    }

    public static Rgba Transparent => new(0, 0, 0, 0);

    public static Rgba White => new(255, 255, 255, 255);

    public static Rgba Black => new(0, 0, 0, 255);

    /// <summary>Hodnota zabalená do jednoho čísla (ABGR jako v MonoGame).</summary>
    public uint PackedValue => (uint)(R | (G << 8) | (B << 16) | (A << 24));

    /// <summary>
    /// Vynásobí všechny čtyři složky (i krytí) — v MonoGame tak vzniká
    /// průsvitná barva pro předvynásobené míchání.
    /// </summary>
    public static Rgba operator *(Rgba value, float scale) =>
        new((int)(value.R * scale), (int)(value.G * scale), (int)(value.B * scale), (int)(value.A * scale));

    /// <inheritdoc cref="op_Multiply(Rgba, float)"/>
    public static Rgba operator *(float scale, Rgba value) => value * scale;

    public static bool operator ==(Rgba left, Rgba right) => left.PackedValue == right.PackedValue;

    public static bool operator !=(Rgba left, Rgba right) => left.PackedValue != right.PackedValue;

    /// <summary>Lineární prolnutí po složkách; <paramref name="amount"/> se ořeže do 0–1.</summary>
    public static Rgba Lerp(Rgba value1, Rgba value2, float amount)
    {
        amount = MathUtil.Clamp(amount, 0f, 1f);
        return new Rgba(
            (int)MathUtil.Lerp(value1.R, value2.R, amount),
            (int)MathUtil.Lerp(value1.G, value2.G, amount),
            (int)MathUtil.Lerp(value1.B, value2.B, amount),
            (int)MathUtil.Lerp(value1.A, value2.A, amount));
    }

    /// <summary>Barva z nepředvynásobených složek: RGB se ztlumí krytím.</summary>
    public static Rgba FromNonPremultiplied(int r, int g, int b, int a) =>
        new(r * a / 255, g * a / 255, b * a / 255, a);

    /// <summary>Složky 0–1 (R, G, B).</summary>
    public (float R, float G, float B) ToFloats() => (R / 255f, G / 255f, B / 255f);

    public bool Equals(Rgba other) => PackedValue == other.PackedValue;

    public override bool Equals(object? obj) => obj is Rgba other && Equals(other);

    public override int GetHashCode() => (int)PackedValue;

    public override string ToString() => $"{{R:{R} G:{G} B:{B} A:{A}}}";

    private static byte Clamp(int value) => value < 0 ? (byte)0 : value > 255 ? (byte)255 : (byte)value;
}
