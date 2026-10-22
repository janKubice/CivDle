#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Core.Content;
using CivDle.Core.Sim;
using CivDle.Logic.Audio;
using CivDle.Logic.Scene;

namespace CivDle.World.Audio
{
    /// <summary>
    /// Zvuk rozehrané hry (převod MonoGame <c>AmbientSoundscape</c>,
    /// <c>SpatialSoundscape</c> a zvonohry v <c>GameplayScreen</c>): kulisa
    /// podle biomu pod městem a počasí, zvuk budov kolem kamery, melodie
    /// zvonohry o slavnosti a hudební smyčka.
    ///
    /// <para>Co a jak hlasitě zní, rozhodují mixy bez enginu
    /// (<see cref="AmbienceMixer"/>, <see cref="CityAudioMixer"/>,
    /// <see cref="CarillonPlayer"/>, testované); tahle třída jen promítne
    /// hlasitosti do smyček <see cref="GameAudio"/>. Simulaci jen čte.</para>
    ///
    /// <para>Smyčky se syntetizují líně, až je poprvé slyšet — kulisa, kam se
    /// hráč nedostane, se nikdy nespočítá. Žije se scénou; po odchodu (jiný
    /// svět, menu) se smyčky uvolní a hudba ztichne.</para>
    /// </summary>
    public sealed class GameSoundscape : IDisposable
    {
        /// <summary>Pod tuhle hlasitost se smyčka budov ani nevyrobí (MonoGame práh).</summary>
        public const float CityThreshold = 0.01f;

        private readonly GameAudio _audio;
        private readonly IReadOnlyList<AmbienceDef> _defs;
        private readonly LoopVoice?[] _ambienceVoices;
        private readonly LoopVoice?[] _cityVoices = new LoopVoice?[CityAudioMixer.KindCount];

        public GameSoundscape(GameAudio audio, Simulation simulation)
        {
            _audio = audio;
            var content = simulation.Content;
            _defs = content.Ambience;
            _ambienceVoices = new LoopVoice?[_defs.Count];
            Ambience = new AmbienceMixer(_defs);
            City = new CityAudioMixer(content);
            Carillon = new CarillonPlayer(audio, content.Carillon.NoteSeconds);
            Carillon.Resync(simulation); // načtená hra nemá uvítat melodií za dávnou slavnost
            audio.TuneCarillon(content.Carillon);
            audio.SetMusic(true);
        }

        /// <summary>Výběr a prolínání kulis.</summary>
        public AmbienceMixer Ambience { get; }

        /// <summary>Zvuk budov kolem kamery.</summary>
        public CityAudioMixer City { get; }

        /// <summary>Přehrávač melodie zvonohry (i ukázka z notového editoru).</summary>
        public CarillonPlayer Carillon { get; }

        /// <summary>Posune mix (reálný čas — zvuk běží i v pauze a nad dialogy).</summary>
        public void Update(float dt, Simulation simulation, Camera2D camera)
        {
            Ambience.Update(dt, simulation.CityBiome, simulation.CurrentWeatherIndex);
            for (int i = 0; i < _defs.Count; i++)
            {
                float volume = Ambience.VolumeOf(i);
                if (_ambienceVoices[i] == null && volume <= LoopVoice.Silence)
                {
                    continue;
                }

                _ambienceVoices[i] ??= _audio.CreateLoop($"ambience {_defs[i].Id}", SoundSynth.Ambience(_defs[i]), SoundSynth.AmbienceGain);
                _ambienceVoices[i]!.Set(volume, 0f);
            }

            // Přes index zástavby kolem výřezu kamery (o dlaždici víc, ať budova
            // na okraji nezmlkne skokem); poslouchá se ze středu kamery.
            var tiles = CameraRig.VisibleTiles(camera);
            float tile = BuildingGeometry.TileSize;
            City.Update(
                dt, simulation,
                tiles.xMin - 1, tiles.yMin - 1, tiles.xMax + 1, tiles.yMax + 1,
                camera.Position.X / tile, camera.Position.Y / tile);
            for (int kind = 0; kind < _cityVoices.Length; kind++)
            {
                var loop = (SoundLoop)kind;
                float volume = City.VolumeOf(loop);
                if (_cityVoices[kind] == null && volume <= CityThreshold)
                {
                    continue;
                }

                _cityVoices[kind] ??= _audio.CreateLoop($"city {loop}", SoundSynth.CityLoop(loop), SoundSynth.CityGain);
                _cityVoices[kind]!.Set(volume > CityThreshold ? volume : 0f, City.PanOf(loop));
            }

            Carillon.Update(dt, simulation);
        }

        /// <summary>Hlas kulisy (testy); <c>null</c>, dokud nebyla slyšet.</summary>
        public LoopVoice? AmbienceVoice(int index) => _ambienceVoices[index];

        /// <summary>Hlas druhu budov (testy); <c>null</c>, dokud nebyl slyšet.</summary>
        public LoopVoice? CityVoice(SoundLoop loop) => _cityVoices[(int)loop];

        public void Dispose()
        {
            _audio.SetMusic(false);
            foreach (var voice in _ambienceVoices)
            {
                voice?.Dispose();
            }

            foreach (var voice in _cityVoices)
            {
                voice?.Dispose();
            }

            Array.Clear(_ambienceVoices, 0, _ambienceVoices.Length);
            Array.Clear(_cityVoices, 0, _cityVoices.Length);
        }
    }
}
