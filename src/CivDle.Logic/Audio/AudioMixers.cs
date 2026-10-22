using CivDle.Core.Content;
using CivDle.Core.Sim;

namespace CivDle.Logic.Audio;

/// <summary>
/// Zvuky akcí, o které si říká hra a UI (převod rozhraní MonoGame
/// <c>GameSounds</c>). Engine je přehraje; bez zvukového zařízení se nic
/// nestane — zvuk nikdy nesmí shodit hru.
/// </summary>
public interface IGameSounds
{
    /// <summary>Seknutí při ruční těžbě.</summary>
    void PlayChop();

    /// <summary>Žuchnutí při položení budovy (a dopadu rány).</summary>
    void PlayPlace();

    /// <summary>Příjemné cinknutí — dobrá zpráva (úkol, achievement, Vzestup, výzkum).</summary>
    void PlayChime();

    /// <summary>Jeden tón zvonohry (stupeň stupnice); mimo rozsah ticho.</summary>
    void PlayBell(int degree);
}

/// <summary>Ticho — testy a hra bez zvukového zařízení.</summary>
public sealed class SilentSounds : IGameSounds
{
    public static readonly SilentSounds Instance = new();

    public void PlayChop()
    {
    }

    public void PlayPlace()
    {
    }

    public void PlayChime()
    {
    }

    public void PlayBell(int degree)
    {
    }
}

/// <summary>
/// Výběr a prolínání kulis (převod logiky MonoGame <c>AmbientSoundscape</c>):
/// která kulisa sedí na biom pod městem a počasí, a plynulý přechod — stará
/// se ztiší, nová naběhne, aby zvuk nepřeskakoval. Kulisa vázaná na počasí
/// má přednost: v lese, kde se žene bouřka, má být slyšet bouřka.
/// </summary>
public sealed class AmbienceMixer
{
    /// <summary>Kolik sekund trvá prolnutí o jednotku hlasitosti.</summary>
    public const float FadeSecondsPerUnit = 1.5f;

    private readonly IReadOnlyList<AmbienceDef> _defs;
    private readonly float[] _volume;

    public AmbienceMixer(IReadOnlyList<AmbienceDef> defs)
    {
        _defs = defs;
        _volume = new float[defs.Count];
    }

    /// <summary>Kolik kulis je v datech.</summary>
    public int Count => _defs.Count;

    /// <summary>Kulisa, ke které se prolíná; −1 = žádná.</summary>
    public int Active { get; private set; } = -1;

    /// <summary>Hlasitost kulisy teď (0–1).</summary>
    public float VolumeOf(int index) => _volume[index];

    /// <summary>Posune prolínání ke kulise pro daný biom a počasí.</summary>
    public void Update(float dt, int biomeIndex, int weatherIndex)
    {
        Active = Select(biomeIndex, weatherIndex);
        float step = dt / FadeSecondsPerUnit;
        for (int i = 0; i < _defs.Count; i++)
        {
            float target = i == Active ? (float)_defs[i].Volume : 0f;
            _volume[i] = target > _volume[i] ? Math.Min(target, _volume[i] + step) : Math.Max(target, _volume[i] - step);
        }
    }

    /// <summary>Ztiší vše (odchod ze hry).</summary>
    public void Stop()
    {
        Array.Clear(_volume, 0, _volume.Length);
        Active = -1;
    }

    private int Select(int biomeIndex, int weatherIndex)
    {
        for (int i = 0; i < _defs.Count; i++)
        {
            if (_defs[i].IsWeatherBound && _defs[i].Matches(biomeIndex, weatherIndex))
            {
                return i;
            }
        }

        for (int i = 0; i < _defs.Count; i++)
        {
            if (!_defs[i].IsWeatherBound && _defs[i].Matches(biomeIndex, weatherIndex))
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>
/// Prostorový zvuk města (převod logiky MonoGame <c>SpatialSoundscape</c>):
/// co je kolem kamery slyšet (přepočet pětkrát za sekundu přes index
/// zástavby, mix řeší <see cref="SpatialMix"/>) a plynulé dorovnání
/// hlasitosti — skoky by cvakaly. Engine jen nastaví smyčky.
/// </summary>
public sealed class CityAudioMixer
{
    /// <summary>Jak rychle se hlasitost dorovnává (za sekundu).</summary>
    public const float FadePerSecond = 2.2f;

    /// <summary>Jak často se přepočítá, co je slyšet — město se za 200 ms nezmění.</summary>
    public const float RefreshSeconds = 0.2f;

    /// <summary>Počet druhů zvuku budov.</summary>
    public static readonly int KindCount = Enum.GetValues(typeof(SoundLoop)).Length;

    private readonly GameContent _content;
    private readonly SoundMix[] _target = new SoundMix[KindCount];
    private readonly float[] _volume = new float[KindCount];
    private readonly List<int> _nearby = new();
    private float _sinceRefresh = RefreshSeconds; // první snímek hned spočítá

    public CityAudioMixer(GameContent content) => _content = content;

    /// <summary>Hlasitost druhu, jak zrovna zní.</summary>
    public float VolumeOf(SoundLoop loop) => _volume[(int)loop];

    /// <summary>Panorama druhu −1…1.</summary>
    public float PanOf(SoundLoop loop) => _target[(int)loop].Pan;

    /// <summary>
    /// Posune mix. Výřez kamery je v dlaždicích; poslouchá se ze středu kamery.
    /// </summary>
    public void Update(float dt, Simulation simulation, int minX, int minY, int maxX, int maxY, double listenerX, double listenerY)
    {
        _sinceRefresh += dt;
        if (_sinceRefresh >= RefreshSeconds)
        {
            _sinceRefresh = 0f;
            simulation.BuildingsIn(minX, minY, maxX, maxY, _nearby);
            SpatialMix.Compute(_content, simulation.Buildings, _nearby, listenerX, listenerY, _target);
        }

        for (int kind = 0; kind < KindCount; kind++)
        {
            _volume[kind] += Math.Max(-dt * FadePerSecond, Math.Min(dt * FadePerSecond, _target[kind].Volume - _volume[kind]));
        }
    }

    /// <summary>Ztiší všechno (odchod ze hry).</summary>
    public void Stop()
    {
        Array.Clear(_volume, 0, _volume.Length);
        Array.Clear(_target, 0, _target.Length);
    }
}

/// <summary>
/// Přehrávač melodie zvonohry: tón po tónu, v čase (převod MonoGame
/// <c>CarillonPlayer</c>). Tóny musí zaznít <b>s odstupem</b>, jinak
/// z melodie vznikne akord. Simulaci jen čte (melodii a počítadlo zvonění).
/// </summary>
public sealed class CarillonPlayer
{
    private readonly IGameSounds _sounds;
    private readonly double _noteSeconds;
    private long _lastRing;
    private int _note = -1;
    private double _sinceNote;
    private int[] _tune = Array.Empty<int>();
    private int _sounding = -1;
    private double _sinceSounded;

    public CarillonPlayer(IGameSounds sounds, double noteSeconds)
    {
        _sounds = sounds;
        _noteSeconds = Math.Max(0.05, noteSeconds);
    }

    /// <summary>Hraje se právě?</summary>
    public bool IsPlaying => _note >= 0;

    /// <summary>Který tón melodie je na řadě; −1 = nehraje se.</summary>
    public int CurrentNote => _note;

    /// <summary>
    /// Který tón melodie právě zní (po dobu jednoho tónu, i ten poslední);
    /// −1 = ticho. Podle něj notový editor zvýrazní sloupec.
    /// </summary>
    public int SoundingNote => _sinceSounded < _noteSeconds ? _sounding : -1;

    /// <summary>Spustí melodii od začátku (kopie — hráč smí melodii přepsat za hraní).</summary>
    public void Play(IReadOnlyList<int> tune)
    {
        if (tune.Count == 0)
        {
            return;
        }

        if (_tune.Length != tune.Count)
        {
            _tune = new int[tune.Count];
        }

        for (int i = 0; i < tune.Count; i++)
        {
            _tune[i] = tune[i];
        }

        _note = 0;
        _sinceNote = _noteSeconds; // první tón hned
    }

    /// <summary>Posune přehrávání; spustí novou melodii, když simulace ohlásila zvonění (slavnost).</summary>
    public void Update(double deltaSeconds, Simulation simulation)
    {
        if (simulation.CarillonRings != _lastRing)
        {
            _lastRing = simulation.CarillonRings;
            Play(simulation.Carillon.Notes);
        }

        _sinceSounded += deltaSeconds;
        if (_note < 0)
        {
            return;
        }

        _sinceNote += deltaSeconds;
        while (_note >= 0 && _sinceNote >= _noteSeconds)
        {
            _sinceNote -= _noteSeconds;
            _sounds.PlayBell(_tune[_note]);
            _sounding = _note;
            _sinceSounded = _sinceNote;
            if (++_note >= _tune.Length)
            {
                _note = -1;
            }
        }
    }

    /// <summary>
    /// Srovná se se simulací bez hraní — po načtení savu by zvonohra jinak
    /// uvítala hráče melodií za slavnost, která proběhla před dvěma hodinami.
    /// </summary>
    public void Resync(Simulation simulation)
    {
        _lastRing = simulation.CarillonRings;
        _note = -1;
        _sounding = -1;
    }
}
