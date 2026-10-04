namespace CivDle.Logic.Primitives;

/// <summary>
/// Obdélník v celých číslech (levý horní roh + rozměry) — náhrada
/// <c>Microsoft.Xna.Framework.Rectangle</c> bez enginu, se stejnou sémantikou:
/// pravá a dolní hrana do obdélníku nepatří.
///
/// <para>Souřadnice jsou „obrazové": Y roste dolů, stejně jako v kresbě
/// (<c>PixelCanvas</c>) a v mapě jádra. Převod na Unity (Y nahoru) dělá až
/// Unity strana, na jednom místě.</para>
/// </summary>
public struct RectI : IEquatable<RectI>
{
    public int X;
    public int Y;
    public int Width;
    public int Height;

    public RectI(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    public readonly int Left => X;

    public readonly int Right => X + Width;

    public readonly int Top => Y;

    public readonly int Bottom => Y + Height;

    public readonly bool IsEmpty => Width == 0 && Height == 0 && X == 0 && Y == 0;

    /// <summary>Leží bod uvnitř? (Pravá a dolní hrana ne.)</summary>
    public readonly bool Contains(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;

    /// <summary>Překrývají se dva obdélníky?</summary>
    public readonly bool Intersects(RectI other) =>
        other.Left < Right && Left < other.Right && other.Top < Bottom && Top < other.Bottom;

    public static bool operator ==(RectI left, RectI right) => left.Equals(right);

    public static bool operator !=(RectI left, RectI right) => !left.Equals(right);

    public readonly bool Equals(RectI other) =>
        X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;

    public override readonly bool Equals(object? obj) => obj is RectI other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(X, Y, Width, Height);

    public override readonly string ToString() => $"{{X:{X} Y:{Y} Width:{Width} Height:{Height}}}";
}
