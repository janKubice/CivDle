#nullable enable
using System;
using System.Collections.Generic;
using CivDle.Art;
using CivDle.Logic.Life;
using CivDle.Logic.Primitives;
using Steamworks;

namespace CivDle.App.Platform
{
    /// <summary>
    /// Jména a obličeje kamarádů ze Steamu pro karavany (převod MonoGame
    /// <c>SteamFriendsSource</c> a <c>FriendRoster.LoadOnce</c>).
    ///
    /// <para><b>Proč jen jména a obrázky:</b> „veze to, co jeho město vyrábí"
    /// jsou data o cizí rozehrané hře a ta bez serveru nikde nejsou. Jméno
    /// a obličej Steam vrací synchronně — a karavana, na které jede kamarád,
    /// je devadesát procent toho pocitu.</para>
    ///
    /// <para>Obrázky profilu se zapíšou jako sprity knihovny
    /// (<see cref="SpriteCatalog.SetFriendAvatar"/>), takže je atlas složí
    /// s ostatními a karavana je kreslí stejnou cestou jako vůz. Načítá se
    /// jednou za spuštění; bez Steamu nikdo a karavany jezdí beze jmen.</para>
    /// </summary>
    public static class SteamFriendsSource
    {
        /// <summary>
        /// Kolik kamarádů se nejvýš vezme — kdo jich má tisíc, stejně uvidí jen
        /// ty, co se vejdou do karavan, a tisíc dotazů při startu je práce pro nikoho.
        /// </summary>
        public const int MaxFriends = 64;

        /// <summary>Načte kamarády a jejich obrázky; prázdný seznam, když Steam neodpoví.</summary>
        public static FriendRoster Load(SpriteCatalog sprites)
        {
            var friends = new List<Friend>();
            try
            {
                int count = Math.Min(MaxFriends, SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate));
                for (int i = 0; i < count; i++)
                {
                    var id = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                    string name = SteamFriends.GetFriendPersonaName(id);
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    string? avatar = TryReadAvatar(SteamFriends.GetMediumFriendAvatar(id)) is { } image
                        ? sprites.SetFriendAvatar(friends.Count, image)
                        : null;
                    friends.Add(new Friend(name, avatar));
                }
            }
            catch (Exception error) when (error is InvalidOperationException || error is DllNotFoundException
                                              || error is EntryPointNotFoundException)
            {
                // Steam neodpověděl — karavany pojedou s tím, co se stihlo načíst.
            }

            return friends.Count == 0 ? FriendRoster.Empty : new FriendRoster(friends);
        }

        /// <summary>
        /// Obrázek profilu jako sprite, nebo <c>null</c> (nemá ho, ještě se
        /// nestáhl). Steam dává RGBA po řádcích shora — stejně jako
        /// <see cref="SpriteImage"/>.
        /// </summary>
        private static SpriteImage? TryReadAvatar(int handle)
        {
            if (handle <= 0 || !SteamUtils.GetImageSize(handle, out uint width, out uint height) || width == 0 || height == 0)
            {
                return null;
            }

            var rgba = new byte[width * height * 4];
            if (!SteamUtils.GetImageRGBA(handle, rgba, rgba.Length))
            {
                return null;
            }

            return ToSprite(rgba, (int)width, (int)height);
        }

        /// <summary>Bajty RGBA (řádky shora) jako sprite knihovny.</summary>
        public static SpriteImage ToSprite(byte[] rgba, int width, int height)
        {
            var pixels = new Rgba[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                int at = i * 4;
                pixels[i] = new Rgba(rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
            }

            return new SpriteImage(width, height, pixels, Array.Empty<RectI>(), isFlat: true);
        }
    }
}
