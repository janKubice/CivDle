namespace CivDle.Art.Scene;

/// <summary>
/// Příjemce, který umí k obdélníkům přibalit fázi mihotání — jas pak počítá
/// shader podle času animací a malíř nemusí kreslit snímek po snímku.
///
/// <para><b>Proč:</b> okna mihotají pomalými vlnami
/// (<see cref="NightLightsPainter.Flicker"/>). Kreslit je za snímek znamenalo
/// zblízka projít tisíce oken každý snímek (3–7 ms). Upečená síť s fází
/// v každém vrcholu stojí za snímek nic.</para>
///
/// <para>Volitelné: příjemce bez téhle schopnosti (testy, MonoGame
/// porovnání) dostane obdélníky se stálým jasem.</para>
/// </summary>
public interface IFlickerSink
{
    /// <summary>
    /// Fáze mihotání (radiány) pro všechny další obdélníky; <c>null</c> =
    /// stálé světlo.
    /// </summary>
    void SetFlicker(float? phase);
}
