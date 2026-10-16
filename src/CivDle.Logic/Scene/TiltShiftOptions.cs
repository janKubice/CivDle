namespace CivDle.Logic.Scene;

/// <summary>
/// Tilt-shift fotorežimu (převod MonoGame <c>TiltShiftOptions</c>): pruh
/// ostrosti napříč obrazem, nad ním a pod ním rozostření — město jako model
/// na stole. Plus „punch": jemné zesílení kontrastu, ať model vypadá jako
/// nalakovaný. Kreslí shader <c>CivDle/TiltShift</c>; tady jsou čísla
/// a křivka rozostření (testovatelná bez grafiky).
/// </summary>
/// <param name="FocusCenter">Kde je střed ostrého pruhu (0 = horní okraj, 1 = dolní).</param>
/// <param name="FocusHalfHeight">Polovina výšky ostrého pruhu (podíl obrazu).</param>
/// <param name="Falloff">Jak rychle za pruhem roste rozostření (podíl obrazu).</param>
/// <param name="Strength">Nejsilnější rozostření (0–1).</param>
/// <param name="Punch">Síla zesílení kontrastu (0–1).</param>
public sealed record TiltShiftOptions(float FocusCenter, float FocusHalfHeight, float Falloff, float Strength, float Punch)
{
    /// <summary>Výrazný model na stole.</summary>
    public static TiltShiftOptions Default { get; } = new(0.56f, 0.13f, 0.30f, 1f, 0.20f);

    /// <summary>Jemný — fotorežim (F11) ho používá, ať se dá dívat po celém obraze.</summary>
    public static TiltShiftOptions Gentle { get; } = new(0.56f, 0.20f, 0.34f, 0.8f, 0.14f);

    /// <summary>Dělá vůbec něco?</summary>
    public bool HasEffect => Strength > 0.001f || Punch > 0.001f;

    /// <summary>Síla rozostření ve výšce <paramref name="y"/> (0 = nahoře, 1 = dole): v pruhu nula, za ním hladký nástup.</summary>
    public float BlurAt(float y)
    {
        float distance = Math.Abs(y - FocusCenter) - FocusHalfHeight;
        if (distance <= 0f)
        {
            return 0f;
        }

        float t = Math.Clamp(distance / Math.Max(0.0001f, Falloff), 0f, 1f);
        return t * t * (3f - 2f * t) * Strength;
    }
}
