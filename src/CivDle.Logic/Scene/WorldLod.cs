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

    private static int _individualScopes;

    /// <summary>Kreslí se při tomhle přiblížení jednotlivé objekty světa?</summary>
    public static bool ShowsIndividuals(float zoom) => zoom >= AggregateZoom || _individualScopes > 0;

    /// <summary>
    /// Po dobu rozsahu se svět kreslí vždy po jednotlivcích (sdílecí karta,
    /// video, trailer — v MonoGame je kreslil svět bez souhrnného pohledu,
    /// <c>WorldScene</c>; náhled traileru v polovičním rozlišení by jinak
    /// z městečka udělal čtverečky). Používej s <c>using</c>.
    /// </summary>
    public static IDisposable Individuals()
    {
        _individualScopes++;
        return new Scope();
    }

    private sealed class Scope : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _individualScopes--;
            }
        }
    }
}
