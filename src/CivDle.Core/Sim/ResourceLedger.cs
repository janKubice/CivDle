namespace CivDle.Core.Sim;

/// <summary>
/// Na co se surovina spotřebovala. Tooltip z toho skládá odpověď na „proč mi
/// jídla ubývá" a guvernér podle toho pozná spotřebu, kterou jeho rezerva
/// nezastaví.
/// </summary>
public enum ConsumptionKind
{
    /// <summary>Vstupy výrobních receptů (pila bere dřevo).</summary>
    Recipes,

    /// <summary>Nákupy hráče i automatiky: stavby, výzkum, silnice, zakázky, události, modlitby.</summary>
    Purchases,

    /// <summary>Co snědí lidé.</summary>
    People,

    /// <summary>Palivo na topení v zimě.</summary>
    Heating,

    /// <summary>Údržba služeb a čističek.</summary>
    Upkeep,

    /// <summary>Opotřebení nástrojů při práci.</summary>
    Tools,

    /// <summary>
    /// Vývoz obchodní trasou na jiný svět. Jako nákupy se nepočítá do
    /// souhrnného toku (<see cref="ResourceLedger.SteadyTotal"/>) — obchod
    /// s neaktivním světem vede trasa sama, jinak by se odečetl dvakrát.
    /// </summary>
    Export,
}

/// <summary>
/// Kolik se které suroviny za sekundu <b>vyrobí</b>, kolik <b>spotřebuje</b>
/// a kolik <b>propadne</b> do plného skladu.
///
/// <para>Proč to nejde vyčíst ze stavu skladu: hráč dosud viděl jen čistý tok
/// (rozdíl zásoby mezi dvěma vzorky). Z toho se nedá poznat rozdíl mezi
/// „nevyrábí se" a „vyrábí se a hned se to spotřebuje" — a to jsou dvě úplně
/// jiné situace s úplně jiným řešením. Navíc se zásoba zaráží o strop skladu,
/// takže při plném skladu vypadá výroba jako nula.</para>
///
/// <para><b>Propad</b> je vlastní číslo schválně. Plný sklad výrobu nezastaví,
/// přebytek mizí — je to záměr hry (žádný trest, jen motivace stavět sklady),
/// ale hráč to nemá jak zjistit. Tohle je ten ukazatel.</para>
///
/// <para>Vrstva: datová evidence uvnitř simulace. Předalokovaná pole, žádná
/// alokace v tiku, žádný slovník. Do savu nepatří — je to okno do právě
/// běžící ekonomiky, po načtení se naplní za pár tiků samo.</para>
/// </summary>
public sealed class ResourceLedger
{
    /// <summary>
    /// Jak rychle se hlášená hodnota přibližuje naměřené.
    ///
    /// <para>Vyhlazuje se, protože výroba běží v dávkách: jedna dílna dokončí
    /// cyklus v jednom tiku a pak deset tiků nic. Bez vyhlazení by ukazatel
    /// blikal mezi nulou a špičkou a nešlo by z něj číst vůbec nic.</para>
    ///
    /// <para>Číslo musí být <b>pomalejší než perioda dávek</b>, jinak vyhlazení
    /// nepomůže. Test to odhalil na hodnotě 0,12: mezi dvěma cykly (deset tiků)
    /// hodnota spadla na třetinu, takže ukazatel místo blikání aspoň dýchal —
    /// pořád ale nešlo přečíst, kolik se doopravdy vyrábí. Tady je časová
    /// konstanta zhruba tři sekundy, což přebije i pomalejší recepty.</para>
    /// </summary>
    private const double Smoothing = 0.03;

    /// <summary>Kolik druhů spotřeby se eviduje zvlášť.</summary>
    public const int KindCount = 7;

    private readonly double[] _producedTick;
    private readonly double[] _wastedTick;

    // Dovoz obchodními trasami: vlastní řádek, ne výroba — hráč má vidět,
    // odkud surovina je, a souhrnný tok ho nesmí započítat (viz Export).
    private readonly double[] _importedTick;
    private readonly double[] _imported;

    private readonly double[] _produced;
    private readonly double[] _consumed;
    private readonly double[] _wasted;

    /// <summary>Spotřeba po druzích: [druh][surovina]. Celková je jejich součet.</summary>
    private readonly double[][] _consumedByKindTick;
    private readonly double[][] _consumedByKind;

    /// <summary>Průběžný součet čistého toku bez nákupů (viz <see cref="SteadyTotal"/>).</summary>
    private readonly double[] _steadyTotal;

    public ResourceLedger(int resourceCount)
    {
        _producedTick = new double[resourceCount];
        _wastedTick = new double[resourceCount];
        _importedTick = new double[resourceCount];
        _imported = new double[resourceCount];
        _produced = new double[resourceCount];
        _consumed = new double[resourceCount];
        _wasted = new double[resourceCount];
        _steadyTotal = new double[resourceCount];
        _consumedByKindTick = new double[KindCount][];
        _consumedByKind = new double[KindCount][];
        for (int k = 0; k < KindCount; k++)
        {
            _consumedByKindTick[k] = new double[resourceCount];
            _consumedByKind[k] = new double[resourceCount];
        }
    }

    /// <summary>Kolik surovin evidence sleduje.</summary>
    public int Count => _produced.Length;

    /// <summary>Zapíše vyrobené množství (to, co se opravdu vešlo do skladu).</summary>
    public void RecordProduced(int resourceIndex, double amount)
    {
        if (amount > 0)
        {
            _producedTick[resourceIndex] += amount;
        }
    }

    /// <summary>Zapíše spotřebu vstupů výrobního receptu.</summary>
    public void RecordConsumed(int resourceIndex, double amount) =>
        RecordConsumed(resourceIndex, amount, ConsumptionKind.Recipes);

    /// <summary>
    /// Zapíše spotřebu s důvodem. Každý odběr ze skladu sem musí dojít — jinak
    /// tooltip lže: u jídla ukazoval „spotřeba 0", zatímco ho lidé jedli
    /// a zásoba padala k nule.
    /// </summary>
    public void RecordConsumed(int resourceIndex, double amount, ConsumptionKind kind)
    {
        if (amount > 0)
        {
            _consumedByKindTick[(int)kind][resourceIndex] += amount;
        }
    }

    /// <summary>Zapíše, co přivezla obchodní trasa (to, co se vešlo do skladu).</summary>
    public void RecordImported(int resourceIndex, double amount)
    {
        if (amount > 0)
        {
            _importedTick[resourceIndex] += amount;
        }
    }

    /// <summary>Zapíše, co se vyrobilo, ale nevešlo do skladu.</summary>
    public void RecordWasted(int resourceIndex, double amount)
    {
        if (amount > 0)
        {
            _wastedTick[resourceIndex] += amount;
        }
    }

    /// <summary>
    /// Uzavře tik: přepočte nasbírané množství na sekundu a přiblíží k němu
    /// hlášenou hodnotu. Volá se právě jednou za tik, na jeho konci.
    /// </summary>
    public void EndTick(double ticksPerSecond)
    {
        for (int i = 0; i < _produced.Length; i++)
        {
            // Součet dřív, než Roll tikové hodnoty vynuluje.
            double steady = _producedTick[i] + _wastedTick[i];
            for (int k = 0; k < KindCount; k++)
            {
                if (k != (int)ConsumptionKind.Purchases && k != (int)ConsumptionKind.Export)
                {
                    steady -= _consumedByKindTick[k][i];
                }
            }

            _steadyTotal[i] += steady;

            Roll(_produced, _producedTick, i, ticksPerSecond);
            Roll(_wasted, _wastedTick, i, ticksPerSecond);
            Roll(_imported, _importedTick, i, ticksPerSecond);

            double total = 0;
            for (int k = 0; k < KindCount; k++)
            {
                Roll(_consumedByKind[k], _consumedByKindTick[k], i, ticksPerSecond);
                total += _consumedByKind[k][i];
            }

            _consumed[i] = total;
        }
    }

    /// <summary>Kolik se suroviny vyrobí za sekundu.</summary>
    public double ProducedPerSecond(int resourceIndex) => _produced[resourceIndex];

    /// <summary>Kolik suroviny za sekundu přivezou obchodní trasy.</summary>
    public double ImportedPerSecond(int resourceIndex) => _imported[resourceIndex];

    /// <summary>Kolik suroviny za sekundu přibývá odkudkoli — výroba i dovoz („teče vůbec?").</summary>
    public double InflowPerSecond(int resourceIndex) => _produced[resourceIndex] + _imported[resourceIndex];

    /// <summary>
    /// Průběžný součet čistého toku <b>bez nákupů</b> od startu evidence: co se
    /// vyrobilo (i do plného skladu) minus to, co spotřebovaly výroba, lidé,
    /// topení, údržba a nástroje.
    ///
    /// <para>Proč součet, a ne vyhlazené <c>…PerSecond</c>: výroba chodí po
    /// dávkách a vyhlazená hodnota kolísá podle toho, jak dávno byla poslední
    /// dávka — změřeno 14 % nad skutečností. Rozdíl dvou součtů dělený délkou
    /// okna je přesný průměr. Používá ho odhad při dohánění offline času;
    /// nákupy tam dělá guvernér zvlášť, proto se nepočítají.</para>
    /// </summary>
    public double SteadyTotal(int resourceIndex) => _steadyTotal[resourceIndex];

    /// <summary>Kolik se jí za sekundu spotřebuje (všemi způsoby dohromady).</summary>
    public double ConsumedPerSecond(int resourceIndex) => _consumed[resourceIndex];

    /// <summary>Kolik se jí za sekundu spotřebuje daným způsobem.</summary>
    public double ConsumedPerSecond(int resourceIndex, ConsumptionKind kind) =>
        _consumedByKind[(int)kind][resourceIndex];

    /// <summary>
    /// Spotřeba, kterou rezerva guvernéra nezastaví — to, co snědí lidé. Když sní
    /// celý přítok, našetřit se nedá, ať se čeká jak dlouho chce. (Výroba,
    /// topení, údržba i nástroje rezervu respektují, viz <see cref="ConstructionClaim"/>.)
    /// </summary>
    public double UncontrolledPerSecond(int resourceIndex) =>
        _consumedByKind[(int)ConsumptionKind.People][resourceIndex];

    /// <summary>Kolik jí za sekundu propadne do plného skladu.</summary>
    public double WastedPerSecond(int resourceIndex) => _wasted[resourceIndex];

    /// <summary>Čistý tok: co přibývá (kladné) nebo ubývá (záporné).</summary>
    public double NetPerSecond(int resourceIndex) =>
        _produced[resourceIndex] + _imported[resourceIndex] - _consumed[resourceIndex];

    /// <summary>
    /// Vyhlazené hodnoty jedné suroviny pro save: výroba, propad a spotřeba po
    /// druzích. Guvernér se podle evidence rozhoduje („teče to dřevo?"), takže
    /// načtená hra ji musí mít stejnou — jinak by se rozešla s tou, co běžela dál.
    /// </summary>
    internal (double Produced, double Wasted, double[] ConsumedByKind) Export(int resourceIndex)
    {
        var byKind = new double[KindCount];
        for (int k = 0; k < KindCount; k++)
        {
            byKind[k] = _consumedByKind[k][resourceIndex];
        }

        return (_produced[resourceIndex], _wasted[resourceIndex], byKind);
    }

    /// <summary>Obnoví vyhlazené hodnoty jedné suroviny ze savu.</summary>
    internal void Import(int resourceIndex, double produced, double wasted, IReadOnlyList<double> consumedByKind)
    {
        _produced[resourceIndex] = produced;
        _wasted[resourceIndex] = wasted;
        double total = 0;
        for (int k = 0; k < KindCount && k < consumedByKind.Count; k++)
        {
            _consumedByKind[k][resourceIndex] = consumedByKind[k];
            total += consumedByKind[k];
        }

        _consumed[resourceIndex] = total;
    }

    /// <summary>Vyprázdní evidenci — po Vzestupu je předchozí ekonomika nezajímavá.</summary>
    public void Reset()
    {
        Array.Clear(_producedTick, 0, _producedTick.Length);
        Array.Clear(_wastedTick, 0, _wastedTick.Length);
        Array.Clear(_importedTick, 0, _importedTick.Length);
        Array.Clear(_imported, 0, _imported.Length);
        Array.Clear(_produced, 0, _produced.Length);
        Array.Clear(_consumed, 0, _consumed.Length);
        Array.Clear(_wasted, 0, _wasted.Length);
        for (int k = 0; k < KindCount; k++)
        {
            Array.Clear(_consumedByKindTick[k], 0, _consumedByKindTick[k].Length);
            Array.Clear(_consumedByKind[k], 0, _consumedByKind[k].Length);
        }
    }

    private static void Roll(double[] reported, double[] tick, int index, double ticksPerSecond)
    {
        double measured = tick[index] * ticksPerSecond;
        reported[index] += (measured - reported[index]) * Smoothing;
        tick[index] = 0;
    }
}
