using CivDle.Core.Sim;
using CivDle.Logic.Primitives;

namespace CivDle.Logic.Ui;

/// <summary>
/// Modlitba čekající na cíl na mapě (převod <c>_pendingPrayer</c>
/// z MonoGame <c>GameplayScreen</c>). Obrazovka modliteb se zavře, hráč
/// klikne na mapu a teprve ten klik modlitbu pronese — přivolat meteorit
/// naslepo z menu by byla past, ne rozhodnutí.
///
/// <para>Čekající modlitba má při kliku přednost před nástroji i ručním
/// sběrem: ty klik spolknou a modlitba by zmizela do prázdna (přesně tenhle
/// bug dělal z meteoritu tlačítko, po kterém se nic nedělo). Pořadí hlídá
/// vstupní vrstva; tahle třída drží jen stav a pravidla.</para>
/// </summary>
public sealed class PrayerTargeting
{
    /// <summary>Index modlitby, která čeká na cíl; −1 = žádná.</summary>
    public int PrayerIndex { get; private set; } = -1;

    /// <summary>Síla čekající modlitby.</summary>
    public int Strength { get; private set; } = 1;

    /// <summary>Čeká modlitba na cíl?</summary>
    public bool IsActive => PrayerIndex >= 0;

    /// <summary>Modlitba čeká na ukázání cíle; další klik do mapy ji pronese.</summary>
    public void Start(int prayerIndex, int strength)
    {
        PrayerIndex = prayerIndex;
        Strength = strength;
    }

    /// <summary>Zruší čekající modlitbu (pravý klik, Escape); vrací, jestli nějaká čekala.</summary>
    public bool Cancel()
    {
        bool was = IsActive;
        PrayerIndex = -1;
        return was;
    }

    /// <summary>
    /// Pronese čekající modlitbu na dlaždici a přestane čekat — i když nebe
    /// nevyslyší (víra se utratila, druhý pokus je nový klik v obrazovce).
    /// </summary>
    public PrayerOutcome Resolve(Simulation simulation, int tileX, int tileY)
    {
        if (!IsActive)
        {
            return PrayerOutcome.Unavailable;
        }

        int index = PrayerIndex;
        PrayerIndex = -1;
        return simulation.TryPray(index, Strength, tileX, tileY);
    }

    /// <summary>
    /// Hláška po modlitbě: klíč textu a barva; <c>false</c>, když se nemá
    /// hlásit nic (nedostatek víry tlačítko vůbec nenabídne).
    /// Minutá rána není nic — je to rána jinde, a hráč to musí vědět dřív,
    /// než začne hledat, co se stalo s jeho čtvrtí.
    /// </summary>
    public static bool OutcomeToast(PrayerOutcome outcome, out string key, out Rgba color)
    {
        switch (outcome)
        {
            case PrayerOutcome.Answered:
                key = "toast.prayerAnswered";
                color = UiPalette.TextBright;
                return true;
            case PrayerOutcome.Unanswered:
                key = "toast.prayerUnanswered";
                color = UiPalette.TextDim;
                return true;
            case PrayerOutcome.Strayed:
                key = "toast.prayerStrayed";
                color = UiPalette.Warn;
                return true;
            default:
                key = string.Empty;
                color = UiPalette.Text;
                return false;
        }
    }
}
