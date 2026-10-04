namespace CivDle.Logic.Primitives;

/// <summary>
/// Drobná matematika, kterou dřív dodával <c>MathHelper</c> z MonoGame — se
/// stejnými vzorci, aby přenesená kresba a animace počítaly totéž.
/// </summary>
public static class MathUtil
{
    /// <summary>
    /// 2π jako <c>float</c> — stejná hodnota jako <c>MathF.Tau</c> z .NET 5+,
    /// který v .NET Standard 2.1 (Unity) chybí.
    /// </summary>
    public const float Tau = 6.283185307f;

    /// <summary>Lineární interpolace: <c>a + (b − a) · t</c> (bez ořezu <paramref name="t"/>).</summary>
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Ořízne hodnotu do intervalu.</summary>
    public static float Clamp(float value, float min, float max) =>
        value < min ? min : value > max ? max : value;

    /// <summary>Ořízne hodnotu do intervalu.</summary>
    public static int Clamp(int value, int min, int max) =>
        value < min ? min : value > max ? max : value;

    /// <summary>Hladký přechod 0→1 (Hermite), jako <c>MathHelper.SmoothStep</c>.</summary>
    public static float SmoothStep(float a, float b, float t)
    {
        float x = Clamp(t, 0f, 1f);
        return Lerp(a, b, x * x * (3f - 2f * x));
    }
}
