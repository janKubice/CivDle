#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using CivDle.Core.Content;
using CivDle.Logic.Audio;
using UnityEngine;
using UnityEngine.Networking;

namespace CivDle.World.Audio
{
    /// <summary>
    /// Hudba hry: skladby z <c>data/music.json</c> (OGG ve složce dat), jiná
    /// v menu, na mapě galaxie a na každém světě. Co má hrát, rozhoduje
    /// <see cref="MusicSchedule"/> (čistá logika, testovaná zvlášť); tady je
    /// jen engine: načtení souboru, prolínání dvou zdrojů a hlasitost.
    ///
    /// <para><b>Načítání:</b> skladba se načte až ve chvíli, kdy má hrát
    /// (<see cref="UnityWebRequestMultimedia"/>, proudově - celé tři minuty
    /// nemusí být dekódované v paměti), a pak zůstane v mezipaměti, takže
    /// návrat z galaxie na svět nečeká. Kontrola, jestli je načteno, je
    /// v <see cref="Update"/> - žádná korutina, žádná alokace za snímek.</para>
    ///
    /// <para><b>Prolínání:</b> dva zdroje; nová skladba naběhne na jednom,
    /// stará na druhém dozní za <see cref="MusicCatalog.FadeSeconds"/>.</para>
    ///
    /// <para>Bez zvukového zařízení (testy, server) Unity zdroje přehrává
    /// potichu; chybějící nebo poškozený soubor znamená ticho a varování
    /// v logu, nikdy pád hry.</para>
    /// </summary>
    public sealed class MusicPlayer : IDisposable
    {
        private readonly MusicCatalog _catalog;
        private readonly string _dataDirectory;
        private readonly MusicSchedule _schedule;
        private readonly GameObject _root;
        private readonly AudioSource[] _sources = new AudioSource[2];
        private readonly string?[] _sourceTrack = new string?[2];
        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private UnityWebRequest? _request;
        private string? _requestTrack;
        private int _front;
        private bool _wantStart;

        /// <param name="catalog">Hudba z dat.</param>
        /// <param name="dataDirectory">Složka dat, vůči které jsou cesty skladeb.</param>
        public MusicPlayer(MusicCatalog catalog, string dataDirectory)
        {
            _catalog = catalog;
            _dataDirectory = dataDirectory;
            _schedule = new MusicSchedule(catalog, Environment.TickCount);
            _root = new GameObject("CivDle Music");
            if (Application.isPlaying)
            {
                UnityEngine.Object.DontDestroyOnLoad(_root);
            }

            for (int i = 0; i < _sources.Length; i++)
            {
                var source = _root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.volume = 0f;
                _sources[i] = source;
            }
        }

        /// <summary>Hráčova hlasitost hudby 0–1 (nastavení Hudba); násobí hlasitost z dat.</summary>
        public float Volume { get; set; } = 0.6f;

        /// <summary>Kde hráč je (menu, galaxie, ID světa).</summary>
        public string? Context => _schedule.Context;

        /// <summary>Skladba, která má pro aktuální místo hrát (null = ticho).</summary>
        public string? TrackId => _schedule.Track?.Id;

        /// <summary>Hraje teď (nebo se prolíná) nějaká skladba?</summary>
        public bool IsPlaying => _sources[_front] != null && _sources[_front].isPlaying;

        /// <summary>Hráč je jinde: když tam hraje jiná skladba, prolne se.</summary>
        public void SetContext(string context)
        {
            if (_schedule.SetContext(context))
            {
                _wantStart = _schedule.Track != null;
                if (_schedule.Track == null)
                {
                    _sourceTrack[_front] = null; // dozní a zmlkne
                }
            }
        }

        /// <summary>Snímek: načítání, start skladby, prolínání, konec a ticho.</summary>
        public void Update(float dt)
        {
            if (_sources[0] == null)
            {
                return; // Unity při ukončení zničilo zdroje dřív než služby
            }

            PollRequest();
            if (_schedule.Update(dt))
            {
                _wantStart = true;
            }

            var track = _schedule.Track;
            if (_wantStart && track != null && TryGetClip(track, out var clip))
            {
                _wantStart = false;
                Start(track.Id, clip);
            }

            Fade(dt);

            // Skladba dohrála (ne přerušená prolnutím): začne ticho z dat.
            var front = _sources[_front];
            if (track != null && _sourceTrack[_front] == track.Id && !front.isPlaying
                && front.clip != null && !_wantStart && !_schedule.InSilence && Application.isFocused)
            {
                _sourceTrack[_front] = null;
                _schedule.TrackEnded();
            }
        }

        private void Start(string trackId, AudioClip clip)
        {
            // Stejná skladba jen znovu od začátku po tichu: na stejném zdroji.
            if (_sourceTrack[_front] != null && _sourceTrack[_front] != trackId)
            {
                _front = 1 - _front;
            }

            var source = _sources[_front];
            source.clip = clip;
            source.volume = 0f;
            source.Play(); // od začátku: po Stop i po dohrání (proudový klip čas nastavit nedovolí)
            _sourceTrack[_front] = trackId;
        }

        private void Fade(float dt)
        {
            float target = (float)_catalog.Volume * Mathf.Clamp01(Volume);
            float step = dt / (float)Math.Max(0.1, _catalog.FadeSeconds);
            for (int i = 0; i < _sources.Length; i++)
            {
                var source = _sources[i];
                bool audible = i == _front && _sourceTrack[i] != null && _sourceTrack[i] == _schedule.Track?.Id;
                float goal = audible ? target : 0f;
                source.volume = Mathf.MoveTowards(source.volume, goal, Math.Max(step * target, step * 0.05f));
                if (!audible && source.isPlaying && source.volume <= 0.0005f)
                {
                    source.Stop();
                    if (i != _front)
                    {
                        _sourceTrack[i] = null;
                    }
                }
            }
        }

        private bool TryGetClip(MusicTrackDef track, out AudioClip clip)
        {
            if (_clips.TryGetValue(track.Id, out clip!))
            {
                return true;
            }

            if (_request == null)
            {
                string path = Path.GetFullPath(Path.Combine(_dataDirectory, track.File));
                _request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.OGGVORBIS);
                ((DownloadHandlerAudioClip)_request.downloadHandler).streamAudio = true;
                _requestTrack = track.Id;
                _request.SendWebRequest();
            }

            return false;
        }

        private void PollRequest()
        {
            if (_request == null || !_request.isDone)
            {
                return;
            }

            if (_request.result == UnityWebRequest.Result.Success)
            {
                var clip = DownloadHandlerAudioClip.GetContent(_request);
                clip.name = _requestTrack;
                _clips[_requestTrack!] = clip;
            }
            else
            {
                Debug.LogWarning($"CivDle: hudba '{_requestTrack}' nejde načíst ({_request.error}) - hraje se bez ní.");
                _clips[_requestTrack!] = AudioClip.Create("ticho", 1, 1, 22050, false); // nezkoušet znovu každý snímek
            }

            _request.Dispose();
            _request = null;
            _requestTrack = null;
        }

        public void Dispose()
        {
            _request?.Dispose();
            _request = null;
            foreach (var clip in _clips.Values)
            {
                UnityObjects.Release(clip);
            }

            _clips.Clear();
            UnityObjects.Release(_root);
        }
    }
}
