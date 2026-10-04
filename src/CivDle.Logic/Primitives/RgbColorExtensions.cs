using CivDle.Core.Content;

namespace CivDle.Logic.Primitives;

/// <summary>Převod barev z obsahu (<see cref="RgbColor"/>) na <see cref="Rgba"/>.</summary>
public static class RgbColorExtensions
{
    /// <summary>Neprůhledná barva se stejnými složkami.</summary>
    public static Rgba ToRgba(this RgbColor color) => new(color.R, color.G, color.B);
}
