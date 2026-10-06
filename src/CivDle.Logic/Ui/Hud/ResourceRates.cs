using CivDle.Core.Sim;

namespace CivDle.Logic.Ui.Hud;

/// <summary>
/// Přírůstek surovin za sekundu pro lištu („+3/s") a hlídač přetékajících
/// skladů — převod <c>SampleRates</c> a <c>WarnAboutFullStorage</c>
/// z MonoGame <c>GameplayScreen</c>.
///
/// <para><b>Proč vzorkování a vyhlazení:</b> výroba je po dávkách — v jedné
/// sekundě se dokončí pět cyklů a v další žádný. Odečet jednou za sekundu
/// skákal; vzorek čtyřikrát za sekundu, ke kterému se hodnota jen přibližuje,
/// dýchá a dá se z něj číst trend.</para>
///
/// <para><b>Plný sklad:</b> idle konvence je nechat přebytek propadnout bez
/// trestu — jenže pak se hráč nedozví, že hodinu vyrábí do prázdna. Hlášení
/// chodí nejvýš jednou za <see cref="FullStorageCooldownSeconds"/> a jen
/// u surovin, které opravdu tečou.</para>
///
/// <para>Bez alokací: seznam přetékajících surovin plní volající do svého.</para>
/// </summary>
public sealed class ResourceRates
{
    /// <summary>Jak často se odečítá přírůstek (s).</summary>
    public const float SampleSeconds = 0.25f;

    /// <summary>Jak rychle vyhlazená rychlost dojíždí k naměřené (0–1 na vzorek).</summary>
    public const double Smoothing = 0.25;

    /// <summary>Jak dlouho mlčet o jedné a téže přetékající surovině (s).</summary>
    public const float FullStorageCooldownSeconds = 120f;

    private readonly double[] _previous;
    private readonly double[] _perSecond;
    private readonly float[] _fullCooldown;
    private float _timer;

    public ResourceRates(int resourceCount)
    {
        _previous = new double[resourceCount];
        _perSecond = new double[resourceCount];
        _fullCooldown = new float[resourceCount];
    }

    /// <summary>Vyhlazený přírůstek suroviny za sekundu.</summary>
    public double PerSecond(int resourceIndex) => _perSecond[resourceIndex];

    /// <summary>
    /// Začne měřit od stavu simulace (start, načtení savu, Vzestup) — bez
    /// skoku za suroviny, které už ve skladu byly.
    /// </summary>
    public void Reset(Simulation simulation)
    {
        for (int i = 0; i < _previous.Length; i++)
        {
            _previous[i] = simulation.GetResource(i);
            _perSecond[i] = 0;
        }

        _timer = 0f;
    }

    /// <summary>
    /// Posune měření o <paramref name="deltaTime"/> (reálný čas). Vrací
    /// <c>true</c>, když proběhl vzorek — pak má smysl obnovit bubliny
    /// a počty v legendách (nízká frekvence). Suroviny, jejichž sklad právě
    /// přetekl a smí se ohlásit, přidá do <paramref name="fullStorage"/>.
    /// </summary>
    public bool Update(float deltaTime, Simulation simulation, List<int>? fullStorage = null)
    {
        _timer += deltaTime;
        if (_timer < SampleSeconds)
        {
            return false;
        }

        for (int i = 0; i < _perSecond.Length; i++)
        {
            double now = simulation.GetResource(i);
            double measured = (now - _previous[i]) / _timer;
            _perSecond[i] += (measured - _perSecond[i]) * Smoothing;
            _previous[i] = now;
        }

        _timer = 0f;
        WatchFullStorage(simulation, fullStorage);
        return true;
    }

    private void WatchFullStorage(Simulation simulation, List<int>? fullStorage)
    {
        for (int i = 0; i < _perSecond.Length; i++)
        {
            if (_fullCooldown[i] > 0)
            {
                _fullCooldown[i] -= SampleSeconds;
                continue;
            }

            if (!simulation.IsResourceKnown(i) || _perSecond[i] <= 0.01)
            {
                continue;
            }

            double cap = simulation.GetStorageCap(i);
            if (cap <= 0 || simulation.GetResource(i) < cap - 0.001)
            {
                continue;
            }

            _fullCooldown[i] = FullStorageCooldownSeconds;
            fullStorage?.Add(i);
        }
    }
}
