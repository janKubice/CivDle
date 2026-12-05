#nullable enable
using CivDle.App.Platform;
using NUnit.Framework;

namespace CivDle.Tests.EditMode
{
    /// <summary>
    /// Steam (docs/unity/04-roadmapa.md, F6 bod 2) bez běžícího Steamu: co jde
    /// ověřit předem. Steam se v testech nespouští — hráčův klient by
    /// ukazoval „hraje CivDle". (Testy nahrávání do Workshopu vypadly s modováním.)
    /// </summary>
    public sealed class SteamPlatformTests
    {
        [Test]
        public void AFriendsAvatarBecomesASpriteRowByRow()
        {
            // 2×1: červený a průhledný modrý pixel — pořadí bajtů RGBA jako ze Steamu.
            var sprite = SteamFriendsSource.ToSprite(new byte[] { 255, 0, 0, 255, 0, 0, 255, 128 }, 2, 1);

            Assert.AreEqual(2, sprite.Width);
            Assert.AreEqual(1, sprite.Height);
            Assert.AreEqual(new Logic.Primitives.Rgba(255, 0, 0, 255), sprite.At(0, 0));
            Assert.AreEqual(new Logic.Primitives.Rgba(0, 0, 255, 128), sprite.At(1, 0));
        }
    }
}
