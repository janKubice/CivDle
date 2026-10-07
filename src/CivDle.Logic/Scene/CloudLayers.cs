using CivDle.Core.Content;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Scene;

/// <summary>
/// Jedna vrstva mraků: tvar šumu, rozpětí ve světě, rychlost, paralaxa
/// a síla. Hodnoty jsou z MonoGame <c>CloudShadowRenderer</c>
/// a <c>CloudLayerRenderer</c>.
/// </summary>
/// <param name="TextureSize">Hrana textury. Většího mraku se dosáhne větším rozpětím, ne větší texturou.</param>
/// <param name="WorldSpan">Kolik světových pixelů zabere jedno opakování textury.</param>
/// <param name="DriftSpeed">Jak rychle mraky plují (světové pixely za sekundu).</param>
/// <param name="Parallax">O kolik se vrstva posune proti zemi při posunu kamery (přes 1 = blíž ke kameře).</param>
/// <param name="MaxOpacity">Nejvyšší krytí při plném zatažení.</param>
/// <param name="Threshold">Práh hustoty šumu (<see cref="CloudNoise.DensityAt"/>).</param>
/// <param name="Softness">Šířka přechodu z jasna do zataženo.</param>
/// <param name="Seed">Tvar. Vrstvy mají různý, aby stín neležel přesně pod mrakem.</param>
/// <param name="Color">Barva vrstvy (přímá, bez krytí).</param>
public sealed record CloudLayerSpec(
    int TextureSize,
    float WorldSpan,
    float DriftSpeed,
    float Parallax,
    float MaxOpacity,
    float Threshold,
    float Softness,
    int Seed,
    Rgba Color);

/// <summary>
/// Výřez opakující se textury mraků pro aktuální pohled — v jednotkách
/// „opakování textury" (1 = jedna celá textura), Y dolů jako ve světě.
/// Levý horní roh je zabalený do [0, 1), aby čísla zůstala malá i po
/// hodinách plutí; textura se opakuje, takže na výsledku to nic nemění.
/// </summary>
public readonly record struct CloudWindow(float U0, float V0, float U1, float V1);

/// <summary>
/// Mraky nad městem a jejich stíny na zemi (game-feel-wow.md — „obraz se
/// hýbe, i když se ve městě nic neděje").
///
/// <list type="bullet">
/// <item><description><see cref="Shadows"/>: tmavě modrošedé skvrny plující
/// po zemi. Zastíněné místo dostává světlo z oblohy, ne od slunce, proto
/// chladnější, ne černá.</description></item>
/// <item><description><see cref="OverCity"/>: průsvitné mraky blíž ke kameře.
/// Paralaxa přes 1 je celá iluze hloubky — ve 2D pohledu shora jediné, co
/// vyrobí vzduch mezi kamerou a zemí.</description></item>
/// </list>
///
/// <para><b>Oproti MonoGame:</b> textura MonoGame nesla hustotu v alfě, ale
/// nebyla předvynásobená, takže barva vrstvy se přičítala přes celý obraz
/// (mléčný závoj i za jasna). Tady kryje jen mrak — přesně jak říkal popis
/// původního rendereru.</para>
/// </summary>
public static class CloudLayers
{
    /// <summary>Stíny mraků na zemi.</summary>
    public static readonly CloudLayerSpec Shadows = new(
        TextureSize: 256, WorldSpan: 2400f, DriftSpeed: 14f, Parallax: 1f, MaxOpacity: 0.26f,
        Threshold: 0.42f, Softness: 0.34f, Seed: 1, Color: new Rgba(38, 46, 62));

    /// <summary>
    /// Mraky nad městem: řidší (vyšší práh), rychlejší a nejvýš pod třetinu
    /// krytí — víc by hráči zakrylo město, se kterým si hraje.
    /// </summary>
    public static readonly CloudLayerSpec OverCity = new(
        TextureSize: 256, WorldSpan: 3200f, DriftSpeed: 22f, Parallax: 1.22f, MaxOpacity: 0.30f,
        Threshold: 0.56f, Softness: 0.30f, Seed: 7, Color: new Rgba(232, 238, 248));

    /// <summary>
    /// Jak zataženo je (0–1): z počasí — čím hustší závoj v datech, tím víc
    /// mraků. I za jasna něco zbyde: obloha úplně bez mraků je nuda a hlavně
    /// by se krajina přestala hýbat.
    /// </summary>
    public static float Coverage(GameContent content, int weatherIndex)
    {
        var weather = content.Weather;
        float overcast = weatherIndex >= 0 && weatherIndex < weather.Count ? (float)weather[weatherIndex].TintAlpha : 0f;
        return Math.Clamp(0.35f + overcast, 0f, 1f);
    }

    /// <summary>Krytí vrstvy při daném zatažení; pod setinou se vrstva nekreslí.</summary>
    public static float Opacity(CloudLayerSpec layer, float coverage) =>
        coverage <= 0.01f ? 0f : layer.MaxOpacity * Math.Clamp(coverage, 0f, 1f);

    /// <summary>
    /// Výřez textury pro pohled. Mraky se posouvají ve <b>světě</b>, ne po
    /// obrazovce — jinak by při posunu kamery letěly s ní a vypadaly jako
    /// šmouha na monitoru.
    /// </summary>
    /// <param name="viewMinX">Levý okraj pohledu (světové pixely).</param>
    /// <param name="viewMinY">Horní okraj pohledu.</param>
    /// <param name="viewWidth">Šířka pohledu ve světových pixelech.</param>
    /// <param name="viewHeight">Výška pohledu ve světových pixelech.</param>
    /// <param name="time">Čas plutí (s).</param>
    public static CloudWindow Window(
        CloudLayerSpec layer, float viewMinX, float viewMinY, float viewWidth, float viewHeight, float time)
    {
        float u = (viewMinX * layer.Parallax + AmbientWind.DirectionX * time * layer.DriftSpeed) / layer.WorldSpan;
        float v = (viewMinY * layer.Parallax + AmbientWind.DirectionY * time * layer.DriftSpeed) / layer.WorldSpan;
        u -= MathF.Floor(u);
        v -= MathF.Floor(v);
        return new CloudWindow(u, v, u + viewWidth / layer.WorldSpan, v + viewHeight / layer.WorldSpan);
    }
}
