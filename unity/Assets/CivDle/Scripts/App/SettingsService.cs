#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using CivDle.Core.Config;
using CivDle.Core.Content;
using CivDle.Logic.Scene;
using CivDle.UI;
using UnityEngine;

namespace CivDle.App
{
    /// <summary>
    /// Nastavení hráče — načtení, uložení a promítnutí do hry (obdoba
    /// <c>CivDleGame.Settings</c> + <c>ApplySettings</c> z MonoGame verze).
    ///
    /// <para>Formát i soubor jsou tytéž (<c>settings.json</c>,
    /// <see cref="GameSettings"/> v jádru), takže hráč přejde z MonoGame verze
    /// se svým jazykem a ovládáním. V editoru se zapisuje do vývojového
    /// profilu; když tam nastavení ještě není, převezme se hráčovo (jen čtení).</para>
    ///
    /// <para><b>Co se promítá hned:</b> úroveň detailu a stíny (statické
    /// přepínače renderu), okno, VSync a hlasitost. Měřítko UI a jazyk čtou jejich
    /// vlastníci z <see cref="Current"/> a události <see cref="Changed"/>.</para>
    /// </summary>
    public sealed class SettingsService : ISettingsAccess
    {
        private readonly SettingsStore _store;

        public SettingsService(ContentPaths paths, GameContent content)
        {
            _store = new SettingsStore(paths.SettingsPath);
            var playerStore = new SettingsStore(Path.Combine(paths.PlayerProfileDirectory, "settings.json"));
            if (_store.Exists)
            {
                Current = _store.Load();
            }
            else if (playerStore.Exists)
            {
                Current = playerStore.Load();
            }
            else
            {
                // První spuštění: jazyk podle systému, ne jazyk vývojáře.
                var languages = content.Languages.All.Select(language => language.Id).ToList();
                Current = new GameSettings { Language = LanguagePicker.Pick(languages, CultureInfo.CurrentUICulture) };
            }
        }

        /// <summary>Platné nastavení.</summary>
        public GameSettings Current { get; private set; }

        /// <summary>Nastavení se změnilo (obrazovka Nastavení) — UI, jazyk a okno se přizpůsobí.</summary>
        public event Action<GameSettings>? Changed;

        /// <summary>Promítne nastavení do statických přepínačů renderu a okna.</summary>
        public void ApplyToGame(bool window)
        {
            DetailLevel.Apply(Current.Detail);
            SceneLight.Apply(Current.Shadows);
            QualitySettings.vSyncCount = Current.VSync ? 1 : 0;
            AudioListener.volume = Current.MasterVolume; // hlasitost celé hry (MonoGame SoundEffect.MasterVolume)
            if (window && !Application.isEditor)
            {
                var mode = Current.WindowMode switch
                {
                    WindowMode.Fullscreen => FullScreenMode.ExclusiveFullScreen,
                    WindowMode.Borderless => FullScreenMode.FullScreenWindow,
                    _ => FullScreenMode.Windowed,
                };
                Screen.SetResolution(Current.ResolutionWidth, Current.ResolutionHeight, mode);
            }
        }

        /// <summary>Uloží a promítne nové nastavení.</summary>
        public void Update(GameSettings settings)
        {
            Current = settings;
            _store.Save(settings);
            ApplyToGame(window: true);
            Changed?.Invoke(settings);
        }
    }
}
