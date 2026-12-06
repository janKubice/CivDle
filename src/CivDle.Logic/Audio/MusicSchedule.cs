using CivDle.Core.Content;

namespace CivDle.Logic.Audio;

/// <summary>
/// Co má právě hrát za hudbu: skladba podle místa hry (menu, galaxie, svět)
/// a ticho mezi opakováními. Čistá logika bez enginu - přehrávač v Unity
/// (<c>MusicPlayer</c>) se jen ptá, kterou skladbu mít nahranou a jestli ji
/// má teď pustit, a hlásí, kdy skladba dohrála.
///
/// <para><b>Proč zvlášť:</b> prolínání a načítání souborů je věc enginu, ale
/// „po skončení chvíli ticho, pak znovu; jinde jiná skladba" je pravidlo,
/// které se dá otestovat bez zvukové karty.</para>
/// </summary>
public sealed class MusicSchedule
{
    private readonly MusicCatalog _catalog;
    private readonly Random _random;
    private float _silenceLeft;

    /// <param name="catalog">Hudba z dat.</param>
    /// <param name="seed">Seed délky ticha (ticho nemusí být stejné v každé hře, ale v testu ano).</param>
    public MusicSchedule(MusicCatalog catalog, int seed)
    {
        _catalog = catalog;
        _random = new Random(seed);
    }

    /// <summary>Místo hry, pro které se hudba vybírá (null = ještě žádné).</summary>
    public string? Context { get; private set; }

    /// <summary>Skladba pro aktuální místo; null = ticho (místo bez hudby).</summary>
    public MusicTrackDef? Track { get; private set; }

    /// <summary>Běží ticho mezi opakováními?</summary>
    public bool InSilence => _silenceLeft > 0f;

    /// <summary>
    /// Hráč je jinde (menu, galaxie, jiný svět). Když tam hraje jiná skladba,
    /// vrátí true - přehrávač ji má prolnout a pustit hned, bez čekání na ticho.
    /// Stejná skladba (třeba návrat z galaxie na svět bez vlastní hudby) hraje dál.
    /// </summary>
    public bool SetContext(string context)
    {
        if (context == Context)
        {
            return false;
        }

        Context = context;
        var track = _catalog.TrackFor(context);
        if (track?.Id == Track?.Id)
        {
            return false;
        }

        Track = track;
        _silenceLeft = 0f;
        return true;
    }

    /// <summary>Skladba dohrála: začne ticho náhodné délky z dat.</summary>
    public void TrackEnded()
    {
        double min = _catalog.SilenceMinSeconds, max = _catalog.SilenceMaxSeconds;
        _silenceLeft = (float)(min + (_random.NextDouble() * (max - min)));
    }

    /// <summary>
    /// Odpočítá ticho. Vrací true v okamžiku, kdy ticho skončilo a skladba se
    /// má pustit znovu od začátku.
    /// </summary>
    public bool Update(float dt)
    {
        if (_silenceLeft <= 0f)
        {
            return false;
        }

        _silenceLeft -= dt;
        return _silenceLeft <= 0f && Track != null;
    }
}
