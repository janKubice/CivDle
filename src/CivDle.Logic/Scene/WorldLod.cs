namespace CivDle.Logic.Scene;

/// <summary>
/// Prahy přiblížení, podle kterých se svět kreslí po jednotlivcích, nebo
/// souhrnně (game-feel-wow.md: „koukni, jak to vyrostlo").
///
/// <para>Přeneseno z MonoGame <c>CityScaleRenderer.ThresholdZoom</c>. Na
/// prahu se musí shodnout víc vrstev (budovy, silnice, chodci, pohled
/// z výšky), proto leží tady a ne v jedné z nich.</para>
/// </summary>
public static class WorldLod
{
    /// <summary>
    /// Pod tímhle přiblížením se místo jednotlivých budov kreslí upečená
    /// hustota zástavby. Na rozdíl od <see cref="DetailLevel"/> se neškáluje
    /// kvalitou — je to změna pohledu, ne šetření výkonem.
    /// </summary>
    public const float AggregateZoom = 0.5f;

    /// <summary>Kreslí se při tomhle přiblížení jednotlivé objekty světa?</summary>
    public static bool ShowsIndividuals(float zoom) => zoom >= AggregateZoom;
}
