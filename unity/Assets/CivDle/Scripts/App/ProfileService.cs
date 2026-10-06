#nullable enable
using System.IO;
using CivDle.Core.Config;
using CivDle.Logic.Input;
using CivDle.UI;

namespace CivDle.App
{
    /// <summary>
    /// Profil hráče napříč hrami — achievementy, rekordy, odměny výzev,
    /// viděné momenty průvodce, přemapování kláves (MonoGame
    /// <c>CivDleGame.Profile</c>). Stejný soubor <c>profile.json</c>.
    ///
    /// <para>V editoru se zapisuje do vývojového profilu; když tam profil
    /// ještě není, převezme se hráčův (jen čtení) — testy a vývoj tak vidí
    /// skutečné přemapování a odemčené odměny, ale nic nepřepíšou.</para>
    /// </summary>
    public sealed class ProfileService : IProfileAccess
    {
        private readonly ProfileStore _store;

        public ProfileService(ContentPaths paths)
        {
            _store = new ProfileStore(Path.Combine(paths.ProfileDirectory, "profile.json"));
            string own = Path.Combine(paths.ProfileDirectory, "profile.json");
            string player = Path.Combine(paths.PlayerProfileDirectory, "profile.json");
            Current = File.Exists(own) || !File.Exists(player) ? _store.Load() : new ProfileStore(player).Load();
            Keys = new KeyMap(Current);
        }

        /// <summary>Profil (měněný na místě jako v MonoGame verzi; uložit přes <see cref="Save"/>).</summary>
        public PlayerProfile Current { get; }

        /// <summary>Klávesy akcí (výchozí + přemapování z profilu).</summary>
        public KeyMap Keys { get; }

        /// <summary>Uloží profil (po achievementu, výzvě, přemapování…).</summary>
        public void Save()
        {
            Current.KeyBindings = Keys.ToSettings();
            _store.Save(Current);
        }
    }
}
