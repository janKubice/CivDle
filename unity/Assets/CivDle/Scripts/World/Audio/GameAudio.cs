#nullable enable
using System;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Audio;
using UnityEngine;

namespace CivDle.World.Audio
{
    /// <summary>
    /// Zvuk hry v Unity (docs/unity/04-roadmapa.md F6) — engine část MonoGame
    /// <c>GameSounds</c> a <c>AmbientMusic</c>: klipy ze syntézy
    /// (<see cref="SoundSynth"/>, žádné audio assety), bazén hlasů pro zvuky akcí,
    /// zvony zvonohry, hudební smyčka a smyčky na objednávku
    /// (<see cref="CreateLoop"/>) pro kulisu a zvuk města.
    ///
    /// <para><b>Bazén hlasů:</b> pevný počet zdrojů po kruhu — klik nic
    /// nealokuje a když se zvuky nahrnou, přeruší se nejstarší. Hlasitost celé
    /// hry je <see cref="AudioListener.volume"/> (nastavení hráče).</para>
    ///
    /// <para>Žije celou hru (služba v <c>GameServices</c>), proto jeden
    /// posluchač v kořeni přežije výměny scén. Bez zvukového zařízení Unity
    /// zdroje přehrává potichu — zvuk hru nikdy neshodí.</para>
    /// </summary>
    public sealed class GameAudio : IGameSounds, IDisposable
    {
        /// <summary>Kolik zvuků akcí zní naráz; další přeruší nejstarší.</summary>
        public const int VoiceCount = 12;

        private readonly GameObject _root;
        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private readonly AudioClip _chop;
        private readonly AudioClip _place;
        private readonly AudioClip _chime;
        private readonly AudioClip?[] _bells = new AudioClip?[Carillon.Degrees];
        private readonly System.Random _random = new System.Random(0x50D);
        private CarillonConfig? _tuned;
        private LoopVoice? _music;
        private int _nextVoice;

        public GameAudio()
        {
            _root = new GameObject("CivDle Audio");
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            // Žádná scéna posluchače nemá (kamera se skládá v kódu); kdyby ho
            // měla, druhý by Unity každý snímek hlásil jako chybu.
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
            {
                _root.AddComponent<AudioListener>();
            }

            for (int i = 0; i < VoiceCount; i++)
            {
                _voices[i] = NewSource(_root);
            }

            _chop = Clip("chop", SoundSynth.Chop(), SoundSynth.EffectGain);
            _place = Clip("place", SoundSynth.Thud(), SoundSynth.EffectGain);
            _chime = Clip("chime", SoundSynth.Chime(), SoundSynth.EffectGain);
        }

        /// <summary>Hraje hudební smyčka?</summary>
        public bool IsMusicPlaying => _music is { IsPlaying: true };

        /// <summary>Kolik hlasů bazénu právě zní (testy).</summary>
        public int PlayingVoices
        {
            get
            {
                int playing = 0;
                foreach (var voice in _voices)
                {
                    playing += voice.isPlaying ? 1 : 0;
                }

                return playing;
            }
        }

        /// <summary>Kolik zvuků akcí se spustilo od začátku (testy — bez zvukové karty se nedá poslouchat).</summary>
        public int PlayedCount { get; private set; }

        public void PlayChop() => Play(_chop, SoundSynth.ChopVolume, SoundSynth.PitchJitter(_random.NextDouble()));

        public void PlayPlace() => Play(_place, SoundSynth.PlaceVolume, SoundSynth.PitchJitter(_random.NextDouble()));

        public void PlayChime() => Play(_chime, SoundSynth.ChimeVolume, SoundSynth.PitchJitter(_random.NextDouble()));

        /// <summary>Tón zvonohry bez přeladění — rozladěná melodie by zněla falešně. Mimo rozsah (pauza) ticho.</summary>
        public void PlayBell(int degree)
        {
            if (degree >= 0 && degree < _bells.Length && _bells[degree] is { } bell)
            {
                Play(bell, SoundSynth.BellVolume, 1f);
            }
        }

        /// <summary>
        /// Naladí zvony podle dat světa (základní tón, délka tónu). Stejné ladění
        /// se nepřepočítává — volá se při každém vstupu do hry.
        /// </summary>
        public void TuneCarillon(CarillonConfig config)
        {
            if (!config.IsEnabled || (_tuned is { } tuned
                && tuned.BaseFrequency == config.BaseFrequency && tuned.NoteSeconds == config.NoteSeconds))
            {
                return;
            }

            _tuned = config;
            for (int degree = 0; degree < _bells.Length; degree++)
            {
                UnityObjects.Release(_bells[degree]);
                var samples = SoundSynth.Bell(SoundSynth.BellFrequency(config, degree), (float)config.NoteSeconds);
                _bells[degree] = Clip($"bell {degree}", samples, SoundSynth.EffectGain);
            }
        }

        /// <summary>Zapne nebo vypne klidnou hudební smyčku (hraje jen ve hře, ne v menu).</summary>
        public void SetMusic(bool playing)
        {
            if (playing && _music == null)
            {
                _music = CreateLoop("music", SoundSynth.Pad(), SoundSynth.EffectGain);
            }

            _music?.Set(playing ? SoundSynth.MusicVolume : 0f, 0f);
        }

        /// <summary>
        /// Nová smyčka (kulisa, zvuk budov): zdroj na vlastním objektu, potichu.
        /// Vlastník ji uvolní (<see cref="LoopVoice.Dispose"/>).
        /// </summary>
        public LoopVoice CreateLoop(string name, float[] samples, float gain)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(_root.transform, worldPositionStays: false);
            var source = NewSource(holder);
            source.loop = true;
            source.clip = Clip(name, samples, gain);
            return new LoopVoice(holder, source);
        }

        public void Dispose()
        {
            _music?.Dispose();
            _music = null;
            foreach (var bell in _bells)
            {
                UnityObjects.Release(bell);
            }

            UnityObjects.Release(_chop);
            UnityObjects.Release(_place);
            UnityObjects.Release(_chime);
            UnityObjects.Release(_root);
        }

        private void Play(AudioClip clip, float volume, float pitch)
        {
            var voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % VoiceCount;
            voice.Stop();
            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = pitch;
            voice.Play();
            PlayedCount++;
        }

        private static AudioSource NewSource(GameObject holder)
        {
            var source = holder.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f; // 2D: panorama nastavuje mix, ne poloha posluchače
            return source;
        }

        private static AudioClip Clip(string name, float[] samples, float gain)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, SoundSynth.SampleRate, stream: false);
            clip.SetData(SoundSynth.Master(samples, gain), 0);
            return clip;
        }
    }

    /// <summary>
    /// Jedna smyčka (kulisa, druh zvuku budov, hudba). Zticha se zastaví,
    /// ať nedrží hlas; po zesílení naběhne znovu.
    /// </summary>
    public sealed class LoopVoice : IDisposable
    {
        /// <summary>Pod tuhle hlasitost smyčka mlčí a zastaví se.</summary>
        public const float Silence = 0.001f;

        private readonly GameObject _holder;
        private readonly AudioSource _source;

        // Klip zvlášť: při ukončení hry Unity zničí zdroj dřív, než se smyčka
        // uvolní, a sáhnout na zničený zdroj spadne.
        private readonly AudioClip _clip;

        internal LoopVoice(GameObject holder, AudioSource source)
        {
            _holder = holder;
            _source = source;
            _clip = source.clip;
        }

        /// <summary>Hraje smyčka?</summary>
        public bool IsPlaying => _source != null && _source.isPlaying;

        /// <summary>Hlasitost, jak ji smyčka naposledy dostala.</summary>
        public float Volume => _source != null ? _source.volume : 0f;

        /// <summary>Nastaví hlasitost a panorama (−1…1).</summary>
        public void Set(float volume, float pan)
        {
            // Při ukončení hry zničí Unity zdroj zvuku dřív, než scéna uklidí
            // zvukovou kulisu (GameScene.OnDestroy) — pak už není co ztišit.
            if (_source == null)
            {
                return;
            }

            if (volume <= Silence)
            {
                if (_source.isPlaying)
                {
                    _source.Stop();
                }

                _source.volume = 0f;
                return;
            }

            _source.volume = Mathf.Clamp01(volume);
            _source.panStereo = Mathf.Clamp(pan, -1f, 1f);
            if (!_source.isPlaying)
            {
                _source.Play();
            }
        }

        public void Dispose()
        {
            UnityObjects.Release(_clip);
            UnityObjects.Release(_holder);
        }
    }
}
